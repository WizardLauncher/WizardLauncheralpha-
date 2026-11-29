// layer: game | responsibility: engine-path melee attacks and the networked combat toggle
using System.Reflection;
using Content.Shared.Actions.Components;
using Content.Shared.CombatMode;
using Content.Shared.Input;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using MonoMod.RuntimeDetour;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Timing;
using Wizard.Cheats.Melee.Logic;
using MeleeWeaponSystem = Content.Client.Weapons.Melee.MeleeWeaponSystem;

namespace Wizard.Cheats.Melee;

/// <summary>
/// Network path for melee aim. Combat mode is armed via the engine action toggle
/// (TriggerAction) with a local SetInCombatMode fallback when the action entity is
/// unavailable, retried on an interval until the server confirms — the semantics of
/// the golden 5f56226 build. A hit is the engine AttemptLightAttack path: the engine
/// checks cooldown, range, and combat mode, and sends the same LightAttackEvent the
/// vanilla client would; the server keeps revalidating every hit.
/// The engine mouse Update is skipped while this owns the weapon so it cannot raise a
/// second light attack at the cursor.
/// </summary>
internal static class MeleeAttack
{
    private static Hook? _mouseHook;
    private static bool? _combatWasOn;
    private static long _lastToggleMs;
    private static bool _pendingToggle;   // 03-5: a toggle is in flight — wait for the replicated flag
    private static bool _pendingExpect;    // the replicated IsInCombatMode the in-flight send should produce
    private static long _pendingSinceMs;
    private static bool _lastLocalValue;

    /// <summary>
    /// 03-6: the exact gate that refused the last <see cref="TryLightAttack"/> —
    /// "not-predicted", "no-xform", "weapon", "attacking", "nextAttack". MeleeHost
    /// logs it rate-limited, so a silent autoattack leaves a diagnostic trail
    /// instead of freezing after one hit.
    /// </summary>
    public static string? LastMissReason { get; private set; }

    /// <summary>03-6: first tick live.Attacking was seen true this episode (0 = clear).</summary>
    private static long _attackingSinceMs;

    /// <summary>03-6: own send pacing — the server's NextAttack replication lags one round-trip,
    /// so swings are spaced by the weapon rate PLUS a small buffer (see MeleeTuning).</summary>
    private static long _lastSendMs;

    /// <summary>03-6: the one-shot StopAttackEvent for the current stuck-Attacking episode has been sent.</summary>
    private static bool _attackingStopSent;

    public static void EnsureSuppressionHook()
    {
        if (_mouseHook is not null)
            return;

        try
        {
            var type = typeof(MeleeWeaponSystem);
            var method = type.GetMethod(
                nameof(MeleeWeaponSystem.Update),
                BindingFlags.Instance | BindingFlags.Public,
                binder: null,
                types: [typeof(float)],
                modifiers: null);
            if (method is null)
            {
                MeleeHost.Log("melee: seam missing MeleeWeaponSystem.Update");
                return;
            }

            var original = typeof(Action<,>).MakeGenericType(type, typeof(float));
            var detour = typeof(Action<,,>).MakeGenericType(original, type, typeof(float));
            var body = typeof(MeleeAttack).GetMethod(nameof(OnMouseUpdate), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(type);
            _mouseHook = new Hook(method, Delegate.CreateDelegate(detour, body));
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("melee-mouse-hook", ex);
        }
    }

    public static void DisposeSuppressionHook()
    {
        _mouseHook?.Dispose();
        _mouseHook = null;
    }

    // Одна попытка удара на кадр: спам LightAttackEvent забивает сеть и сбивает кулдаун.
    private static bool _attemptedThisFrame;

    public static void BeginFrame() => _attemptedThisFrame = false;

    /// <summary>True while melee aim is the only thing that may raise a light attack.</summary>
    public static bool OwnsWeapon()
    {
        if (!CheatFlags.Melee || !MeleeHost.State.HasActive)
            return false;
        if (!MeleeWorld.TryGetLocalPlayer(out var player))
            return false;
        if (!MeleeWorld.TryReadWeapon(player, out var weapon))
            return false;
        return !weapon.IsFirearmHeld;
    }

    /// <summary>
    /// Arm or restore combat mode. One decision per frame comes from
    /// <see cref="CombatToggleState"/>; this method only executes it: TriggerAction for
    /// the engine toggle, SetInCombatModeLocal as the fallback when the action entity
    /// is missing.
    /// </summary>
    public static void SyncCombatMode(EntityUid player, bool want)
    {
        var ent = IoCManager.Resolve<IEntityManager>();
        if (!ent.TryGetComponent(player, out CombatModeComponent? combat))
            return;

        var inCombat = combat.IsInCombatMode;
        var now = Environment.TickCount64;

        // 03-5: the 300 ms interval from 03-4 was not enough — the 24.11/25.11 spam kept
        // going because retries landed INSIDE the replication window: each new send flipped
        // the server back before the previous one was confirmed, and the chat printed
        // «Боевой режим включён/отключён» per flip. Now one send arms a pending gate: no
        // second toggle until the replicated flag catches up with what we sent, or
        // CombatTogglePendingTimeoutMs passes (a lost toggle still gets one retry per
        // interval — just never per-frame, never into the flight window).
        if (_pendingToggle)
        {
            if (inCombat == _pendingExpect || now - _pendingSinceMs >= MeleeTuning.CombatTogglePendingTimeoutMs)
                _pendingToggle = false;
            else
                return;
        }

        if (want)
        {
            if (_combatWasOn is null)
                _combatWasOn = inCombat;

            if (!inCombat && now - _lastToggleMs >= MeleeTuning.CombatToggleCooldownMs)
            {
                ToggleCombat(ent, player, combat);
                _lastToggleMs = now;
                ArmPendingToggle(inCombat, now);
            }

            return;
        }

        if (_combatWasOn is { } was)
        {
            if (was != inCombat && now - _lastToggleMs >= MeleeTuning.CombatToggleCooldownMs)
            {
                ToggleCombat(ent, player, combat);
                _lastToggleMs = now;
                ArmPendingToggle(inCombat, now);
            }

            _combatWasOn = null;
        }
    }

    /// <summary>03-5: remember what the sent toggle should replicate to, and since when we wait.</summary>
    private static void ArmPendingToggle(bool inCombatAtSend, long nowMs)
    {
        _pendingToggle = true;
        _pendingExpect = !inCombatAtSend;
        _pendingSinceMs = nowMs;
    }

    /// <summary>Golden 5f56226 toggle: engine action with force, local write as fallback.</summary>
    private static void ToggleCombat(IEntityManager ent, EntityUid player, CombatModeComponent combat)
    {
        if (combat.CombatToggleActionEntity is not { } action ||
            !ent.TryGetComponent(action, out ActionComponent? actionComp))
        {
            SetInCombatModeLocal(ent, player, combat, !combat.IsInCombatMode);
            return;
        }

        // force: true - Goob's TriggerAction silently returns without InstantActionComponent,
        // which made the toggle a no-op ("attack refused" + "toggle retry" in patcher.log).
        ent.System<Content.Client.Actions.ActionsSystem>()
            .TriggerAction((action, actionComp), force: true);
    }

    /// <summary>
    /// One-tick guard: don't swing/shoot in the tick the toggle was just sent. The
    /// server re-checks combat mode on every hit and shot, so waiting for the
    /// replicated flag is not this cheat's business.
    /// </summary>
    public static bool IsCombatReady(EntityUid player)
    {
        var timing = IoCManager.Resolve<IGameTiming>();
        return timing.IsFirstTimePredicted;
    }

    public static bool TryLightAttack(EntityUid player, WeaponSnapshot weapon, EntityUid target)
    {
        var timing = IoCManager.Resolve<IGameTiming>();
        if (!timing.IsFirstTimePredicted)
        {
            LastMissReason = "not-predicted";
            return false;
        }

        var ent = IoCManager.Resolve<IEntityManager>();
        if (!ent.TryGetComponent(target, out TransformComponent? xform))
        {
            LastMissReason = "no-xform";
            return false;
        }

        if (CheatFlags.FaceTarget)
            MeleeFacing.FaceTarget(player, target);

        // The swing must carry the weapon actually held (a snapshot once flipped to a nearby
        // mob uid, landing for ~0.6% damage), and the server's own replicated NextAttack is
        // the true pace: it advances only when the server accepts a swing, so gating on it
        // means every swing we send is exactly one the server will register.
        if (!ResolveLiveWeapon(player, weapon, out var weaponUid, out var live))
        {
            LastMissReason = "weapon";
            return false;
        }

        // 03-4: Attacking is replicated true while the previous swing is still winding up /
        // swinging — a LightAttackEvent sent into that window is deferred or dropped by the
        // server, which produced the «empty» double/triple swings per second of the 24.11
        // run. The melee pace is now purely server-side: Attacking == false AND
        // NextAttack <= CurTime before every send.
        // 03-6: an Attacking stuck past MeleeTuning.AttackStuckMs — a windup that never
        // resolved, the «один удар и стоп» candidate — gets ONE StopAttackEvent, the same
        // event the vanilla client sends on key release, so the server closes the swing
        // and our pace resumes instead of silencing until re-capture.
        // No Attacking gate either: the replicated Attacking flag froze the pace to a single
        // uniform slow tempo regardless of weapon. The only pacer is the live AttackRate
        // send-spacing below; the server resolves each swing on its own.

        if (weapon.WeaponUid == target)
        {
            LastMissReason = "weapon";
            return false;
        }

        // No NextAttack gate: the replicated value lags the server by a full round-trip and
        // used to freeze every swing. We pace by the LIVE weapon's AttackRate (recomputed
        // every tick) plus a small buffer, and let the server enforce its own cooldown.
        var sendSpacingMs = (long)(1000f / MathF.Max(0.05f, weapon.AttackRate)) + MeleeTuning.AttackSpacingBufferMs;
        var tickMs = Environment.TickCount64;
        if (tickMs - _lastSendMs < sendSpacingMs)
        {
            LastMissReason = "send-spacing";
            return false;
        }
        _lastSendMs = tickMs;

        LastMissReason = null;
        _lastSendMs = Environment.TickCount64;

        // 03-4: the swing must land on the body part the PLAYER selected — sync the
        // server-side targeting intent from the replicated local selection right before
        // the hit (the event arrives before the swing and the server applies it in order).
        MeleeTargeting.SyncPlayerIntent(player);

        ent.RaisePredictiveEvent(new LightAttackEvent(
            ent.GetNetEntity(target),
            ent.GetNetEntity(weaponUid),
            ent.GetNetCoordinates(xform.Coordinates)));
        return true;
    }

    public static bool TryDisarmAttack(EntityUid player, WeaponSnapshot weapon, EntityUid target)
    {
        var timing = IoCManager.Resolve<IGameTiming>();
        if (!timing.IsFirstTimePredicted)
            return false;

        var ent = IoCManager.Resolve<IEntityManager>();
        ReleaseGrabIfAny(player);
        if (CheatFlags.FaceTarget)
            MeleeFacing.FaceTarget(player, target);

        if (!ResolveLiveWeapon(player, weapon, out var weaponUid, out var live))
            return false;

        // Engine path: cooldown and the network event itself.
        var melee = ent.System<MeleeWeaponSystem>();
        return melee.AttemptDisarmAttack(player, weaponUid, live, target);
    }

    public static bool TryGrabAttack(EntityUid player, EntityUid target)
    {
        var timing = IoCManager.Resolve<IGameTiming>();
        if (!timing.IsFirstTimePredicted)
            return false;

        var ent = IoCManager.Resolve<IEntityManager>();
        var melee = ent.System<MeleeWeaponSystem>();
        if (!melee.TryGetWeapon(player, out _, out var live) || live is null)
            return false;
        if (live.NextAttack > timing.CurTime)
            return false;

        var pulling = ent.System<PullingSystem>();
        if (ent.TryGetComponent(player, out PullerComponent? puller) && puller.Pulling == target)
            return pulling.TogglePull(target, player);

        return FireTryPullObject(target);
    }

    public static void ReleaseGrabIfAny(EntityUid player)
    {
        try
        {
            var ent = IoCManager.Resolve<IEntityManager>();
            if (!ent.TryGetComponent(player, out PullerComponent? puller) || puller.Pulling is not { } held)
                return;
            if (!ent.TryGetComponent(held, out PullableComponent? pullable))
                return;
            ent.System<PullingSystem>().TryStopPull(held, pullable, player, ignoreGrab: true);
        }
        catch
        {
            // ignore teardown races
        }
    }

    private static void OnMouseUpdate<T>(Action<T, float> original, T self, float frameTime)
    {
        if (OwnsWeapon())
            return;

        original(self, frameTime);
    }

    private static bool TryToggleViaAction(IEntityManager ent, EntityUid player, CombatModeComponent combat)
    {
        if (combat.CombatToggleActionEntity is not { } action)
            return false;
        if (!ent.TryGetComponent(action, out ActionComponent? actionComp))
            return false;

        try
        {
            // Goob's ActionsSystem.TriggerAction silently RETURNS when the action has no
            // InstantActionComponent, unless force is set. Our combat-toggle action can be
            // replicated without that component, so the un-forced call was a no-op: the
            // request never reached the server, combat mode stayed off, and every swing was
            // refused ("attack refused" + "toggle retry" in patcher.log). The server only
            // checks "user owns this action / enabled / not on cooldown", so forcing the
            // send is the correct path.
            ent.System<Content.Client.Actions.ActionsSystem>()
                .TriggerAction((action, actionComp), force: true);
            return true;
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("combat-toggle-action", ex);
            return false;
        }
    }

    private static void SetInCombatModeLocal(IEntityManager ent, EntityUid player, CombatModeComponent combat, bool value)
    {
        ent.System<SharedCombatModeSystem>().SetInCombatMode(player, value, combat);
        if (_lastLocalValue != value)
        {
            _lastLocalValue = value;
            MeleeHost.Log("combat: local SetInCombatMode fallback (action unavailable)");
        }
    }

    private static bool ResolveLiveWeapon(
        EntityUid player,
        WeaponSnapshot snap,
        out EntityUid weaponUid,
        out MeleeWeaponComponent live)
    {
        weaponUid = default;
        live = null!;
        var ent = IoCManager.Resolve<IEntityManager>();
        var melee = ent.System<MeleeWeaponSystem>();
        if (!melee.TryGetWeapon(player, out weaponUid, out var resolved) || resolved is null)
            return false;
        if (ent.HasComponent<VirtualItemComponent>(weaponUid))
            return false;

        live = resolved;
        _ = snap;
        return true;
    }

    private static bool FireTryPullObject(EntityUid target)
    {
        var ent = IoCManager.Resolve<IEntityManager>();
        var timing = IoCManager.Resolve<IGameTiming>();
        var inputManager = IoCManager.Resolve<IInputManager>();
        var players = IoCManager.Resolve<IPlayerManager>();
        if (players.LocalSession is null)
            return false;
        if (!ent.TryGetComponent(target, out TransformComponent? xform))
            return false;

        var input = ent.System<InputSystem>();
        var func = ContentKeyFunctions.TryPullObject;
        var funcId = inputManager.NetworkBindMap.KeyFunctionID(func);
        var coords = xform.Coordinates;

        void Send(BoundKeyState state)
        {
            var msg = new ClientFullInputCmdMessage(
                timing.CurTick,
                timing.TickFraction,
                funcId,
                coords,
                default,
                state,
                target);
            input.HandleInputCommand(players.LocalSession, func, msg);
        }

        if (input.CmdStates.GetState(func) == BoundKeyState.Down)
            Send(BoundKeyState.Up);
        Send(BoundKeyState.Down);
        Send(BoundKeyState.Up);
        return true;
    }
}
