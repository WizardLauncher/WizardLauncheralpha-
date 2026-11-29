// layer: game | responsibility: pure martial-arts intent sequences and divergence restart
namespace Wizard.Cheats.Melee.Logic;

public enum MeleeIntent
{
    Harm,
    HarmLight,
    Disarm,
    Grab,
    Hug,
}

public sealed class ComboPlan
{
    private readonly List<MeleeIntent> _steps = new();
    private int _index;

    public IReadOnlyList<MeleeIntent> Steps => _steps;
    public int Index => _index;
    public bool Complete => _index >= _steps.Count;
    public MeleeIntent? Current => Complete ? null : _steps[_index];

    public void Set(IEnumerable<MeleeIntent> steps)
    {
        _steps.Clear();
        _steps.AddRange(steps);
        _index = 0;
    }

    public void Restart() => _index = 0;

    public void Advance()
    {
        if (!Complete)
            _index++;
    }

    public bool MatchesPrefix(IReadOnlyList<MeleeIntent> lastAttacks)
    {
        if (lastAttacks.Count > _index)
            return false;

        for (var i = 0; i < lastAttacks.Count; i++)
        {
            if (!_steps[i].Equals(lastAttacks[i]))
                return false;
        }

        return true;
    }

    public void SyncFromLastAttacks(IReadOnlyList<MeleeIntent> lastAttacks)
    {
        if (!MatchesPrefix(lastAttacks))
        {
            Restart();
            return;
        }

        _index = lastAttacks.Count;
    }

    public static IReadOnlyList<MeleeIntent> DefaultStanding() =>
        [MeleeIntent.Harm, MeleeIntent.Harm, MeleeIntent.Disarm];

    /// <summary>Crashing Waves (#2) — standing only (Harm+Disarm).</summary>
    public static IReadOnlyList<MeleeIntent> CarpWaves() =>
        [MeleeIntent.Harm, MeleeIntent.Disarm];

    /// <summary>Knee Haul / Киль-Хол (#1) — downed: stun + disarm (Harm+Grab).</summary>
    public static IReadOnlyList<MeleeIntent> CarpKneeHaul() =>
        [MeleeIntent.Harm, MeleeIntent.Grab];

    /// <summary>Gnashing Teeth (#3) — downed+stunned finish (Harm+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> CarpGnashing() =>
        [MeleeIntent.Harm, MeleeIntent.Harm];

    // Back-compat aliases used by older tests/callers.
    public static IReadOnlyList<MeleeIntent> CarpStanding() => CarpWaves();
    public static IReadOnlyList<MeleeIntent> CarpProne() => CarpGnashing();

    /// <summary>Capoeira SpinKick — standing knockdown (Grab+Harm+Disarm+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> CapoeiraSpinKick() =>
        [MeleeIntent.Grab, MeleeIntent.Harm, MeleeIntent.Disarm, MeleeIntent.Harm];

    /// <summary>Capoeira CircleKick — grind downed target (Disarm+Disarm+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> CapoeiraCircleKick() =>
        [MeleeIntent.Disarm, MeleeIntent.Disarm, MeleeIntent.Harm];

    /// <summary>Capoeira PushKick — disarm into a two-hit shove (Grab+Harm+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> CapoeiraPushKick() =>
        [MeleeIntent.Grab, MeleeIntent.Harm, MeleeIntent.Harm];

    /// <summary>Capoeira SweepKick — low sweep into a disarm (Harm+Harm+Disarm).</summary>
    public static IReadOnlyList<MeleeIntent> CapoeiraSweepKick() =>
        [MeleeIntent.Harm, MeleeIntent.Harm, MeleeIntent.Disarm];

    /// <summary>Capoeira KickUp — get up from prone (Disarm+Disarm on self).</summary>
    public static IReadOnlyList<MeleeIntent> CapoeiraKickUp() =>
        [MeleeIntent.Disarm, MeleeIntent.Disarm];

    /// <summary>CorporateJudo Throw — clinch then throw (Grab+Disarm), knockdown.</summary>
    public static IReadOnlyList<MeleeIntent> JudoThrow() =>
        [MeleeIntent.Grab, MeleeIntent.Disarm];

    /// <summary>CorporateJudo Armbar — lock down a prone target (Disarm+Disarm+Grab).</summary>
    public static IReadOnlyList<MeleeIntent> JudoArmbar() =>
        [MeleeIntent.Disarm, MeleeIntent.Disarm, MeleeIntent.Grab];

    /// <summary>CorporateJudo WheelThrow — stamina nuke (Grab+Disarm+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> JudoWheelThrow() =>
        [MeleeIntent.Grab, MeleeIntent.Disarm, MeleeIntent.Harm];

    /// <summary>CorporateJudo Discombobulate — strip the active hand (Disarm+Grab).</summary>
    public static IReadOnlyList<MeleeIntent> JudoDiscombobulate() =>
        [MeleeIntent.Disarm, MeleeIntent.Grab];

    /// <summary>CorporateJudo EyePoke — quick disarm poke (Disarm+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> JudoEyePoke() =>
        [MeleeIntent.Disarm, MeleeIntent.Harm];

    /// <summary>CQC Consecutive — three-hit disarm chain (Disarm+Disarm+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> CqcConsecutive() =>
        [MeleeIntent.Disarm, MeleeIntent.Disarm, MeleeIntent.Harm];

    /// <summary>CQC Slam — grab and slam a prone target (Grab+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> CqcSlam() =>
        [MeleeIntent.Grab, MeleeIntent.Harm];

    /// <summary>
    /// Mimejutsu Silent Execution (#1 in guidebook) — only combo we run for Mimejutsu.
    /// Goob: Harm → Grab → Harm → Disarm (bone break on selected limb).
    /// </summary>
    public static IReadOnlyList<MeleeIntent> MimeSilentExecution() =>
        [MeleeIntent.Harm, MeleeIntent.Grab, MeleeIntent.Harm, MeleeIntent.Disarm];

    /// <summary>Mimejutsu Silencer — grab + disarm choke (Grab+Disarm).</summary>
    public static IReadOnlyList<MeleeIntent> MimeSilencer() =>
        [MeleeIntent.Grab, MeleeIntent.Disarm];

    /// <summary>Mimejutsu Mimechucks — invisible nunchucks (Disarm+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> MimeMimechucks() =>
        [MeleeIntent.Disarm, MeleeIntent.Harm];

    /// <summary>Mimejutsu Silent Palm — two palms (Harm+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> MimeSilentPalm() =>
        [MeleeIntent.Harm, MeleeIntent.Harm];

    /// <summary>KungFuDragon DragonClaw — double disarm claw (Disarm+Disarm).</summary>
    public static IReadOnlyList<MeleeIntent> DragonClaw() =>
        [MeleeIntent.Disarm, MeleeIntent.Disarm];

    /// <summary>KungFuDragon DragonTail — sweep into a disarm (Disarm+Grab+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> DragonTail() =>
        [MeleeIntent.Disarm, MeleeIntent.Grab, MeleeIntent.Harm];

    /// <summary>KungFuDragon DragonStrike — the big three-hit finisher (Disarm+Harm+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> DragonStrike() =>
        [MeleeIntent.Disarm, MeleeIntent.Harm, MeleeIntent.Harm];

    /// <summary>Ninjutsu BiteTheDust — strike and drag down (Harm+Grab).</summary>
    public static IReadOnlyList<MeleeIntent> NinjutsuBiteTheDust() =>
        [MeleeIntent.Harm, MeleeIntent.Grab];

    /// <summary>Ninjutsu DirtyKill — double disarm finisher (Disarm+Disarm).</summary>
    public static IReadOnlyList<MeleeIntent> NinjutsuDirtyKill() =>
        [MeleeIntent.Disarm, MeleeIntent.Disarm];

    /// <summary>HellRip DropKick — flying dropkick (Disarm+Disarm).</summary>
    public static IReadOnlyList<MeleeIntent> HellRipDropKick() =>
        [MeleeIntent.Disarm, MeleeIntent.Disarm];

    /// <summary>HellRip HeadRip — three slashes then a grab (Harm+Harm+Harm+Grab).</summary>
    public static IReadOnlyList<MeleeIntent> HellRipHeadRip() =>
        [MeleeIntent.Harm, MeleeIntent.Harm, MeleeIntent.Harm, MeleeIntent.Grab];

    /// <summary>HellRip TearDown — slash, disarm, then grab down (Harm+Disarm+Grab).</summary>
    public static IReadOnlyList<MeleeIntent> HellRipTearDown() =>
        [MeleeIntent.Harm, MeleeIntent.Disarm, MeleeIntent.Grab];

    /// <summary>HellRip Slam — disarm into a slam (Disarm+Harm).</summary>
    public static IReadOnlyList<MeleeIntent> HellRipSlam() =>
        [MeleeIntent.Disarm, MeleeIntent.Harm];

    /// <summary>CQC Pressure — strip active hand (Disarm → Grab).</summary>
    public static IReadOnlyList<MeleeIntent> CqcPressure() =>
        [MeleeIntent.Disarm, MeleeIntent.Grab];

    /// <summary>CQC Restrain / Удержание — stam grind (Grab → Grab).</summary>
    public static IReadOnlyList<MeleeIntent> CqcRestrain() =>
        [MeleeIntent.Grab, MeleeIntent.Grab];

    /// <summary>CQC Kick / Пинок — finish stam-crit (Harm → Harm).</summary>
    public static IReadOnlyList<MeleeIntent> CqcKick() =>
        [MeleeIntent.Harm, MeleeIntent.Harm];

    public static bool StyleOutranksHeldWeapon(int weaponRank, bool styleKnown) =>
        styleKnown && weaponRank <= 2;
}

/// <summary>
/// Context priority for the combo table: a critically-downed target gets a finisher, an
/// armed target gets a disarm-lead, everything else keeps the style default. Downed-self
/// is handled earlier (KickUp / stand up) before any combo is picked.
/// </summary>
public enum ComboPriority
{
    Default,
    ArmedTarget,
    Crit,
}

public static class ComboPriorityRule
{
    public static ComboPriority For(bool targetCritical, bool targetArmed) =>
        targetCritical ? ComboPriority.Crit
        : targetArmed ? ComboPriority.ArmedTarget
        : ComboPriority.Default;
}

/// <summary>CQC script phase for tests and logging.</summary>
public enum CqcPhase : byte
{
    Pressure,
    Restrain,
    Kick,
}

public static class CqcPlan
{
    /// <summary>
    /// Weapon in hand → Pressure. Stam-crit (and not hard-crit) → Kick.
    /// Else if still fighting → Restrain. Hard-crit → Kick finish.
    /// </summary>
    public static CqcPhase Pick(bool hasWeapon, bool stamCrit, bool hardCrit)
    {
        if (hasWeapon)
            return CqcPhase.Pressure;
        if (hardCrit)
            return CqcPhase.Kick;
        if (stamCrit)
            return CqcPhase.Kick;
        return CqcPhase.Restrain;
    }

    public static IReadOnlyList<MeleeIntent> Steps(CqcPhase phase) => phase switch
    {
        CqcPhase.Pressure => ComboPlan.CqcPressure(),
        CqcPhase.Kick => ComboPlan.CqcKick(),
        _ => ComboPlan.CqcRestrain(),
    };
}

/// <summary>Body-part cycle for Mimejutsu Silent Execution: hands → legs → head → arms.</summary>
public enum MimBodyCycle : byte
{
    Hands = 0,
    Legs = 1,
    Head = 2,
    Arms = 3,
}

public static class MimBodyCycleUtil
{
    public static MimBodyCycle Next(MimBodyCycle current) =>
        (MimBodyCycle)(((int)current + 1) % 4);

    public static string Label(MimBodyCycle part) => part switch
    {
        MimBodyCycle.Hands => "hands",
        MimBodyCycle.Legs => "legs",
        MimBodyCycle.Head => "head",
        MimBodyCycle.Arms => "arms",
        _ => "hands",
    };
}
