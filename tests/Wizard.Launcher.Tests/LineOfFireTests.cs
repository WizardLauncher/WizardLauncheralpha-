// layer: test | responsibility: segment blockage geometry for no-collateral fire
using System.Numerics;
using Wizard.Cheats.Melee.Logic;

namespace Wizard.Launcher.Tests;

public class LineOfFireTests
{
    private static readonly Vector2 From = new(0f, 0f);
    private static readonly Vector2 To = new(10f, 0f);

    [Fact]
    public void Point_on_segment_blocks()
    {
        // Living body 0.3 off the player→target line, body radius 0.4 → blocked.
        Assert.True(LineOfFire.IsBlocked(From, To, new Vector2(5f, 0.3f)));
    }

    [Fact]
    public void Point_off_axis_two_tiles_is_clear()
    {
        // Criterion 4: shift two tiles diagonally so the mob leaves the line → fire resumes.
        Assert.False(LineOfFire.IsBlocked(From, To, new Vector2(5f, 2f)));
    }

    [Fact]
    public void Point_behind_or_beyond_segment_is_clear()
    {
        Assert.False(LineOfFire.IsBlocked(From, To, new Vector2(-3f, 0f)));
        Assert.False(LineOfFire.IsBlocked(From, To, new Vector2(13f, 0f)));
    }

    [Fact]
    public void Endpoint_eps_trim()
    {
        // t = 0.98 ≥ 1-eps and t = 0.03 ≤ eps: segment ends are not blockers.
        Assert.False(LineOfFire.IsBlocked(From, To, new Vector2(9.8f, 0f)));
        Assert.False(LineOfFire.IsBlocked(From, To, new Vector2(0.3f, 0f)));
    }

    [Fact]
    public void Zero_length_segment_is_clear()
    {
        Assert.False(LineOfFire.IsBlocked(From, From, new Vector2(0f, 0f)));
    }

    [Fact]
    public void Radius_floor()
    {
        // radius 0.0 clamps to 0.15 like MeleeWorld: 0.1 off-axis still blocks, 0.2 does not.
        Assert.True(LineOfFire.IsBlocked(From, To, new Vector2(5f, 0.1f), radius: 0f));
        Assert.False(LineOfFire.IsBlocked(From, To, new Vector2(5f, 0.2f), radius: 0f));
    }
}
