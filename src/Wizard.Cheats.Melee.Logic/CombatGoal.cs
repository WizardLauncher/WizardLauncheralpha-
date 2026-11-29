// layer: game | responsibility: pure owner-formula combat counter — crit gate, gib leg, cannot-gib
namespace Wizard.Cheats.Melee.Logic;

/// <summary>
/// The 03-6 owner-formula counter (FIXED — do not change):
/// alive target → «До крита ≈N» from total per-hit damage of any type;
/// crit target → the blunt leg («До гиба ≈N», body intent) or, for non-blunt
/// weapons, a null label the HUD renders as «Этим оружием нельзя гибнуть».
/// The static methods are pure — the engine-facing caller supplies pools and
/// per-hit damage, nothing here touches components.
/// </summary>
public static class CombatGoal
{
    public enum Kind
    {
        Crit,
        FullGib,
        Unknown,
    }

    /// <summary>
    /// THE counter source (owner formula, fixed):
    /// <paramref name="targetCrit"/> false → Label «До крита», Hits =
    /// ceil(<paramref name="hpOrPoolRemaining"/> / <paramref name="perHit"/>) —
    /// damage of ANY type, dots when perHit ≤ 0.01, Ready always false.
    /// <paramref name="targetCrit"/> true → blunt per hit &gt; 0.01 → Label «До гиба»,
    /// Hits = ceil(pool / <paramref name="bluntPerHit"/>), Ready only when the pool
    /// is already empty (Hits == 0); otherwise a null Label — the HUD renders
    /// «Этим оружием нельзя гибнуть» in small font.
    /// </summary>
    public static (string? Label, int? Hits, bool Ready) Evaluate(
        bool targetCrit,
        float hpOrPoolRemaining,
        float perHit,
        float bluntPerHit)
    {
        var pool = Math.Max(0f, hpOrPoolRemaining);
        if (!targetCrit)
        {
            var critHits = perHit > 0.01f
                ? (int)Math.Ceiling(pool / perHit)
                : (int?)null;
            return ("До крита", critHits, Ready: false);
        }

        if (bluntPerHit > 0.01f)
        {
            var gibHits = (int)Math.Ceiling(pool / bluntPerHit);
            return ("До гиба", gibHits, gibHits == 0);
        }

        // Non-blunt weapon in crit — label null → «Этим оружием нельзя гибнуть».
        return (null, null, Ready: false);
    }

    /// <summary>Kind behind an <see cref="Evaluate"/> label — null (cannot gib) maps to Unknown.</summary>
    public static Kind KindOf(string? label) => label switch
    {
        "До крита" => Kind.Crit,
        "До гиба" => Kind.FullGib,
        _ => Kind.Unknown,
    };

    /// <summary>The single VIS-02 degradation point: an unknown counter renders as «…», never an empty string.</summary>
    public static string ValueOrDots(int? hits, bool approximate) =>
        hits is { } n ? (approximate ? "≈" : "") + n.ToString() + " уд." : "…";

    public static string LabelRu(Kind goal) => goal switch
    {
        Kind.Crit => "До крита",
        Kind.FullGib => "До гиба",
        _ => "Цель",
    };
}
