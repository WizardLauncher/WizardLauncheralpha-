// layer: game | responsibility: one RequestShootEvent at the captured target
using System.Numerics;
using System.Reflection;
using Content.Client.Weapons.Ranged.Systems;
using Content.Shared.CCVar;
using Content.Shared.Input;
using Content.Shared.Mobs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using MonoMod.RuntimeDetour;
using Content.Shared.Throwing;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;
using Wizard.Cheats.Melee.Logic;
using InputSystem = Robust.Client.GameObjects.InputSystem;

namespace Wizard.Cheats.Melee;

internal static class RangedAim
{
    private static Hook? _gunHook;
    private static string? _lastLog;

    public static void EnsureHook()
    {
        if (_gunHook is not null)
            return;

        try
        {
            var type = typeof(GunSystem);
            var method = type.GetMethod(
                nameof(GunSystem.Update),
                BindingFlags.Instance | BindingFlags.Public,
                binder: null,
                types: [typeof(float)],
                modifiers: null);
            if (method is null)
            {
                MeleeHost.Log("aim: seam missing GunSystem.Update");
                return;
            }

            var original = typeof(Action<,>).MakeGenericType(type, typeof(float));
            var detour = typeof(Action<,,>).MakeGenericType(original, type, typeof(float));
            var body = typeof(RangedAim).GetMethod(nameof(OnGunUpdate), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(type);
            _gunHook = new Hook(method, Delegate.CreateDelegate(detour, body));
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("aim-hook", ex);
        }
    }

    public static void DisposeHook()
    {
        _gunHook?.Dispose();
        _gunHook = null;
    }

    public static bool IsSilentAimArmed()
    {
        if (!CheatFlags.SilentAim || !MeleeHost.State.HasActive)
            return false;
        if (!MeleeWorld.TryGetLocalPlayer(out var player))
            return false;
        var ent = IoCManager.Resolve<IEntityManager>();
        return ent.System<SharedGunSystem>().TryGetGun(player, out _);
    }

    private static void OnGunUpdate<T>(Action<T, float> orig, T self, float frameTime)
    {
        // Defense in depth: if the original is ever reached through a path that lands back
        // on this detour (reflection / virtual dispatch), the old build recursed until
        // "Stack overflow. Repeated 10887 times" froze the client on the first gun capture.
        if (_inGunUpdate)
            return;

        _inGunUpdate = true;
        try
        {
            // Order matters for single fire: our shot must be raised BEFORE the vanilla update.
            // Vanilla `Update` checks `NextFire > CurTime` and returns, and our shot just set it —
            // so the click that fired produces exactly one magnet round instead of a cursor round
            // (previously orig ran first and consumed the click). If our shot is skipped (no
            // target, blocked line, friend captured, cooldown) vanilla fires normally at the cursor.
            if (IsSilentAimArmed())
            {
                try
                {
                    if (IoCManager.Resolve<IGameTiming>().IsFirstTimePredicted)
                        TryShoot();
                }
                catch (Exception ex)
                {
                    MeleeHost.ReportOnce("aim-update", ex);
                }
            }

            // `orig` is a direct call through the detour trampoline: calling SharedGunSystem.Update
            // via reflection lands on the virtual override and re-enters this detour forever.
            try
            {
                orig(self, frameTime);
            }
            catch (Exception ex)
            {
                MeleeHost.ReportOnce("aim-orig", ex);
            }
        }
        finally
        {
            _inGunUpdate = false;
        }
    }

    [ThreadStatic] private static bool _inGunUpdate;

    public static void TickThrow()
    {
        if (!CheatFlags.SilentAim || !MeleeHost.State.HasActive)
            return;
        if (!MeleeWorld.TryGetLocalPlayer(out var player))
            return;

        try
        {
            var timing = IoCManager.Resolve<IGameTiming>();
            if (!timing.IsFirstTimePredicted)
                return;

            var ent = IoCManager.Resolve<IEntityManager>();
            var inputSys = ent.System<InputSystem>();
            if (inputSys.CmdStates.GetState(ContentKeyFunctions.ThrowItemInHand) != BoundKeyState.Down)
                return;

            var hands = ent.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
            if (!hands.TryGetActiveItem(player, out var item) || item is null)
                return;
            if (ent.HasComponent<GunComponent>(item.Value))
                return;

            MeleeHost.State.PreferCloserLowerHp(
                uid => MeleeWorld.Distance(player, uid),
                MeleeWorld.HpLeft);

            var target = MeleeHost.State.Active;
            var xforms = ent.System<SharedTransformSystem>();
            if (!ent.TryGetComponent(player, out TransformComponent? playerXform)
                || !ent.TryGetComponent(target, out TransformComponent? targetXform))
                return;

            var from = xforms.GetWorldPosition(playerXform);
            var to = xforms.GetWorldPosition(targetXform);
            var delta = to - from;
            if (delta.LengthSquared() < 0.0001f)
                return;

            ent.System<ThrowingSystem>().TryThrow(item.Value, delta, user: player);
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("aim-throw", ex);
        }
    }

    private static void TryShoot()
    {
        LastLead = null;
        if (!MeleeWorld.TryGetLocalPlayer(out var player))
            return;

        var ent = IoCManager.Resolve<IEntityManager>();
        // Do not gate the shot on the client-side replicated combat flag: the server checks
        // combat mode itself (SharedMeleeWeaponSystem.AttemptAttack -> CombatMode.IsInCombatMode).
        // The replicated flag flaps while the toggle round-trips, and gating on it dropped shots.
        MeleeAttack.SyncCombatMode(player, want: true);

        var guns = ent.System<SharedGunSystem>();
        if (!guns.TryGetGun(player, out var gun))
            return;

        var timing = IoCManager.Resolve<IGameTiming>();
        if (gun.Comp.NextFire > timing.CurTime)
            return;

        MeleeHost.State.PreferCloserLowerHp(
            uid => MeleeWorld.Distance(player, uid),
            MeleeWorld.HpLeft);

        var target = MeleeHost.State.Active;
        if (!IsShootableTarget(ent, player, target))
        {
            LogOnce($"silent: skip shot — target gone/dead ({MeleeWorld.NameOf(target)})");
            return;
        }

        // A friend stays capturable (ring + HUD) but our shots pass through: no shoot, the
        // vanilla cursor round lands instead.
        if (PlayerListStore.IsFriendByUid(target))
        {
            LogOnce($"silent: friend captured ({MeleeWorld.NameOf(target)}) — cursor fire");
            return;
        }

        var useKey = gun.Comp.UseKey ? EngineKeyFunctions.Use : EngineKeyFunctions.UseSecondary;
        var inputSys = ent.System<InputSystem>();
        var fireHeld = inputSys.CmdStates.GetState(useKey) == BoundKeyState.Down || gun.Comp.BurstActivated;
        var wantShoot = CheatFlags.AutoFire || fireHeld;

        if (!wantShoot)
        {
            if (gun.Comp.ShotCounter != 0)
            {
                ent.RaisePredictiveEvent(new RequestStopShootEvent
                {
                    Gun = ent.GetNetEntity(gun.Owner),
                });
            }

            return;
        }

        // Semi and burst refuse another shot until ShotCounter is cleared. Full-auto does not.
        if (NeedsShotReset(gun.Comp))
        {
            ent.RaisePredictiveEvent(new RequestStopShootEvent
            {
                Gun = ent.GetNetEntity(gun.Owner),
            });
            return;
        }

        if (!ent.TryGetComponent(player, out TransformComponent? playerXform)
            || !ent.TryGetComponent(target, out TransformComponent? targetXform))
            return;
        if (playerXform.MapID != targetXform.MapID || playerXform.MapID == MapId.Nullspace)
            return;

        if (!CheatFlags.AllowCollateral && !MeleeWorld.IsHumanoidPathClear(player, target))
        {
            LogOnce($"silent: hold — path blocked to {MeleeWorld.NameOf(target)}");
            return;
        }

        if (CheatFlags.FaceTarget)
            MeleeTargeting.EnsureHead(player);

        // 03-7: bullets follow the player's targeting intent, same as melee — the server
        // applies the targeting change before the swing order arrives.
        MeleeTargeting.SyncPlayerIntent(player);

        // 03-7: bullets follow the player's targeting intent, same as melee.

        var xforms = ent.System<SharedTransformSystem>();
        var physics = ent.System<SharedPhysicsSystem>();
        var from = xforms.GetWorldPosition(playerXform);
        var to = xforms.GetWorldPosition(targetXform);

        // Speed: ProjectileSpeedModified is only set when an event actually changed it, so the
        // prototype default is the real value for stock guns (a 0 here used to give a 1 m/s
        // lead and the shot landed far ahead of the target).
        var speed = gun.Comp.ProjectileSpeedModified > 0f
            ? gun.Comp.ProjectileSpeedModified
            : gun.Comp.ProjectileSpeed;
        // Hitscan traces a direction, not a travel time — a big lead would walk the ray off the
        // body, so its lead is capped hard. Real projectiles get the full travel-time lead.
        var nearInstant = speed >= 30f;
        var targetVel = TargetVelocity(ent, physics, target, to);
        var aimWorld = ComputeLeadPoint(from, to, targetVel, speed, nearInstant);
        var coordinates = xforms.ToCoordinates(player, new MapCoordinates(aimWorld, playerXform.MapID));
        LastLead = (from, aimWorld, playerXform.MapID);

        ent.RaisePredictiveEvent(new RequestShootEvent
        {
            Target = ent.GetNetEntity(target),
            Coordinates = ent.GetNetCoordinates(coordinates),
            Gun = ent.GetNetEntity(gun.Owner),
            Continuous = HoldToAttack(),
        });
    }

    /// <summary>
    /// VIS-03: the Goob server stores the event's Target in GunComponent without
    /// validation (SharedGunSystem), so Invalid / out-of-PVS / dead / transform-less
    /// uids become live gun state. One gate, one reason: no unvalidated Target
    /// ever leaves in a RequestShootEvent.
    /// </summary>
    private static bool IsShootableTarget(IEntityManager ent, EntityUid player, EntityUid target)
    {
        if (target == EntityUid.Invalid)
            return false; // NetEntity.Invalid would land in GunComponent.Target unvalidated.
        if (!ent.EntityExists(target))
            return false; // client PVS drops entities — a shot at a ghost is server garbage.
        if (!ent.TryGetComponent(target, out TransformComponent? _))
            return false; // no transform → no lead point.
        if (MeleeWorld.ReadMobState(target) is MobState.Dead)
            return false; // dead target — useless shot, same unvalidated Target.
        return MeleeWorld.Distance(player, target) < float.MaxValue; // cross-map / no-transform guard.
    }

    /// <summary>Semi and burst keep ShotCounter until a stop. A second shoot in that state fires zero rounds.</summary>
    private static bool NeedsShotReset(GunComponent gun)
    {
        if (gun.ShotCounter == 0 || gun.BurstActivated)
            return false;
        return gun.SelectedMode is not SelectiveFire.FullAuto;
    }

    private static bool HoldToAttack()
    {
        try
        {
            return IoCManager.Resolve<IConfigurationManager>().GetCVar(CCVars.ControlHoldToAttackRanged);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Where the last shot was aimed, for the on-screen trace. Null when idle.</summary>
    internal static (Vector2 From, Vector2 To, MapId Map)? LastLead;

    private static EntityUid _leadUid;
    private static Vector2 _leadLastPos;
    private static TimeSpan _leadLastTime;
    private static Vector2 _leadVel;

    /// <summary>
    /// Target velocity for leading. Physics linear velocity is authoritative but reads zero for
    /// kinematic player bodies on some ticks, so a smoothed position delta is blended in and
    /// takes over when physics says nothing.
    /// </summary>
    private static Vector2 TargetVelocity(IEntityManager ent, SharedPhysicsSystem physics, EntityUid target, Vector2 pos)
    {
        var now = IoCManager.Resolve<IGameTiming>().CurTime;
        var physicsVel = physics.GetMapLinearVelocity(target);

        if (_leadUid == target && now > _leadLastTime)
        {
            var dt = (float)(now - _leadLastTime).TotalSeconds;
            if (dt is > 0.0005f and < 0.5f)
            {
                var raw = (pos - _leadLastPos) / dt;
                var blend = Math.Clamp(dt * 14f, 0.2f, 1f);
                _leadVel = Vector2.Lerp(_leadVel, raw, blend);
            }
        }
        else
        {
            _leadVel = Vector2.Zero;
        }

        _leadUid = target;
        _leadLastPos = pos;
        _leadLastTime = now;

        // Prefer physics when it reports motion, otherwise the measured track.
        return physicsVel.LengthSquared() > 0.01f ? physicsVel : _leadVel;
    }

    internal static Vector2 ComputeLeadPoint(
        Vector2 from, Vector2 to, Vector2 targetVel, float projectileSpeed, bool nearInstant = false)
        => AimLead.Compute(from, to, targetVel, projectileSpeed, nearInstant);

    private static void LogOnce(string line)
    {
        if (string.Equals(_lastLog, line, StringComparison.Ordinal))
            return;
        _lastLog = line;
        MeleeHost.Log(line);
    }
}

