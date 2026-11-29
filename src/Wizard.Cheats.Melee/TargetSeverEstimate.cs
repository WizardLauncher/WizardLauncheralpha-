// layer: game | responsibility: per-type damage profile and sever/gib pool estimates for HUD counters
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Wizard.Cheats.Melee.Logic;
using MeleeWeaponSystem = Content.Client.Weapons.Melee.MeleeWeaponSystem;

namespace Wizard.Cheats.Melee;

/// <summary>
/// Per-type damage of one hit (blunt/slash/pierce after resists) plus the mirrored
/// sever/head-gib pools behind the VIS-05 counter goals. Every estimate is wrapped:
/// a failure degrades the counter to dots, it must never kill the tick.
/// </summary>
internal static class TargetSeverEstimate
{
    public readonly record struct DamageProfile(float Blunt, float Slash, float Pierce);

    /// <summary>
    /// One hit of <paramref name="weapon"/> against <paramref name="target"/> split into
    /// blunt/slash/pierce after inherent + aimed-part armor. Uses the public
    /// <see cref="MeleeWorld.ApplyTargetResistances"/> — MeleeWorld is not edited here.
    /// </summary>
    public static DamageProfile EstimateProfile(EntityUid player, EntityUid target, WeaponSnapshot weapon)
    {
        try
        {
            var ent = IoCManager.Resolve<IEntityManager>();
            var melee = ent.System<MeleeWeaponSystem>();
            var spec = melee.GetDamage(weapon.WeaponUid, player, weapon.Weapon);
            var after = MeleeWorld.ApplyTargetResistances(player, target, spec);

            float blunt = 0f, slash = 0f, pierce = 0f;
            foreach (var (type, amount) in after.DamageDict)
            {
                switch (type)
                {
                    case "Blunt": blunt = (float)amount; break;
                    case "Slash": slash = (float)amount; break;
                    case "Pierce": pierce = (float)amount; break;
                }
            }

            return new DamageProfile(blunt, slash, pierce);
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("sever-estimate", ex);
            return default;
        }
    }

    /// <summary>Mirror pool for the «До отсечения» counter — part integrity is server-side woundable state.</summary>
    public static float SeverPool() => MeleeTuning.DefaultPartIntegrity;

    /// <summary>Mirror pool for the «До гиба головы» counter.</summary>
    public static float HeadGibPool() => MeleeTuning.DefaultHeadGibBlunt;

    /// <summary>Replicated blunt left until the full gib trigger (MobDamageable) — not an estimate.</summary>
    public static float FullGibPool(EntityUid target) => MeleeWorld.DamageRemainingToGib(target);

    /// <summary>
    /// Whether the player is currently aiming at the head via Shitmed targeting.
    /// Unavailable targeting (fork gate off / component missing) → false, never throws.
    /// </summary>
    public static bool TryGetAimedHead(EntityUid player, out bool aimedHead)
    {
        aimedHead = false;
        if (!MeleeTargeting.TryGetAimedPart(player, out var partName))
            return false;
        aimedHead = string.Equals(partName, "Head", StringComparison.OrdinalIgnoreCase);
        return true;
    }
}
