// layer: game | responsibility: first-frame UI/overlay install, frame loop, and fail-open error throttle
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Timing;
using Wizard.Cheats.Melee.Logic;

namespace Wizard.Cheats.Melee;

internal static class MeleeHost
{
    private static readonly object Gate = new();
    private static readonly HashSet<string> Reported = new(StringComparer.Ordinal);

    private static Action<string>? _log;
    private static IOverlayManager? _overlays;
    private static NakiMenuUi? _menu;
    private static MeleeHudOverlay? _hud;
    private static MeleeWorldOverlay? _world;
    private static EspOverlay? _esp;
    private static EspLabelOverlay? _espLabels;
    private static EspPlusOverlay? _espPlus;
    private static EspStaminaOverlay? _espStamina;
    private static EyeVeilOverlay? _eyeVeil;
    private static NakiCombatHudOverlay? _combatHud;
    private static InfoHudOverlay? _infoHud;
    private static TimeSpan _nextTick;
    private static long _nextRankMs;
    private static long _nextEspMs;
    public static ModeState<EntityUid> State { get; } = new();
    /// <summary>Melee master on + has selection (pipe compat). Not flipped by capture alone.</summary>
    public static bool Armed => (CheatFlags.Melee || CheatFlags.SilentAim) && State.HasActive;
    public static bool EspEnabled => _esp?.Enabled == true;
    /// <summary>ESP+ HUD (pipe field still named EspDetails for compat).</summary>
    public static bool EspDetails => _espPlus?.Enabled == true;
    public static bool EspPlusEnabled => _espPlus?.Enabled == true;

    public static void Bind(Action<string> log) => _log = log;

    public static void Log(string message) => _log?.Invoke(message);

    public static void ReportOnce(string key, Exception ex)
    {
        lock (Gate)
        {
            if (!Reported.Add(key))
                return;
        }

        _log?.Invoke($"melee: {key} failed: {ex.GetType().Name}: {ex.Message}");
    }

    public static void OnFrame(FrameEventArgs args)
    {
        Install();
        CheatConfigStore.SaveIfDirty();
        if (_hud is null)
            return;

        // OverlayManager.FrameUpdate runs on prediction replays too. Engine melee Update
        // gates on IsFirstTimePredicted — without that we RaisePredictiveEvent 2–3× per tick
        // (too-fast swings + server NextAttack / weapon rejects ≈ 2/3 hits).
        if (IoCManager.Instance is null)
            return;
        var timing = IoCManager.Resolve<IGameTiming>();
        if (!timing.IsFirstTimePredicted)
            return;

        TickEsp();
        EyeVision.TickSuppressCritDarkness();
        EspPlusPlusClient.Tick();
        RangedAim.EnsureHook();
        RangedAim.TickThrow();
        SlipWalk.Tick();
        VisualPatches.Tick();
        EyeZoom.Tick();
        AntiAfk.Tick();
        PlayerListStore.Tick();
        _menu?.TickPlayers();
        TickCombat();
    }

    public static void SetMeleeMaster(bool on)
    {
        CheatFlags.Melee = on;
        if (!on)
        {
            State.Clear();
            TargetHitFeedback.Clear();
            TargetCombatStore.Clear();
            TargetSlotMap.Clear();
            PushOverlayRanks();
        }

        CheatFlags.Notify();
        CheatConfigStore.SaveMasters();
        Log(on ? "naki: melee master on" : "naki: melee master off");
    }

    public static void SetAimMaster(bool on) => SetSilentAimMaster(on);

    public static void SetSilentAimMaster(bool on)
    {
        CheatFlags.SilentAim = on;
        CheatFlags.Notify();
        CheatConfigStore.SaveMasters();
        Log(on ? "naki: silent aim on" : "naki: silent aim off");
    }

    public static void ToggleMenu() => _menu?.ToggleOpen();

    public static void ApplyEspFlag(bool on)
    {
        if (_esp is null)
            return;
        _esp.Enabled = on;
        CheatFlags.Esp = on;
        _esp.Refresh();
        Log(on ? "esp: on" : "esp: off");
        CheatFlags.Notify();
    }

    public static void ApplyEspPlusFlag(bool on)
    {
        if (_espPlus is null)
            return;
        _espPlus.Enabled = on;
        if (_espStamina is not null)
            _espStamina.Enabled = on;
        CheatFlags.EspPlus = on;
        EspVisorHud.SetEnabled(on);
        _espPlus.Refresh();
        Log(on ? "esp+: on" : "esp+: off");
        CheatFlags.Notify();
    }

    public static void ApplyEyesFlags()
    {
        EyeVision.ApplyFromFlags();
        CheatFlags.Notify();
    }

    public static void ToggleEsp() => ApplyEspFlag(!(_esp?.Enabled == true));

    public static void ToggleEspPlus() => ApplyEspPlusFlag(!(_espPlus?.Enabled == true));

    /// <summary>Pipe/compat alias — EspDetails maps to ESP+.</summary>
    public static void ToggleEspDetails() => ToggleEspPlus();

    public static void ToggleEye()
    {
        CheatFlags.Eyes = !CheatFlags.Eyes;
        ApplyEyesFlags();
    }

    public static void SetEsp(bool enabled, bool? details = null)
    {
        ApplyEspFlag(enabled);
        if (details is { } d)
            ApplyEspPlusFlag(d);
    }

    public static void SetEspPlus(bool enabled) => ApplyEspPlusFlag(enabled);

    /// <summary>Pipe/compat alias — EspDetails maps to ESP+.</summary>
    public static void SetEspDetails(bool details) => SetEspPlus(details);

    public static void RefreshStatus() => CheatFlags.Notify();

    public static void Shutdown()
    {
        lock (Gate)
        {
            if (_overlays is not null)
            {
                if (_hud is not null)
                    _overlays.RemoveOverlay(_hud);
                if (_world is not null)
                    _overlays.RemoveOverlay(_world);
                if (_esp is not null)
                    _overlays.RemoveOverlay(_esp);
                if (_espLabels is not null)
                    _overlays.RemoveOverlay(_espLabels);
                if (_espPlus is not null)
                    _overlays.RemoveOverlay(_espPlus);
                if (_espStamina is not null)
                    _overlays.RemoveOverlay(_espStamina);
                if (_eyeVeil is not null)
                    _overlays.RemoveOverlay(_eyeVeil);
                if (_combatHud is not null)
                    _overlays.RemoveOverlay(_combatHud);
                if (_infoHud is not null)
                    _overlays.RemoveOverlay(_infoHud);
            }

            _menu?.Orphan();
            _menu = null;
            _hud = null;
            _world = null;
            _esp = null;
            _espLabels = null;
            _espPlus = null;
            _espStamina = null;
            _eyeVeil = null;
            _combatHud = null;
            _infoHud = null;
            _overlays = null;
            Reported.Clear();
            State.Clear();
        }

        EyeVision.Dispose();
        VisualPatches.Dispose();
        EyeZoom.Reset();
        MeleeAttack.DisposeSuppressionHook();
        RangedAim.DisposeHook();
        MeleeInput.DisposeHooks();
        Seams.ForkCaps.Invalidate();
    }

    private static void TickEsp()
    {
        var now = Environment.TickCount64;
        if (now < _nextEspMs)
            return;
        _nextEspMs = now + 100;
        try
        {
            if (_esp is { Enabled: true })
                _esp.Refresh();
            if (_espPlus is { Enabled: true })
            {
                EspVisorHud.Apply(); // re-apply after body swap / late attach
                _espPlus.Refresh();
            }
        }
        catch (Exception ex)
        {
            ReportOnce("esp", ex);
        }
    }

    public static void ToggleSilentAim() => SetSilentAimMaster(!CheatFlags.SilentAim);

    public static void ToggleSlipWalk() => SetAntiSoap(!CheatFlags.AntiSoap);

    public static void SetAntiSoap(bool on)
    {
        CheatFlags.AntiSoap = on;
        CheatFlags.Notify();
        CheatConfigStore.SaveMasters();
        Log(on ? "naki: anti-soap on" : "naki: anti-soap off");
    }

    private static void TickCombat()
    {
        try
        {
            MeleeAttack.EnsureSuppressionHook();
            MeleeTargeting.EnsureFriendsHook();
            MeleeAttack.BeginFrame();
            MeleeInput.Poll(State);
            // Markers and the counter follow the selection even if the attack tick throws later.
            PushOverlayRanks();

            if (!MeleeWorld.TryGetLocalPlayer(out var player))
            {
                SyncHud(null);
                return;
            }

            MeleeAttack.SyncCombatMode(
                player,
                State.HasActive && (CheatFlags.Melee || CheatFlags.SilentAim));

            if (!CheatFlags.Melee && !CheatFlags.SilentAim)
            {
                if (!State.HasActive)
                {
                    SyncHud(null);
                    return;
                }

                TargetCombatStore.TickAll(player, State.Selection, State.Active);
                PushOverlayRanks();
                return;
            }

            if (!State.HasActive)
            {
                SyncHud(null);
                return;
            }

            SyncHud(State.Active);

            RefreshRanks(player);
            var active = State.Active;
            var ent = IoCManager.Resolve<IEntityManager>();
            if (!ent.EntityExists(active))
            {
                State.NotifyCritOrDead(active);
                SyncHud(null);
                return;
            }

            // 03-6: crit/dead drop gated on the ACTUAL replicated MobStateComponent.CurrentState
            // confirmed for MobStateConfirmTicks CONSECUTIVE combat ticks. RaisePredictiveEvent
            // runs the swing locally, so predicted damage flips CurrentState to Critical for
            // ~one round-trip while the server never confirms crit — the 24.11 «один удар и
            // стоп» run showed that flap (or one long frame spanning the old 300 ms window)
            // dropping a live capture. A tick streak can not be faked by a single hitch; the
            // HUD counter stays a display estimate and never gates this. While the target
            // reads Alive and is in range, we keep swinging.
            var nowMs = Environment.TickCount64;
            var mob = ReadActualState(active);
            if (mob is MobState.Critical or MobState.Dead)
            {
                if (State.PollDown(active))
                {
                    LogOnceDowned(active, mob);
                    State.NotifyCritOrDead(active);
                    if (!State.HasActive)
                    {
                        SyncHud(null);
                        return;
                    }

                    active = State.Active;
                    mob = ReadActualState(active);
                }
            }
            else
            {
                State.PollStanding(active);
            }

            // Friend captured: keep the ring/HUD, but our attacks pass through them.
            if (PlayerListStore.IsFriendByUid(active))
            {
                SyncHud(active);
                return;
            }

            if (!MeleeWorld.TryReadWeapon(player, out var weapon))
            {
                SyncHud(active);
                return;
            }

            // Shared capture → route by what is in the active hand (gun vs melee).
            if (weapon.IsFirearmHeld)
            {
                LogOnceFirearm(weapon.Proto);
                if (CheatFlags.SilentAim)
                {
                    State.PreferCloserLowerHp(
                        uid => MeleeWorld.Distance(player, uid),
                        MeleeWorld.HpLeft);
                    active = State.Active;
                }

                SyncHud(active);
                // Silent aim owns firearms; melee swings never run with a gun out.
                return;
            }

            // Melee weapon in hand — only melee aim swings.
            if (!CheatFlags.Melee)
            {
                // 03-6: capture held but the melee master is off — the exact gate,
                // logged once per second, so «персонаж молчит» explains itself in the log.
                LogMiss("combat");
                SyncHud(active);
                return;
            }

            bool InRange(EntityUid uid) => MeleeWorld.InAttackRange(player, uid, weapon.LightRange);
            static bool IsStanding(EntityUid uid) =>
                MeleeWorld.ReadMobState(uid) is not (MobState.Critical or MobState.Dead);

            var inRange = InRange(active);
            if (inRange)
                State.NotifyInRange(active);
            else
                State.NotifyOutOfRange(active, nowMs);

            // Standing peer in range always beats a downed/finish-marked active.
            if (State.PreferStanding(IsStanding, InRange))
            {
                active = State.Active;
                inRange = true;
                State.NotifyInRange(active);
            }
            else if (!inRange && State.PreferInRange(InRange, IsStanding))
            {
                active = State.Active;
                inRange = true;
                State.NotifyInRange(active);
            }

            if (!State.HasActive)
            {
                SyncHud(null);
                return;
            }

            TargetCombatStore.TickAll(player, State.Selection, active);
            SyncHud(active);

            // No cadence gate on the replicated NextAttack: it lags the server by one
            // round-trip and froze the pace to a fixed slow rate for every weapon. The
            // swing itself is paced by MeleeAttack's live-rate send spacing.
            var cadence = true;
            var selfRecovery = MeleeMartialArts.NeedsSelfRecovery(player);
            if (!selfRecovery && !State.CanAttempt(active, nowMs, cadence, inRange))
            {
                // 03-6: the attack was NOT sent — log the exact blocking gate once per
                // second so the «один удар и стоп» symptom leaves a trail instead of
                // freezing silently. CanAttempt checks cadence → range → pause in order.
                LogMiss(!cadence ? "cooldown"
                    : !inRange ? "range"
                    : State.IsPaused(active, nowMs) ? "pause"
                    : "active");
                return;
            }
            if (selfRecovery && !cadence)
            {
                LogMiss("cooldown");
                return;
            }

            if (!selfRecovery && CheatFlags.FaceTarget)
                MeleeFacing.FaceTarget(player, active);

            var usedMartial = MeleeMartialArts.TryTick(player, active, weapon, out var martialOk);
            var ok = usedMartial ? martialOk : MeleeAttack.TryLightAttack(player, weapon, active);
            State.OnAttackResult(active, ok, nowMs);
            if (!ok)
            {
                // 03-6: TryLightAttack publishes the exact engine gate via LastMissReason.
                if (!usedMartial)
                    LogMiss(MeleeAttack.LastMissReason ?? "unknown");
                if (State.FailStreak == 0)
                    Log($"melee: attack refused ({MeleeWorld.NameOf(active)})");
            }
        }
        catch (Exception ex)
        {
            // Include stack once — silent per-frame NREs freeze targeting/attacks.
            ReportOnce("combat", ex);
            if (ex is NullReferenceException)
                _log?.Invoke($"melee: combat NRE at {ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
        }
    }

    private static string? _firearmLogged;

    /// <summary>03-6: next wall-clock ms a given miss reason may log again (one line per reason per second).</summary>
    private static readonly Dictionary<string, long> NextMissLogMs = new(StringComparer.Ordinal);

    /// <summary>
    /// 03-6: the miss diagnostic — one <c>melee: miss (gate)</c> line per reason per
    /// second. Enough to pinpoint a stuck gate on the next live run, never per-frame spam.
    /// </summary>
    private static void LogMiss(string reason)
    {
        var now = Environment.TickCount64;
        if (NextMissLogMs.TryGetValue(reason, out var next) && now < next)
            return;
        NextMissLogMs[reason] = now + 1000;
        Log($"melee: miss ({reason})");
    }

    private static void LogOnceFirearm(string proto)
    {
        var line = $"melee: firearm seam ({proto})";
        if (string.Equals(_firearmLogged, line, StringComparison.Ordinal))
            return;
        _firearmLogged = line;
        Log(line);
    }

    private static void RefreshRanks(EntityUid player)
    {
        var now = Environment.TickCount64;
        if (now < _nextRankMs || State.Selection.Count == 0)
        {
            PushOverlayRanks();
            return;
        }

        _nextRankMs = now + MeleeTuning.RankingRefreshMs;
        var ourDamage = 5f;
        if (MeleeWorld.TryReadWeapon(player, out var weapon) && !weapon.IsFirearmHeld)
            ourDamage = MeleeWorld.OurDamage(player, weapon);

        var snaps = new List<(EntityUid Id, TargetSnapshot Snap)>(State.Selection.Count);
        foreach (var uid in State.Selection)
        {
            if (!IoCManager.Resolve<IEntityManager>().EntityExists(uid))
                continue;
            snaps.Add((uid, MeleeWorld.BuildSnapshot(player, uid, ourDamage)));
        }

        // Friends are deprioritised: while any non-friend is captured, friends drop out of the
        // attack order (an explicit capture of a friend alone still works).
        var hasNonFriend = snaps.Any(s => !PlayerListStore.IsFriendByUid(s.Id));
        if (hasNonFriend && snaps.Count > 1)
            snaps = snaps.Where(s => !PlayerListStore.IsFriendByUid(s.Id)).ToList();

        var ordered = Ranker.Order(snaps);
        // Re-rank must not wipe a fresh capture when snapshots are not buildable this frame
        // (client hasn't replicated the uid yet, etc.) — SetOrder([]) was clearing State and blanking the top panel.
        if (ordered.Count == 0)
        {
            PushOverlayRanks();
            return;
        }

        State.SetOrder(ordered.ConvertAll(x => x.Id));
        if (ordered.Count > 0)
        {
            var parts = new List<string>(ordered.Count);
            for (var i = 0; i < ordered.Count; i++)
                parts.Add($"{i + 1}={MeleeWorld.NameOf(ordered[i].Id)}");
            Log($"melee: order {string.Join(' ', parts)}");
        }

        PushOverlayRanks();
    }

    public static void RefreshMarkers() => PushOverlayRanks();

    private static void PushOverlayRanks()
    {
        if (_hud is null || _world is null)
            return;

        TargetSlotMap.Sync(State.Selection);
        _hud.Numerals.Clear();
        _world.Boxes.Clear();
        for (var i = 0; i < State.Selection.Count; i++)
        {
            var uid = State.Selection[i];
            if (!TargetSlotMap.TryGet(uid, out var slot))
                continue;
            var active = State.HasActive && State.Active.Equals(uid);
            _hud.Numerals.Add((uid, slot, active));
            _world.Boxes.Add((uid, slot, active));
        }
    }

    private static void SyncHud(EntityUid? active)
    {
        PushOverlayRanks();
        if (active is null || !State.HasActive)
            _downedLogged = null;
    }

    private static EntityUid? _downedLogged;

    /// <summary>
    /// 03-4/03-6: the target's actual state straight from the replicated
    /// <see cref="MobStateComponent.CurrentState"/> — no estimate, no system helper
    /// indirection. The autoattack stops only on this value confirmed for
    /// <see cref="MeleeTuning.MobStateConfirmTicks"/> consecutive ticks (see PollDown in TickCombat).
    /// </summary>
    private static MobState ReadActualState(EntityUid uid)
    {
        var ent = IoCManager.Resolve<IEntityManager>();
        return ent.TryGetComponent(uid, out MobStateComponent? mob)
            ? mob.CurrentState
            : MeleeWorld.ReadMobState(uid);
    }

    private static void LogOnceDowned(EntityUid uid, MobState state)
    {
        if (_downedLogged is { } prev && prev.Equals(uid))
            return;
        _downedLogged = uid;
        Log($"melee: target {MeleeWorld.NameOf(uid)} -> {state} (keep for gib)");
    }

    private static void Install()
    {
        if (_hud is not null || IoCManager.Instance is null)
            return;

        lock (Gate)
        {
            if (_hud is not null)
                return;

            try
            {
                _menu = NakiMenuUi.Mount();
                _log?.Invoke("melee: NAKI menu mounted (F8)");
            }
            catch (Exception ex)
            {
                ReportOnce("ui-mount", ex);
            }

            _overlays = IoCManager.Resolve<IOverlayManager>();
            _hud = new MeleeHudOverlay();
            _world = new MeleeWorldOverlay();
            _esp = new EspOverlay();
            _espLabels = new EspLabelOverlay();
            _espLabels.Bind(_esp);
            _espPlus = new EspPlusOverlay();
            _espStamina = new EspStaminaOverlay();
            _eyeVeil = new EyeVeilOverlay();
            _overlays.AddOverlay(_hud);
            _overlays.AddOverlay(_world);
            _overlays.AddOverlay(_esp);
            _overlays.AddOverlay(_espLabels);
            _overlays.AddOverlay(_espPlus);
            _overlays.AddOverlay(_espStamina);
            _overlays.AddOverlay(_eyeVeil);
            _combatHud = new NakiCombatHudOverlay();
            _overlays.AddOverlay(_combatHud);
            _infoHud = new InfoHudOverlay();
            _overlays.AddOverlay(_infoHud);
            EyeVision.EnsureHook();
            Seams.ForkCaps.Invalidate();
            _ = Seams.ForkCaps.AntiSoap; // force probe + log
            _log?.Invoke("melee: overlays ready (naki+esp+portable seams)");
            EspDebugLog.Bootstrap();

            if (!CheatFlags.Melee)
                State.Clear();
        }
    }
}

