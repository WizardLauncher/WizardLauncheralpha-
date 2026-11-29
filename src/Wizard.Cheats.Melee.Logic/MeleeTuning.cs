// layer: game | responsibility: all melee cheat tuning constants in one place
namespace Wizard.Cheats.Melee.Logic;

public static class MeleeTuning
{
    public const int MaxSelection = 8;
    public const int RetryFailThreshold = 3;
    public const int RetryPauseMs = 250;
    public const int OutOfRangeDropMs = 5000;
    public const int RankingRefreshMs = 100;

    /// <summary>Combat-mode toggle retry interval (ms): until the server confirms, at most one attempt per interval.</summary>
    public const int CombatToggleRetryMs = 500;

    /// <summary>
    /// 03-4/03-5: minimum interval between combat-mode toggles (ms). The 24.11 live run
    /// showed the transition toggle re-sent every frame while the replicated flag was
    /// still in flight (~100 ms), so the server flipped combat mode back and forth and
    /// the chat spammed «Боевой режим включён/отключён». One toggle per interval max;
    /// 300 → 400 in 03-5 — repeats at 300 still landed inside the replication window.
    /// </summary>
    public const int CombatToggleCooldownMs = 400;

    /// <summary>
    /// 03-6: extra send spacing on top of 1/rate (ms) — the replicated NextAttack lags the
    /// server by up to one round-trip, so a swing sent exactly at the replicated interval can
    /// arrive before the server advanced its own cooldown. The buffer keeps every swing
    /// registered (fixes the every-other-hit rollback).
    /// </summary>
    public const int AttackSpacingBufferMs = 150;

    /// <summary>
    /// 03-5: how long a sent toggle waits for the replicated IsInCombatMode to catch up
    /// with the send before a retry is allowed (ms). While a toggle is in flight, a
    /// second send would flip the server back — the actual source of the chat spam.
    /// </summary>
    public const int CombatTogglePendingTimeoutMs = 400;

    /// <summary>Log a toggle retry only every Nth attempt (log spam guard).</summary>
    public const int CombatToggleAttemptLogEvery = 3;

    /// <summary>
    /// 03-6: how many CONSECUTIVE combat ticks the replicated
    /// MobStateComponent.CurrentState must read Critical/Dead before the autoattack
    /// treats it as the actual mob state and drops the capture (finish-marked stay).
    /// Predicted swing damage flips CurrentState to Critical on the client for ~one
    /// round-trip while the server never confirms crit — a tick streak (unlike the
    /// 03-4/03-5 300 ms time window) can not be faked by a single long frame.
    /// 15 ticks ≈ 250 ms at 60 FPS.
    /// </summary>
    public const int MobStateConfirmTicks = 15;

    /// <summary>
    /// 03-6: live.Attacking replicated true this long after our swing without
    /// clearing means the windup never resolved (the «один удар и стоп» candidate):
    /// send ONE StopAttackEvent — the same event vanilla sends on key release — so
    /// the server closes the swing and the pace resumes.
    /// </summary>
    public const int AttackStuckMs = 1500;

    /// <summary>
    /// Mirror estimate of a humanoid body-part integrity pool for the «До отсечения»
    /// counter. Calibrated against the reference (Goob-Station Resources/Prototypes/
    /// Body/Parts/base.yml): humanoid arms/legs pin integrity 80 (hands 50, feet 60) —
    /// 80 is the typical aimed limb. Part integrity itself is server-side woundable
    /// state (exactly like MeleeWorld.DefaultGibBluntThreshold=400 mirrors
    /// MobDamageable), so counters built on this pool always render ≈.
    /// </summary>
    public const float DefaultPartIntegrity = 80f;

    /// <summary>
    /// Mirror estimate of the blunt pool until the head is destroyed («До гиба головы»).
    /// Calibrated against the reference: humanoid head pins integrity 125 in base.yml
    /// ("Decaps should happen after the person is already dead"). Same mirrored-estimate
    /// status — counters built on it always render ≈.
    /// </summary>
    public const float DefaultHeadGibBlunt = 125f;

    // 0 = exact weapon reach (MeleeWeaponSystem.InRange). Was 0.15 for latency slack.
    public const float RangeMargin = 0f;

    public const float WHp = 1.0f;
    public const float WThreat = 1.0f;
    public const float WArmor = 1.0f;
    public const float WDistance = 0.25f;

    /// <summary>ESP range when Eye is off (tiles).</summary>
    public const float EspRangeNear = 56f;

    /// <summary>ESP / Eye mid layer (tiles).</summary>
    public const float EspRangeMid = 96f;

    /// <summary>ESP / Eye far layer (tiles).</summary>
    public const float EspRangeFar = 128f;

    /// <summary>Soft veil alpha for Eye layers 1..3 (lower = clearer wall vision).</summary>
    public static readonly float[] EyeVeilAlpha = [0f, 0.32f, 0.22f, 0.12f];
}
