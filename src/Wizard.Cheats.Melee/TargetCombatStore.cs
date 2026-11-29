// layer: game | responsibility: per-target combat snapshots for multi-row HUD (keyed by EntityUid)
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Wizard.Cheats.Melee.Logic;

namespace Wizard.Cheats.Melee;

/// <summary>
/// Holds one CombatSnapshot per tracked target. Active target uses TargetHitFeedback
/// (real hit samples); peers use the same owner-formula math, marked Approximate.
/// </summary>
internal static class TargetCombatStore
{
    private static readonly Dictionary<EntityUid, TargetHitFeedback.CombatSnapshot> Snaps = new();

    public static void Clear() => Snaps.Clear();

    public static void TickAll(EntityUid player, IReadOnlyList<EntityUid> selection, EntityUid active)
    {
        // Drop stale.
        List<EntityUid>? dead = null;
        foreach (var uid in Snaps.Keys)
        {
            var keep = false;
            for (var i = 0; i < selection.Count; i++)
            {
                if (selection[i].Equals(uid))
                {
                    keep = true;
                    break;
                }
            }

            if (keep)
                continue;
            dead ??= new List<EntityUid>();
            dead.Add(uid);
        }

        if (dead is not null)
        {
            foreach (var uid in dead)
                Snaps.Remove(uid);
        }

        try
        {
            TargetHitFeedback.Tick(player, active);
        }
        catch (Exception ex)
        {
            // Reason #1 of the empty square (audit §2a): one broken row must not
            // silence the whole panel — degrade this row, keep the others alive.
            Snaps[active] = Degraded(active);
            MeleeHost.ReportOnce("combat-hud", ex);
        }

        for (var i = 0; i < selection.Count; i++)
        {
            var uid = selection[i];
            if (uid.Equals(active))
            {
                try
                {
                    if (TargetHitFeedback.TryGetCombatSnapshot(uid, out var activeSnap))
                    {
                        Snaps[uid] = activeSnap;
                        continue;
                    }
                }
                catch (Exception ex)
                {
                    Snaps[uid] = Degraded(uid);
                    MeleeHost.ReportOnce("combat-hud", ex);
                    continue;
                }
            }

            try
            {
                Snaps[uid] = EstimatePeer(player, uid);
            }
            catch (Exception ex)
            {
                Snaps[uid] = Degraded(uid);
                MeleeHost.ReportOnce("combat-hud", ex);
            }
        }
    }

    /// <summary>
    /// Degraded row for a target whose computation threw: name + HP% stay, counters
    /// render as dots. One broken target must never blank the panel.
    /// </summary>
    private static TargetHitFeedback.CombatSnapshot Degraded(EntityUid uid) => new(
        MeleeWorld.NameOf(uid),
        MeleeWorld.HpLeft(uid),
        GibMode: false,
        DamagePerHitPercent: null,
        HitsRemaining: null,
        CritReady: false,
        Approximate: true,
        Goal: CombatGoal.Kind.Unknown);

    public static bool TryGet(EntityUid uid, out TargetHitFeedback.CombatSnapshot snap) =>
        Snaps.TryGetValue(uid, out snap);

    /// <summary>
    /// 03-6: the replicated <see cref="MobStateComponent.CurrentState"/> — the owner
    /// formula keys off THIS, same gate the active row uses.
    /// </summary>
    private static MobState ReadReplicatedState(EntityUid uid)
    {
        var ent = IoCManager.Resolve<IEntityManager>();
        return ent.TryGetComponent(uid, out MobStateComponent? mob)
            ? mob.CurrentState
            : MeleeWorld.ReadMobState(uid);
    }

    private static TargetHitFeedback.CombatSnapshot EstimatePeer(EntityUid player, EntityUid target)
    {
        var name = MeleeWorld.NameOf(target);
        var state = ReadReplicatedState(target);
        var crit = state is MobState.Critical or MobState.Dead;

        var hasWeapon = MeleeWorld.TryReadWeapon(player, out var weapon);
        var profile = hasWeapon ? TargetSeverEstimate.EstimateProfile(player, target, weapon) : default;
        var bluntPerHit = profile.Blunt;
        var perHit = hasWeapon ? MeleeWorld.EstimateHitDamage(player, target, weapon) : 0f;

        // 03-6 owner formula pools: alive → replicated damage left before the crit
        // threshold; crit → the replicated blunt pool until the full gib. The
        // «X%/уд» pool is the crit threshold (alive) / the gib blunt threshold (crit).
        var threshold = MeleeWorld.CritThreshold(target);
        var poolKnown = crit || (threshold is { } t && t > 0.01f);
        var hpOrPoolRemaining = crit
            ? MeleeWorld.DamageRemainingToGib(target)
            : poolKnown ? HitToCrit.DamageRemaining(MeleeWorld.TotalDamage(target), threshold!.Value) : 0f;
        var displayPool = crit
            ? MeleeWorld.DefaultGibBluntThreshold
            : poolKnown ? threshold!.Value : 0f;

        float hpFrac;
        if (crit)
            hpFrac = Math.Clamp(hpOrPoolRemaining / MeleeWorld.DefaultGibBluntThreshold, 0f, 1f);
        else
            hpFrac = poolKnown
                ? HitToCrit.HpLeft(MeleeWorld.TotalDamage(target), threshold!.Value)
                : MeleeWorld.HpLeft(target);

        // 03-6 owner formula: peers run the same Evaluate as the active row —
        // alive → «До крита» (total per-hit), crit → «До гиба» (blunt) or
        // «Этим оружием нельзя гибнуть» (null label). No replicated threshold → dots.
        var eval = CombatGoal.Evaluate(
            crit,
            hpOrPoolRemaining,
            poolKnown ? (crit ? bluntPerHit : perHit) : 0f,
            bluntPerHit);
        var goal = CombatGoal.KindOf(eval.Label);
        var hits = eval.Hits;
        var ready = eval.Ready;

        float? dmgPct = null;
        var perHitForDisplay = crit ? bluntPerHit : perHit;
        if (poolKnown && displayPool > 0.01f && perHitForDisplay > 0.01f)
            dmgPct = HitToCrit.HitPercent(perHitForDisplay, displayPool);

        // Peers are always estimates — the counter rests on the predicted per-hit.
        return new TargetHitFeedback.CombatSnapshot(
            name,
            hpFrac,
            crit,
            dmgPct is > 0.05f ? dmgPct : null,
            hits,
            ready,
            true,
            goal);
    }
}
