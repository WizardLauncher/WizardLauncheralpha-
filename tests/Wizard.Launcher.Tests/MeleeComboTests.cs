// layer: test | responsibility: martial combo plan and style-vs-weapon rules
using Wizard.Cheats.Melee.Logic;

namespace Wizard.Launcher.Tests;

public sealed class MeleeComboTests
{
    [Fact]
    public void Martial_intent_maps_buttons()
    {
        Assert.Equal(MeleeIntent.Harm, Map(lmb: true, rmb: false, ctrl: false));
        Assert.Equal(MeleeIntent.Disarm, Map(lmb: false, rmb: true, ctrl: false));
        Assert.Equal(MeleeIntent.Grab, Map(lmb: false, rmb: true, ctrl: true));
    }

    [Fact]
    public void Style_outranks_kitchen_knife()
    {
        Assert.True(ComboPlan.StyleOutranksHeldWeapon(weaponRank: 2, styleKnown: true));
    }

    [Fact]
    public void Style_does_not_outrank_axe()
    {
        Assert.False(ComboPlan.StyleOutranksHeldWeapon(weaponRank: 3, styleKnown: true));
    }

    [Fact]
    public void Blocked_style_falls_back_to_weapon()
    {
        Assert.False(ComboPlan.StyleOutranksHeldWeapon(weaponRank: 1, styleKnown: false));
    }

    [Fact]
    public void Plan_restarts_on_divergence()
    {
        var plan = new ComboPlan();
        plan.Set(ComboPlan.DefaultStanding());
        plan.Advance();
        plan.SyncFromLastAttacks([MeleeIntent.Disarm]);
        Assert.Equal(0, plan.Index);
    }

    [Fact]
    public void Carp_phase_plans_match_goob_combos()
    {
        Assert.Equal(ComboPlan.CarpWaves(), [MeleeIntent.Harm, MeleeIntent.Disarm]);
        Assert.Equal(ComboPlan.CarpKneeHaul(), [MeleeIntent.Harm, MeleeIntent.Grab]);
        Assert.Equal(ComboPlan.CarpGnashing(), [MeleeIntent.Harm, MeleeIntent.Harm]);
        Assert.Equal(ComboPlan.CarpStanding(), ComboPlan.CarpWaves());
        Assert.Equal(ComboPlan.CarpProne(), ComboPlan.CarpGnashing());
    }

    [Fact]
    public void Capoeira_phase_plans_match_goob_combos()
    {
        Assert.Equal(ComboPlan.CapoeiraSpinKick(),
            [MeleeIntent.Grab, MeleeIntent.Harm, MeleeIntent.Disarm, MeleeIntent.Harm]);
        Assert.Equal(ComboPlan.CapoeiraCircleKick(),
            [MeleeIntent.Disarm, MeleeIntent.Disarm, MeleeIntent.Harm]);
        Assert.Equal(ComboPlan.CapoeiraKickUp(),
            [MeleeIntent.Disarm, MeleeIntent.Disarm]);
    }

    [Fact]
    public void Mime_silent_execution_is_harm_grab_harm_disarm()
    {
        Assert.Equal(ComboPlan.MimeSilentExecution(),
            [MeleeIntent.Harm, MeleeIntent.Grab, MeleeIntent.Harm, MeleeIntent.Disarm]);
    }

    [Fact]
    public void Mim_body_cycle_hands_legs_head_arms()
    {
        Assert.Equal(MimBodyCycle.Legs, MimBodyCycleUtil.Next(MimBodyCycle.Hands));
        Assert.Equal(MimBodyCycle.Head, MimBodyCycleUtil.Next(MimBodyCycle.Legs));
        Assert.Equal(MimBodyCycle.Arms, MimBodyCycleUtil.Next(MimBodyCycle.Head));
        Assert.Equal(MimBodyCycle.Hands, MimBodyCycleUtil.Next(MimBodyCycle.Arms));
    }

    [Fact]
    public void Cqc_plans_match_goob_yml()
    {
        Assert.Equal(ComboPlan.CqcPressure(), [MeleeIntent.Disarm, MeleeIntent.Grab]);
        Assert.Equal(ComboPlan.CqcRestrain(), [MeleeIntent.Grab, MeleeIntent.Grab]);
        Assert.Equal(ComboPlan.CqcKick(), [MeleeIntent.Harm, MeleeIntent.Harm]);
    }

    [Theory]
    [InlineData(true, false, false, CqcPhase.Pressure)]
    [InlineData(false, false, false, CqcPhase.Restrain)]
    [InlineData(false, true, false, CqcPhase.Kick)]
    [InlineData(false, false, true, CqcPhase.Kick)]
    [InlineData(false, true, true, CqcPhase.Kick)]
    [InlineData(true, true, false, CqcPhase.Pressure)]
    public void Cqc_phase_script(bool weapon, bool stamCrit, bool hardCrit, CqcPhase expected)
    {
        Assert.Equal(expected, CqcPlan.Pick(weapon, stamCrit, hardCrit));
    }

    private static MeleeIntent Map(bool lmb, bool rmb, bool ctrl)
    {
        if (rmb && ctrl)
            return MeleeIntent.Grab;
        if (rmb)
            return MeleeIntent.Disarm;
        return MeleeIntent.Harm;
    }

    [Fact]
    public void Crit_target_gets_finisher_priority()
    {
        Assert.Equal(ComboPriority.Crit, ComboPriorityRule.For(targetCritical: true, targetArmed: true));
        Assert.Equal(ComboPriority.Crit, ComboPriorityRule.For(targetCritical: true, targetArmed: false));
    }

    [Fact]
    public void Armed_target_gets_disarm_priority()
    {
        Assert.Equal(ComboPriority.ArmedTarget, ComboPriorityRule.For(targetCritical: false, targetArmed: true));
    }

    [Fact]
    public void Plain_target_keeps_style_default()
    {
        Assert.Equal(ComboPriority.Default, ComboPriorityRule.For(targetCritical: false, targetArmed: false));
    }

    [Fact]
    public void Every_goob_style_combo_table_is_present()
    {
        Assert.Equal(ComboPlan.CapoeiraPushKick(), [MeleeIntent.Grab, MeleeIntent.Harm, MeleeIntent.Harm]);
        Assert.Equal(ComboPlan.CapoeiraSweepKick(), [MeleeIntent.Harm, MeleeIntent.Harm, MeleeIntent.Disarm]);
        Assert.Equal(ComboPlan.JudoThrow(), [MeleeIntent.Grab, MeleeIntent.Disarm]);
        Assert.Equal(ComboPlan.JudoArmbar(), [MeleeIntent.Disarm, MeleeIntent.Disarm, MeleeIntent.Grab]);
        Assert.Equal(ComboPlan.JudoWheelThrow(), [MeleeIntent.Grab, MeleeIntent.Disarm, MeleeIntent.Harm]);
        Assert.Equal(ComboPlan.JudoDiscombobulate(), [MeleeIntent.Disarm, MeleeIntent.Grab]);
        Assert.Equal(ComboPlan.JudoEyePoke(), [MeleeIntent.Disarm, MeleeIntent.Harm]);
        Assert.Equal(ComboPlan.CqcConsecutive(), [MeleeIntent.Disarm, MeleeIntent.Disarm, MeleeIntent.Harm]);
        Assert.Equal(ComboPlan.CqcSlam(), [MeleeIntent.Grab, MeleeIntent.Harm]);
        Assert.Equal(ComboPlan.MimeSilencer(), [MeleeIntent.Grab, MeleeIntent.Disarm]);
        Assert.Equal(ComboPlan.MimeMimechucks(), [MeleeIntent.Disarm, MeleeIntent.Harm]);
        Assert.Equal(ComboPlan.MimeSilentPalm(), [MeleeIntent.Harm, MeleeIntent.Harm]);
        Assert.Equal(ComboPlan.DragonClaw(), [MeleeIntent.Disarm, MeleeIntent.Disarm]);
        Assert.Equal(ComboPlan.DragonTail(), [MeleeIntent.Disarm, MeleeIntent.Grab, MeleeIntent.Harm]);
        Assert.Equal(ComboPlan.DragonStrike(), [MeleeIntent.Disarm, MeleeIntent.Harm, MeleeIntent.Harm]);
        Assert.Equal(ComboPlan.NinjutsuBiteTheDust(), [MeleeIntent.Harm, MeleeIntent.Grab]);
        Assert.Equal(ComboPlan.NinjutsuDirtyKill(), [MeleeIntent.Disarm, MeleeIntent.Disarm]);
        Assert.Equal(ComboPlan.HellRipDropKick(), [MeleeIntent.Disarm, MeleeIntent.Disarm]);
        Assert.Equal(ComboPlan.HellRipHeadRip(),
            [MeleeIntent.Harm, MeleeIntent.Harm, MeleeIntent.Harm, MeleeIntent.Grab]);
        Assert.Equal(ComboPlan.HellRipTearDown(), [MeleeIntent.Harm, MeleeIntent.Disarm, MeleeIntent.Grab]);
        Assert.Equal(ComboPlan.HellRipSlam(), [MeleeIntent.Disarm, MeleeIntent.Harm]);
    }

    [Theory]
    [InlineData(MartialStyle.Capoeira, false, false, false, MartialPhase.Default, new[] { "Grab", "Harm", "Disarm", "Harm" })]
    [InlineData(MartialStyle.Capoeira, false, true, false, MartialPhase.Downed, new[] { "Disarm", "Disarm", "Harm" })]
    [InlineData(MartialStyle.Capoeira, false, false, true, MartialPhase.Armed, new[] { "Grab", "Harm", "Harm" })]
    [InlineData(MartialStyle.Capoeira, true, false, false, MartialPhase.KickUp, new[] { "Disarm", "Disarm" })]
    [InlineData(MartialStyle.SleepingCarp, false, false, false, MartialPhase.Default, new[] { "Harm", "Disarm" })]
    [InlineData(MartialStyle.SleepingCarp, false, true, false, MartialPhase.KneeHaul, new[] { "Harm", "Grab" })]
    [InlineData(MartialStyle.Cqc, false, false, true, MartialPhase.Armed, new[] { "Disarm", "Grab" })]
    [InlineData(MartialStyle.CorporateJudo, false, false, true, MartialPhase.Armed, new[] { "Disarm", "Grab" })]
    [InlineData(MartialStyle.KungFuDragon, false, false, false, MartialPhase.Default, new[] { "Disarm", "Harm", "Harm" })]
    [InlineData(MartialStyle.Ninjutsu, false, false, false, MartialPhase.Default, new[] { "Harm", "Grab" })]
    [InlineData(MartialStyle.HellRip, false, true, false, MartialPhase.Downed, new[] { "Harm", "Harm", "Harm", "Grab" })]
    [InlineData(MartialStyle.Mimejutsu, false, false, false, MartialPhase.MimeExecution, new[] { "Harm", "Grab", "Harm", "Disarm" })]
    public void Planner_picks_goob_combo_by_context(
        MartialStyle style, bool selfDown, bool targetDown, bool armed, MartialPhase expectedPhase, string[] expected)
    {
        var ctx = new MartialContext(selfDown, targetDown, armed, StaminaCritical: false);
        var steps = MartialPlanner.Pick(style, ctx, out var phase);

        Assert.Equal(expectedPhase, phase);
        Assert.Equal(expected, steps.Select(i => i.ToString()));
    }

    [Fact]
    public void Carp_knee_haul_run_twice_then_gnashing_teeth()
    {
        var first = MartialPlanner.Pick(
            MartialStyle.SleepingCarp,
            new MartialContext(SelfDown: false, TargetDown: true, TargetArmed: false, StaminaCritical: false, Hauls: 0),
            out var p1);
        var second = MartialPlanner.Pick(
            MartialStyle.SleepingCarp,
            new MartialContext(false, true, false, false, Hauls: 1),
            out var p2);
        var finish = MartialPlanner.Pick(
            MartialStyle.SleepingCarp,
            new MartialContext(false, true, false, false, Hauls: 2),
            out var p3);

        Assert.Equal(MartialPhase.KneeHaul, p1);
        Assert.Equal(MartialPhase.KneeHaul, p2);
        Assert.Equal(MartialPhase.Downed, p3);
        Assert.Equal(ComboPlan.CarpKneeHaul(), first);
        Assert.Equal(ComboPlan.CarpKneeHaul(), second);
        Assert.Equal(ComboPlan.CarpGnashing(), finish);
    }
}
