// layer: game | responsibility: owner-formula counter (crit gate on replicated MobState, gib leg via blunt) + single row formatter
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Wizard.Cheats.Melee.Logic;

namespace Wizard.Cheats.Melee;

internal static class TargetHitFeedback
{
    private static EntityUid? _watching;
    private static string? _weaponKey;
    private static float _lastDamage;
    private static float _lastBlunt;
    private static float _sampleHitDamage;
    private static float _lastHitPercent;
    private static int? _hitsRemaining;
    private static bool _hasRealSample;
    private static bool _gibMode;
    private static bool _poolKnown;
    private static bool _readyToGib;
    private static CombatGoal.Kind _goal;
    private static string? _logLine;
    private static double _hitFlashUntilRt;

    public static float LastHitPercent => _lastHitPercent;
    public static int? HitsRemaining => _hitsRemaining;
    public static bool GibMode => _gibMode;

    /// <summary>RealTime seconds until hit-flash on target brackets ends.</summary>
    public static double HitFlashUntilRt => _hitFlashUntilRt;

    public static void Clear()
    {
        _watching = null;
        _weaponKey = null;
        _lastDamage = 0f;
        _lastBlunt = 0f;
        _sampleHitDamage = 0f;
        _lastHitPercent = 0f;
        _hitsRemaining = null;
        _hasRealSample = false;
        _gibMode = false;
        _poolKnown = true;
        _readyToGib = false;
        _goal = CombatGoal.Kind.Crit;
        _logLine = null;
        _hitFlashUntilRt = 0;
    }

    /// <summary>Structured combat panel fields (existing predictions — no new formulas).</summary>
    public readonly record struct CombatSnapshot(
        string Name,
        float HpFraction,
        bool GibMode,
        float? DamagePerHitPercent,
        int? HitsRemaining,
        bool CritReady,
        bool Approximate,
        CombatGoal.Kind Goal);

    /// <summary>
    /// 03-6: the replicated <see cref="MobStateComponent.CurrentState"/> — the owner
    /// formula keys off THIS (Alive → «До крита», Critical/Dead → the blunt gib leg),
    /// not the system-helper approximation (IsIncapacitated also reads as Critical).
    /// </summary>
    private static MobState ReadReplicatedState(EntityUid uid)
    {
        var ent = IoCManager.Resolve<IEntityManager>();
        return ent.TryGetComponent(uid, out MobStateComponent? mob)
            ? mob.CurrentState
            : MeleeWorld.ReadMobState(uid);
    }

    public static bool TryGetCombatSnapshot(EntityUid target, out CombatSnapshot snap)
    {
        snap = default;
        if (!MeleeHost.State.HasActive || !MeleeHost.State.Active.Equals(target))
            return false;
        if (_watching is not { } watch || !watch.Equals(target))
            return false;

        var name = MeleeWorld.NameOf(target);
        float hpFrac;
        if (_gibMode)
            hpFrac = Math.Clamp(MeleeWorld.DamageRemainingToGib(target) / MeleeWorld.DefaultGibBluntThreshold, 0f, 1f);
        else
            hpFrac = MeleeWorld.HpLeft(target);

        float? dmgPct = _lastHitPercent > 0.05f ? _lastHitPercent : null;
        var hits = _hitsRemaining;
        // 03-6: «готов» only via the Evaluate crit leg (blunt weapon + empty gib pool);
        // a live target always shows a number.
        var critReady = _readyToGib;
        // The counter rests on a prediction until a real sample lands.
        var approx = !_hasRealSample;

        snap = new CombatSnapshot(name, hpFrac, _gibMode, dmgPct, hits, critReady, approx, _goal);
        return true;
    }

    public static void Tick(EntityUid player, EntityUid target)
    {
        // 03-6 owner formula: the counter keys off the replicated MobStateComponent.CurrentState.
        var state = ReadReplicatedState(target);
        var gibMode = state is MobState.Critical or MobState.Dead;

        string? weaponKey = null;
        float predicted = 0f;
        var profile = default(TargetSeverEstimate.DamageProfile);
        if (MeleeWorld.TryReadWeapon(player, out var weapon))
        {
            weaponKey = $"{weapon.Proto}|gun={weapon.IsFirearmHeld}|uid={weapon.WeaponUid}|gib={gibMode}";
            // 03-6: the profile is needed in BOTH modes — its blunt share decides the
            // crit leg («До гиба» vs «Этим оружием нельзя гибнуть»), the total
            // prediction drives the alive leg and the «Урон/удар» line.
            profile = TargetSeverEstimate.EstimateProfile(player, target, weapon);
            if (!gibMode)
            {
                // 03-7 owner formula: for guns the per-hit damage is the MEASURED delta of the
                // last shot (the melee prediction profile is meaningless for bullets). Until a
                // real sample exists the counter degrades to dots instead of a fake number.
                predicted = weapon.IsFirearmHeld
                    ? (_hasRealSample ? _sampleHitDamage : 0f)
                    : MeleeWorld.EstimateHitDamage(player, target, weapon);
            }
        }

        var bluntPerHit = profile.Blunt;

        // 03-6 owner formula pools: alive → replicated damage left before the crit
        // threshold; crit → the replicated blunt pool until the full gib. The
        // «X%/уд» pool is the crit threshold (alive) / the gib blunt threshold (crit).
        var critThreshold = MeleeWorld.CritThreshold(target);
        var poolKnown = gibMode || (critThreshold is { } c && c > 0.01f);
        var hpOrPoolRemaining = gibMode
            ? MeleeWorld.DamageRemainingToGib(target)
            : poolKnown ? HitToCrit.DamageRemaining(MeleeWorld.TotalDamage(target), critThreshold!.Value) : 0f;
        var displayPool = gibMode
            ? MeleeWorld.DefaultGibBluntThreshold
            : poolKnown ? critThreshold!.Value : 0f;
        var hpLeftFrac = gibMode
            ? Math.Clamp(hpOrPoolRemaining / MeleeWorld.DefaultGibBluntThreshold, 0f, 1f)
            : poolKnown ? HitToCrit.HpLeft(MeleeWorld.TotalDamage(target), critThreshold!.Value) : MeleeWorld.HpLeft(target);

        _poolKnown = poolKnown;

        var targetChanged = _watching is not { } cur || !cur.Equals(target);
        var weaponChanged = !string.Equals(_weaponKey, weaponKey, StringComparison.Ordinal);
        var modeChanged = _gibMode != gibMode;

        if (targetChanged || modeChanged)
        {
            _watching = target;
            _gibMode = gibMode;
            _lastDamage = MeleeWorld.TotalDamage(target);
            _lastBlunt = MeleeWorld.BluntDamage(target);
            _hasRealSample = false;
            _lastHitPercent = 0f;
            _weaponKey = weaponKey;
            if (!poolKnown)
                MeleeHost.Log($"hud: crit threshold not replicated for {MeleeWorld.NameOf(target)} — HP only");
            // 03-6: fresh acquire starts from the pure prediction (no sample yet) —
            // blunt per hit in crit (knife → «нельзя гибнуть»), total damage alive.
            ApplyPrediction(
                gibMode, hpOrPoolRemaining, displayPool,
                gibMode ? bluntPerHit : predicted, bluntPerHit,
                forceLog: true);
            // #region agent log
            EspDebugLog.HitOnce(
                $"{target}|{state}|{weaponKey}",
                "A",
                "TargetHitFeedback.cs:acquire",
                "target acquire/mode change",
                "{\"mob\":\"" + state +
                "\",\"gibMode\":" + (gibMode ? "true" : "false") +
                ",\"totalDmg\":" + _lastDamage.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"blunt\":" + _lastBlunt.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"pool\":" + displayPool.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"critLeft\":" + (gibMode ? 0f : hpOrPoolRemaining).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"gibPool\":" + (gibMode ? hpOrPoolRemaining : 0f).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"hpLeftFrac\":" + hpLeftFrac.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"predicted\":" + predicted.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"bluntPerHit\":" + bluntPerHit.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"hits\":" + (_hitsRemaining?.ToString() ?? "null") +
                ",\"hitPct\":" + _lastHitPercent.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"weapon\":\"" + (weaponKey ?? "") + "\"}");
            // #endregion
            return;
        }

        if (weaponChanged)
        {
            _weaponKey = weaponKey;
            _hasRealSample = false;
            _lastHitPercent = 0f;
            _lastDamage = MeleeWorld.TotalDamage(target);
            _lastBlunt = MeleeWorld.BluntDamage(target);
            ApplyPrediction(
                gibMode, hpOrPoolRemaining, displayPool,
                gibMode ? bluntPerHit : predicted, bluntPerHit,
                forceLog: true);
            return;
        }

        // Real hit: total damage and/or blunt progressed → convert delta to % of pool.
        var totalNow = MeleeWorld.TotalDamage(target);
        var bluntNow = MeleeWorld.BluntDamage(target);
        var deltaTotal = totalNow - _lastDamage;
        var deltaBlunt = bluntNow - _lastBlunt;
        _lastDamage = totalNow;
        _lastBlunt = bluntNow;

        // Gib: ignore slash-only / tiny blunt samples (was −0.1% → ~1000 to gib).
        var meaningful = gibMode
            ? deltaBlunt >= MeleeWorld.MinMeaningfulGibBlunt
            : deltaTotal > 0.05f;
        if (meaningful)
        {
            _hasRealSample = true;
            _sampleHitDamage = gibMode ? deltaBlunt : deltaTotal;
            _lastHitPercent = _poolKnown && displayPool > 0.01f
                ? HitToCrit.HitPercent(_sampleHitDamage, displayPool)
                : 0f;
            // 03-6 owner formula, the real sample feeds Evaluate: alive → measured
            // total per hit; crit → measured blunt per hit beats the profile share.
            ApplyEval(
                gibMode, hpOrPoolRemaining, _sampleHitDamage,
                gibMode ? _sampleHitDamage : bluntPerHit);
            try
            {
                _hitFlashUntilRt = Robust.Shared.IoC.IoCManager.Resolve<Robust.Shared.Timing.IGameTiming>()
                    .RealTime.TotalSeconds + 0.100;
            }
            catch
            {
                // timing unavailable
            }

            LogLine(target, predicted: false);
            return;
        }

        if (!_hasRealSample)
        {
            ApplyPrediction(
                gibMode, hpOrPoolRemaining, displayPool,
                gibMode ? bluntPerHit : predicted, bluntPerHit,
                forceLog: false);
            return;
        }

        // Sample kept, pools refreshed — re-run the owner formula on the new replicated values.
        ApplyEval(
            gibMode, hpOrPoolRemaining, _sampleHitDamage,
            gibMode ? _sampleHitDamage : bluntPerHit);
    }

    /// <summary>
    /// 03-5→03-6: THE single source of the combat row strings. The top multi-row panel
    /// (NakiCombatHudOverlay, via TargetCombatStore.TryGet snapshots) renders these
    /// exact strings.
    /// </summary>
    /// <returns>
    /// Hp — «41,1%»; Dmg — «≈6,4%»/«−6,4%» (empty when unknown); Goal —
    /// «До крита ≈7 уд.» / «До гиба ≈7 уд.» / «Этим оружием нельзя гибнуть» (crit +
    /// non-blunt, small font) / «готов» (Evaluate crit leg only); Hot — emphasize the counter.
    /// </returns>
    public static (string Hp, string Dmg, string Goal, bool Hot) FormatRowStrings(in CombatSnapshot snap)
    {
        var hp = $"{Math.Clamp(snap.HpFraction, 0f, 1f) * 100f:0.#}%";
        var dmg = snap.DamagePerHitPercent is { } pct
            ? (snap.Approximate ? "≈" : "−") + pct.ToString("0.#") + "%"
            : "";
        // VIS-02: the goal line never empties — an unknown counter degrades to «…»,
        // the goal label stays. 03-6: crit + non-blunt weapon is its own small-font
        // «нельзя гибнуть» line; «готов» only when the snapshot flag (Evaluate) says so.
        var goal = snap.CritReady
            ? "готов"
            : snap.GibMode && snap.Goal == CombatGoal.Kind.Unknown
                ? "Этим оружием нельзя гибнуть"
                : $"{CombatGoal.LabelRu(snap.Goal)} {CombatGoal.ValueOrDots(snap.HitsRemaining, snap.Approximate)}";
        var hot = snap.CritReady || (snap.HitsRemaining is { } n && n <= 5);
        return (hp, dmg, goal, hot);
    }

    /// <summary>03-6: one counter source — Evaluate feeds the goal kind, the hits and «готов».</summary>
    private static void ApplyEval(bool gibMode, float hpOrPoolRemaining, float perHit, float bluntPerHit)
    {
        // No replicated crit threshold → the alive counter degrades to dots.
        if (!_poolKnown)
            perHit = 0f;
        var eval = CombatGoal.Evaluate(gibMode, hpOrPoolRemaining, perHit, bluntPerHit);
        _goal = CombatGoal.KindOf(eval.Label);
        _hitsRemaining = eval.Hits;
        _readyToGib = eval.Ready;
    }

    private static void ApplyPrediction(
        bool gibMode,
        float hpOrPoolRemaining,
        float displayPool,
        float perHit,
        float bluntPerHit,
        bool forceLog)
    {
        if (perHit <= 0.01f || displayPool <= 0.01f)
        {
            // Reason #3 of the empty square: no usable prediction → the counter is dots.
            // Real samples already taken stay untouched; the log line is not reset (no flicker).
            ApplyEval(gibMode, hpOrPoolRemaining, 0f, bluntPerHit);
            return;
        }

        _sampleHitDamage = perHit;
        _lastHitPercent = HitToCrit.HitPercent(perHit, displayPool);
        ApplyEval(gibMode, hpOrPoolRemaining, perHit, bluntPerHit);
        if (_watching is { } target)
            LogLine(target, predicted: true, forceLog);
    }

    private static void LogLine(EntityUid target, bool predicted, bool forceLog = false)
    {
        var value = CombatGoal.ValueOrDots(_hitsRemaining, !_hasRealSample);
        var goal = _goal switch
        {
            CombatGoal.Kind.Crit => "crit",
            CombatGoal.Kind.FullGib => "gib",
            _ => "none",
        };
        string line;
        if (_gibMode && _goal == CombatGoal.Kind.Unknown)
            line = $"est: {MeleeWorld.NameOf(target)} no blunt per hit — этим оружием нельзя гибнуть";
        else if (predicted)
            line = $"est: {MeleeWorld.NameOf(target)} ~{_lastHitPercent:0.#}%/hit · {value} to {goal}";
        else
            line = $"hit: {MeleeWorld.NameOf(target)} −{_lastHitPercent:0.#}% · {value} to {goal}";

        if (!forceLog && string.Equals(_logLine, line, StringComparison.Ordinal))
            return;
        _logLine = line;
        MeleeHost.Log(line);
    }
}
