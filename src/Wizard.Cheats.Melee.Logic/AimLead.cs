// layer: game | responsibility: pure lead-point math for silent aim (travel time vs hitscan)
using System.Numerics;

namespace Wizard.Cheats.Melee.Logic;

/// <summary>
/// Aim point for a moving target: solves the projectile travel-time quadratic and returns the
/// intercept. Near-instant weapons (hitscan traces a direction, not a travel time) cap the
/// offset so the ray cannot walk off the body.
/// </summary>
public static class AimLead
{
    public const float MaxLeadTime = 1.25f;
    public const float HitScanLeadTime = 0.15f;
    public const float HitScanMaxOffset = 1f;
    public const float NearInstantSpeed = 30f;

    public static bool IsNearInstant(float projectileSpeed) => projectileSpeed >= NearInstantSpeed;

    public static Vector2 Compute(
        Vector2 from, Vector2 to, Vector2 targetVel, float projectileSpeed, bool nearInstant)
    {
        var toTarget = to - from;
        var distSq = toTarget.LengthSquared();
        if (distSq < 0.0001f || targetVel.LengthSquared() < 0.0001f)
            return to;

        var speed = MathF.Max(1f, projectileSpeed);
        var a = Vector2.Dot(targetVel, targetVel) - speed * speed;
        var b = 2f * Vector2.Dot(toTarget, targetVel);
        var c = distSq;

        var fallback = MathF.Sqrt(distSq) / speed;
        float t = fallback;
        if (MathF.Abs(a) >= 0.0001f)
        {
            var disc = b * b - 4f * a * c;
            if (disc >= 0f)
            {
                var sqrt = MathF.Sqrt(disc);
                var t1 = (-b - sqrt) / (2f * a);
                var t2 = (-b + sqrt) / (2f * a);
                t = t1 > 0.02f ? t1 : t2;
                if (t < 0.02f)
                    t = fallback;
            }
        }

        t = Math.Clamp(t, 0f, MaxLeadTime);
        if (nearInstant)
            t = MathF.Min(t, HitScanLeadTime);

        var lead = targetVel * t;
        if (nearInstant && lead.LengthSquared() > HitScanMaxOffset * HitScanMaxOffset)
            lead = Vector2.Normalize(lead) * HitScanMaxOffset;

        return to + lead;
    }
}
