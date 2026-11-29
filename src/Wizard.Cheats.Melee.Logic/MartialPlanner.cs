// layer: game | responsibility: pure martial-style combo selection (ported from the old cheat's Goob tables)
namespace Wizard.Cheats.Melee.Logic;

/// <summary>
/// Goob's <c>MartialArtsForms</c> enum, mirrored as a portable style id so the decision
/// table can be tested without the content assembly.
/// </summary>
public enum MartialStyle : byte
{
    CorporateJudo,
    Cqc,
    SleepingCarp,
    Capoeira,
    KungFuDragon,
    Ninjutsu,
    HellRip,
    Mimejutsu,
    Unknown,
}

/// <summary>Which branch of the style table the plan came from — used for logging and self-recovery.</summary>
public enum MartialPhase : byte
{
    Default,
    KickUp,
    Downed,
    Armed,
    StamCrit,
    KneeHaul,
    MimeExecution,
}

/// <summary>Live context the planner needs. Pure booleans — no engine types.</summary>
public readonly record struct MartialContext(
    bool SelfDown,
    bool TargetDown,
    bool TargetArmed,
    bool StaminaCritical,
    int Hauls = 0)
{
    /// <summary>How many Knee Hauls (SleepingCarp) run before switching to Gnashing Teeth.</summary>
    public const int KneeHaulsBeforeGnash = 2;
}

/// <summary>
/// The full Goob combo table (Resources/Prototypes/.../MartialArts/*.yml) as a context
/// picker. Priority: get up (self prone) → style default → armed/downed refinement.
/// </summary>
public static class MartialPlanner
{
    public static bool PerformsOnSelf(MartialStyle style, MartialPhase phase) =>
        style == MartialStyle.Capoeira && phase == MartialPhase.KickUp;

    public static IReadOnlyList<MeleeIntent> Pick(
        MartialStyle style,
        in MartialContext ctx,
        out MartialPhase phase)
    {
        // A prone self must recover first — Capoeira's Kick Up combo is Disarm+Disarm on self.
        if (ctx.SelfDown)
        {
            phase = MartialPhase.KickUp;
            return style == MartialStyle.Capoeira
                ? ComboPlan.CapoeiraKickUp()
                : ComboPlan.DefaultStanding();
        }

        switch (style)
        {
            case MartialStyle.Capoeira:
                if (ctx.TargetDown)
                {
                    phase = MartialPhase.Downed;
                    return ComboPlan.CapoeiraCircleKick();
                }

                phase = ctx.TargetArmed ? MartialPhase.Armed : MartialPhase.Default;
                return ctx.TargetArmed ? ComboPlan.CapoeiraPushKick() : ComboPlan.CapoeiraSpinKick();

            case MartialStyle.SleepingCarp:
                if (!ctx.TargetDown)
                {
                    phase = ctx.TargetArmed ? MartialPhase.Armed : MartialPhase.Default;
                    return ComboPlan.CarpWaves();
                }

                if (ctx.Hauls < MartialContext.KneeHaulsBeforeGnash)
                {
                    phase = MartialPhase.KneeHaul;
                    return ComboPlan.CarpKneeHaul();
                }

                phase = MartialPhase.Downed;
                return ComboPlan.CarpGnashing();

            case MartialStyle.Cqc:
                if (ctx.TargetArmed)
                {
                    phase = MartialPhase.Armed;
                    return ComboPlan.CqcPressure();
                }

                if (ctx.StaminaCritical || ctx.TargetDown)
                {
                    phase = MartialPhase.StamCrit;
                    return ctx.TargetDown ? ComboPlan.CqcSlam() : ComboPlan.CqcKick();
                }

                phase = MartialPhase.StamCrit;
                return ComboPlan.CqcRestrain();

            case MartialStyle.CorporateJudo:
                if (ctx.TargetArmed)
                {
                    phase = MartialPhase.Armed;
                    return ComboPlan.JudoDiscombobulate();
                }

                if (ctx.TargetDown)
                {
                    phase = MartialPhase.Downed;
                    return ComboPlan.JudoArmbar();
                }

                phase = MartialPhase.Default;
                return ComboPlan.JudoThrow();

            case MartialStyle.Mimejutsu:
                phase = MartialPhase.MimeExecution;
                return ComboPlan.MimeSilentExecution();

            case MartialStyle.KungFuDragon:
                if (ctx.TargetArmed)
                {
                    phase = MartialPhase.Armed;
                    return ComboPlan.DragonClaw();
                }

                if (ctx.TargetDown)
                {
                    phase = MartialPhase.Downed;
                    return ComboPlan.DragonTail();
                }

                phase = MartialPhase.Default;
                return ComboPlan.DragonStrike();

            case MartialStyle.Ninjutsu:
                if (ctx.TargetArmed || ctx.TargetDown)
                {
                    phase = MartialPhase.Armed;
                    return ComboPlan.NinjutsuDirtyKill();
                }

                phase = MartialPhase.Default;
                return ComboPlan.NinjutsuBiteTheDust();

            case MartialStyle.HellRip:
                if (ctx.TargetDown)
                {
                    phase = MartialPhase.Downed;
                    return ComboPlan.HellRipHeadRip();
                }

                if (ctx.TargetArmed)
                {
                    phase = MartialPhase.Armed;
                    return ComboPlan.HellRipDropKick();
                }

                phase = MartialPhase.Default;
                return ComboPlan.HellRipTearDown();

            default:
                phase = ctx.TargetArmed ? MartialPhase.Armed : MartialPhase.Default;
                return CqcPlan.Steps(CqcPlan.Pick(
                    hasWeapon: ctx.TargetArmed,
                    stamCrit: ctx.StaminaCritical,
                    hardCrit: ctx.TargetDown));
        }
    }
}
