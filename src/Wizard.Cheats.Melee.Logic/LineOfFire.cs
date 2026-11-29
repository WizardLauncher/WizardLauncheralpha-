// layer: game | responsibility: pure segment-vs-point blockage math for no-collateral fire
using System.Numerics;

namespace Wizard.Cheats.Melee.Logic;

/// <summary>
/// Segment-vs-point blockage math for the no-collateral firearm gate.
/// Extracted 1:1 from the inline t-projection in
/// <c>MeleeWorld.IsHumanoidPathClear</c> so the "do not shoot through living
/// mobs" rule has one tested source of truth. Pure BCL math — no engine types.
/// </summary>
public static class LineOfFire
{
    /// <summary>
    /// True when <paramref name="point"/> (a body centre) sits within
    /// <paramref name="radius"/> of the from→to segment. Both ends are trimmed
    /// by <paramref name="eps"/> so the shooter and the target themselves never
    /// count as blockers; a degenerate (zero-length) segment is always clear.
    /// </summary>
    public static bool IsBlocked(Vector2 from, Vector2 to, Vector2 point, float radius = 0.4f, float eps = 0.05f)
    {
        var delta = to - from;
        var lenSq = delta.LengthSquared();
        if (lenSq < 0.0001f)
            return false; // degenerate segment — nothing between shooter and target.

        radius = MathF.Max(0.15f, radius); // body radius floor, as in MeleeWorld.

        var t = Vector2.Dot(point - from, delta) / lenSq;
        if (t <= eps || t >= 1f - eps)
            return false; // behind the shooter or onto/past the target — not a blocker.

        var closest = from + delta * t;
        return (point - closest).Length() < radius;
    }
}
