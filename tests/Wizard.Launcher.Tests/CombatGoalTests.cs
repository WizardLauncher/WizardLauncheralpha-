// layer: test | responsibility: owner-formula combat counter — crit gate, gib leg, cannot-gib
using Wizard.Cheats.Melee.Logic;

namespace Wizard.Launcher.Tests;

public sealed class CombatGoalTests
{
    // 03-6 owner formula (FIXED — do not change):
    // alive → «До крита ≈N» (any damage type, total per-hit predict);
    // crit + blunt → «До гиба ≈N» (blunt pool / blunt per hit);
    // crit + non-blunt → Label null → the HUD renders «Этим оружием нельзя гибнуть».

    [Fact]
    public void Alive_full_hp_15dmg_is_7_to_crit()
    {
        // Acceptance: живая 100% HP, урон 15% → «До крита 7».
        var eval = CombatGoal.Evaluate(targetCrit: false, hpOrPoolRemaining: 100f, perHit: 15f, bluntPerHit: 20f);
        Assert.Equal("До крита", eval.Label);
        Assert.Equal(7, eval.Hits);
        Assert.False(eval.Ready);
    }

    [Fact]
    public void Alive_41hp_64dmg_is_7_to_crit()
    {
        // 24.11 live case kept: 41.1 HP remaining, 6.4 per hit → 7.
        var eval = CombatGoal.Evaluate(targetCrit: false, hpOrPoolRemaining: 41.1f, perHit: 6.4f, bluntPerHit: 0f);
        Assert.Equal("До крита", eval.Label);
        Assert.Equal(7, eval.Hits);
        Assert.False(eval.Ready);
    }

    [Fact]
    public void Alive_without_per_hit_is_dots()
    {
        var eval = CombatGoal.Evaluate(targetCrit: false, hpOrPoolRemaining: 41.1f, perHit: 0f, bluntPerHit: 0f);
        Assert.Equal("До крита", eval.Label);
        Assert.Null(eval.Hits);
        Assert.False(eval.Ready);
    }

    [Fact]
    public void Alive_per_hit_just_above_gate_counts()
    {
        // The gate is perHit > 0.01 — 0.02 is a usable (if terrible) weapon.
        var eval = CombatGoal.Evaluate(targetCrit: false, hpOrPoolRemaining: 41.1f, perHit: 0.02f, bluntPerHit: 0f);
        Assert.NotNull(eval.Hits);
        Assert.Equal(2055, eval.Hits);
    }

    [Fact]
    public void Alive_zero_remaining_still_shows_a_number_and_is_never_ready()
    {
        // A live target always shows a number (never «готов»), even at the threshold.
        var eval = CombatGoal.Evaluate(targetCrit: false, hpOrPoolRemaining: 0f, perHit: 15f, bluntPerHit: 20f);
        Assert.Equal("До крита", eval.Label);
        Assert.NotNull(eval.Hits);
        Assert.Equal(0, eval.Hits);
        Assert.False(eval.Ready);
    }

    [Fact]
    public void Crit_with_blunt_10_is_8_to_gib()
    {
        // Acceptance: крит + blunt 10 → «До гиба 8» (pool 80 / 10 per hit).
        var eval = CombatGoal.Evaluate(targetCrit: true, hpOrPoolRemaining: 80f, perHit: 10f, bluntPerHit: 10f);
        Assert.Equal("До гиба", eval.Label);
        Assert.Equal(8, eval.Hits);
        Assert.False(eval.Ready);
    }

    [Fact]
    public void Crit_full_pool_400_blunt_50_is_8_to_gib()
    {
        var eval = CombatGoal.Evaluate(targetCrit: true, hpOrPoolRemaining: 400f, perHit: 50f, bluntPerHit: 50f);
        Assert.Equal("До гиба", eval.Label);
        Assert.Equal(8, eval.Hits);
        Assert.False(eval.Ready);
    }

    [Fact]
    public void Crit_blunt_rounds_up()
    {
        var eval = CombatGoal.Evaluate(targetCrit: true, hpOrPoolRemaining: 85f, perHit: 10f, bluntPerHit: 10f);
        Assert.Equal(9, eval.Hits);
    }

    [Fact]
    public void Crit_empty_pool_is_ready()
    {
        // Crit + blunt weapon + the gib pool already empty → 0 hits → «готов».
        var eval = CombatGoal.Evaluate(targetCrit: true, hpOrPoolRemaining: 0f, perHit: 10f, bluntPerHit: 10f);
        Assert.Equal("До гиба", eval.Label);
        Assert.Equal(0, eval.Hits);
        Assert.True(eval.Ready);
    }

    [Fact]
    public void Crit_without_blunt_is_cannot_gib()
    {
        // Acceptance: крит + нож → Label null → «Этим оружием нельзя гибнуть», no counter.
        var eval = CombatGoal.Evaluate(targetCrit: true, hpOrPoolRemaining: 80f, perHit: 10f, bluntPerHit: 0f);
        Assert.Null(eval.Label);
        Assert.Null(eval.Hits);
        Assert.False(eval.Ready);
    }

    [Fact]
    public void Crit_tiny_blunt_below_gate_is_cannot_gib()
    {
        // Residual blunt 0.005/hit is a knife, not a club — the blunt gate is > 0.01.
        var eval = CombatGoal.Evaluate(targetCrit: true, hpOrPoolRemaining: 80f, perHit: 10f, bluntPerHit: 0.005f);
        Assert.Null(eval.Label);
        Assert.Null(eval.Hits);
        Assert.False(eval.Ready);
    }

    [Fact]
    public void Crit_empty_pool_without_blunt_is_not_ready()
    {
        // «готов» needs a blunt weapon — an empty pool with a knife stays «нельзя гибнуть».
        var eval = CombatGoal.Evaluate(targetCrit: true, hpOrPoolRemaining: 0f, perHit: 10f, bluntPerHit: 0f);
        Assert.Null(eval.Label);
        Assert.False(eval.Ready);
    }

    [Fact]
    public void KindOf_maps_labels_to_kinds()
    {
        Assert.Equal(CombatGoal.Kind.Crit, CombatGoal.KindOf("До крита"));
        Assert.Equal(CombatGoal.Kind.FullGib, CombatGoal.KindOf("До гиба"));
        Assert.Equal(CombatGoal.Kind.Unknown, CombatGoal.KindOf(null));
    }

    [Fact]
    public void Degraded_value_is_dots()
    {
        Assert.Equal("…", CombatGoal.ValueOrDots(hits: null, approximate: true));
        Assert.Equal("≈4 уд.", CombatGoal.ValueOrDots(hits: 4, approximate: true));
        Assert.Equal("4 уд.", CombatGoal.ValueOrDots(hits: 4, approximate: false));
    }

    [Fact]
    public void Labels_ru()
    {
        Assert.Equal("До крита", CombatGoal.LabelRu(CombatGoal.Kind.Crit));
        Assert.Equal("До гиба", CombatGoal.LabelRu(CombatGoal.Kind.FullGib));
        Assert.Equal("Цель", CombatGoal.LabelRu(CombatGoal.Kind.Unknown));
    }
}
