// layer: test | responsibility: lead-point math for silent aim
using System.Numerics;
using Wizard.Cheats.Melee.Logic;

namespace Wizard.Launcher.Tests;

public class AimLeadTests
{
    private static readonly Vector2 From = new(0f, 0f);

    [Fact]
    public void Still_target_is_aimed_at_directly()
    {
        var to = new Vector2(8f, 0f);
        Assert.Equal(to, AimLead.Compute(From, to, Vector2.Zero, 20f, nearInstant: false));
    }

    [Fact]
    public void Cross_moving_target_gets_leaded_along_travel()
    {
        var to = new Vector2(0f, 10f);
        var vel = new Vector2(5f, 0f);
        var aim = AimLead.Compute(From, to, vel, 10f, nearInstant: false);

        // Real travel time is 1 s -> 5 m of lead along +X.
        Assert.True(aim.X > 3f, $"expected a real lead, got {aim}");
        Assert.Equal(10f, aim.Y, 3);
    }

    [Fact]
    public void Faster_projectile_leads_less_than_a_slow_one()
    {
        var to = new Vector2(0f, 12f);
        var vel = new Vector2(6f, 0f);
        var slow = AimLead.Compute(From, to, vel, 8f, nearInstant: false);
        var fast = AimLead.Compute(From, to, vel, 24f, nearInstant: false);

        Assert.True(slow.X > fast.X, $"slow {slow.X} should lead more than fast {fast.X}");
    }

    [Fact]
    public void Hitscan_offset_is_capped_to_one_tile()
    {
        var to = new Vector2(0f, 20f);
        var vel = new Vector2(12f, 0f);
        var aim = AimLead.Compute(From, to, vel, 40f, nearInstant: true);

        Assert.True(aim.X <= AimLead.HitScanMaxOffset + 0.001f, $"lead {aim.X} must stay on the body");
    }

    [Fact]
    public void Near_instant_is_speed_threshold()
    {
        Assert.True(AimLead.IsNearInstant(40f));
        Assert.False(AimLead.IsNearInstant(12f));
    }
}
