// layer: game | responsibility: Goob martial combos via LiveSeam — all eight forms, same types on Corvax/Reserve/Mini/GoobLRP
using System.Reflection;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Timing;
using Wizard.Cheats.Melee.Logic;
using Wizard.Cheats.Melee.Seams;

namespace Wizard.Cheats.Melee;

/// <summary>
/// Client combo driver. Real knowledge component is
/// <c>Content.Goobstation.Common.MartialArts.MartialArtsKnowledgeComponent</c>
/// (not the fictional MartialArtsComponent). Present on Corvax, Reserve, Mini, GoobLRP.
/// The full combo table mirrors Goob's
/// <c>Resources/Prototypes/.../MartialArts/*.yml</c>.
/// </summary>
internal static class MeleeMartialArts
{
    private const string Knowledge =
        "Content.Goobstation.Common.MartialArts.MartialArtsKnowledgeComponent";
    private const string Combo =
        "Content.Goobstation.Shared.MartialArts.Components.CanPerformComboComponent";
    private const string GrantKnowledge =
        "Content.Goobstation.Shared.MartialArts.Components.GrantMartialArtKnowledgeComponent";
    private const string GrantMime =
        "Content.Goobstation.Shared._CorvaxGoob.MartialArts.Components.GrantMimejutsuComponent";
    private const string Stamina = "Content.Shared.Damage.Components.StaminaComponent";

    private static readonly ComboPlan Plan = new();
    private static readonly Dictionary<EntityUid, int> HaulCount = new();
    private static EntityUid? _planTarget;
    private static string? _planStyle;
    private static MartialPhase _phase;
    private static MimBodyCycle _mimPart = MimBodyCycle.Hands;
    private static string? _lastIntentLog;
    private static long _nextStandMs;

    public static bool TryTick(EntityUid player, EntityUid target, WeaponSnapshot weapon, out bool succeeded)
    {
        succeeded = false;
        if (!ForkCaps.GoobMartial)
            return false;

        var ent = IoCManager.Resolve<IEntityManager>();
        if (!HasKnowledge(ent, player, out var knowledge))
            return false;

        if (knowledge is not null && LiveSeam.GetProp(knowledge, "Blocked", false))
            return false;

        var style = ResolveStyle(ent, player, knowledge);

        // Prone self: Capoeira gets back up with Kick Up (Disarm×2 on self); every other
        // style sends the vanilla stand-up. Never run a strike combo against ourselves.
        if (IsDown(ent, player))
        {
            if (ToStyle(style) == MartialStyle.Capoeira && StyleRunsOverWeapon(ent, player, weapon))
            {
                _planTarget = target;
                _planStyle = style;
                _phase = MartialPhase.KickUp;
                Plan.Set(ComboPlan.CapoeiraKickUp());
                if (Plan.Current is { } stand && ExecuteIntent(player, player, weapon, stand))
                {
                    Plan.Advance();
                    succeeded = true;
                    return true;
                }
            }

            succeeded = TryForceStand(player);
            return true;
        }

        // A held weapon only yields to a low-tier style (fists / knife): otherwise the
        // weapon's own attacks are better than unarmed combos.
        if (!StyleRunsOverWeapon(ent, player, weapon))
            return false;

        EnsurePlan(ent, player, target, style, weapon);

        if (Plan.Current is not { } intent)
            return false;

        // Kick Up is performed on self; every other combo lands on the captured target.
        var hit = MartialPlanner.PerformsOnSelf(ToStyle(style), _phase) ? player : target;
        if (string.Equals(_planStyle, "Mimejutsu", StringComparison.Ordinal))
            MeleeTargeting.SetPart(player, _mimPart);

        LogIntent(intent);
        succeeded = ExecuteIntent(player, hit, weapon, intent);
        if (succeeded)
        {
            Plan.Advance();
            if (Plan.Complete && _phase == MartialPhase.KneeHaul)
            {
                HaulCount.TryGetValue(target, out var n);
                HaulCount[target] = n + 1;
            }

            // Next Silent Execution targets the next limb: hands → legs → head → arms.
            if (Plan.Complete && _phase == MartialPhase.MimeExecution)
                _mimPart = MimBodyCycleUtil.Next(_mimPart);
        }

        return true;
    }

    public static bool NeedsSelfRecovery(EntityUid player)
    {
        if (!ForkCaps.GoobMartial)
            return false;
        try
        {
            var ent = IoCManager.Resolve<IEntityManager>();
            if (!HasKnowledge(ent, player, out _))
                return false;
            if (ent.HasComponent<KnockedDownComponent>(player))
                return true;
            if (ent.TryGetComponent(player, out StandingStateComponent? stand) && !stand.Standing)
                return true;
            return false;
        }
        catch
        {
            return false;
        }
    }

    public static void Abort()
    {
        Plan.Restart();
        HaulCount.Clear();
        _planTarget = null;
        _planStyle = null;
        _phase = MartialPhase.Default;
        _mimPart = MimBodyCycle.Hands;
        _lastIntentLog = null;
    }

    private static bool HasKnowledge(IEntityManager ent, EntityUid player, out object? knowledge)
    {
        if (TryKnowledgeType(ent, player, out knowledge))
            return true;
        knowledge = null;
        // Grant comps may exist before knowledge replicates — still treat as martial-capable.
        return HasGrant(ent, player, GrantKnowledge) || HasGrant(ent, player, GrantMime);
    }

    private static bool TryKnowledgeType(IEntityManager ent, EntityUid player, out object? knowledge)
    {
        knowledge = null;
        var type = ForkCaps.MartialKnowledgeType;
        if (type is null)
            return false;
        try
        {
            if (ent.TryGetComponent(player, type, out var box) && box is not null)
            {
                knowledge = box;
                return true;
            }

            return false;
        }
        catch
        {
            knowledge = null;
            return false;
        }
    }

    private static bool HasGrant(IEntityManager ent, EntityUid player, string fullName)
    {
        var type = LiveSeam.Type(fullName) ?? LiveSeam.TypeBySimpleName(TypeName(fullName), "Goobstation");
        if (type is null)
            return false;
        try
        {
            return ent.HasComponent(player, type);
        }
        catch
        {
            return false;
        }
    }

    private static string TypeName(string fullName) => fullName[(fullName.LastIndexOf('.') + 1)..];

    private static string ResolveStyle(IEntityManager ent, EntityUid player, object? knowledge)
    {
        var form = knowledge is null ? "" : LiveSeam.GetProp(knowledge, "MartialArtsForm")?.ToString() ?? "";
        if (HasGrant(ent, player, GrantMime) || form.Contains("Mime", StringComparison.OrdinalIgnoreCase))
            return "Mimejutsu";
        if (form.Contains("Carp", StringComparison.OrdinalIgnoreCase))
            return "SleepingCarp";
        if (form.Contains("Capoeira", StringComparison.OrdinalIgnoreCase))
            return "Capoeira";
        if (form.Contains("Dragon", StringComparison.OrdinalIgnoreCase)
            || form.Contains("Kung", StringComparison.OrdinalIgnoreCase))
            return "KungFuDragon";
        if (form.Contains("Ninjutsu", StringComparison.OrdinalIgnoreCase))
            return "Ninjutsu";
        if (form.Contains("HellRip", StringComparison.OrdinalIgnoreCase)
            || form.Contains("Hell", StringComparison.OrdinalIgnoreCase))
            return "HellRip";
        if (form.Contains("Judo", StringComparison.OrdinalIgnoreCase))
            return "Judo";
        if (form.Contains("CQC", StringComparison.OrdinalIgnoreCase)
            || form.Contains("CloseQuarter", StringComparison.OrdinalIgnoreCase))
            return "CQC";
        if (form.Contains("Twilight", StringComparison.OrdinalIgnoreCase))
            return "CQC"; // Mini extra style — reuse CQC pressure/restrain cadence
        if (form.Contains("Boxing", StringComparison.OrdinalIgnoreCase)
            || form.Contains("HosBox", StringComparison.OrdinalIgnoreCase))
            return "CQC";
        return string.IsNullOrWhiteSpace(form) ? "CQC" : form;
    }

    private static MartialStyle ToStyle(string style) => style switch
    {
        "SleepingCarp" => MartialStyle.SleepingCarp,
        "Capoeira" => MartialStyle.Capoeira,
        "Mimejutsu" => MartialStyle.Mimejutsu,
        "KungFuDragon" => MartialStyle.KungFuDragon,
        "Ninjutsu" => MartialStyle.Ninjutsu,
        "HellRip" => MartialStyle.HellRip,
        "Judo" => MartialStyle.CorporateJudo,
        "CQC" => MartialStyle.Cqc,
        _ => MartialStyle.Unknown,
    };

    private static void EnsurePlan(
        IEntityManager ent,
        EntityUid player,
        EntityUid target,
        string style,
        WeaponSnapshot weapon)
    {
        var targetChanged = _planTarget is not { } prev || !prev.Equals(target);
        var styleChanged = !string.Equals(_planStyle, style, StringComparison.Ordinal);
        if (targetChanged || styleChanged || Plan.Complete)
        {
            _planTarget = target;
            _planStyle = style;
            Plan.Set(PickSteps(ent, player, target, style, weapon));
        }

        // Resync from networked LastAttacks when present.
        if (LiveSeam.TryGetComponent(ent, player, Combo, out var combo) && combo is not null)
        {
            var last = ReadLastAttacks(combo);
            if (last.Count > 0)
                Plan.SyncFromLastAttacks(last);
        }
    }

    private static IReadOnlyList<MeleeIntent> PickSteps(
        IEntityManager ent,
        EntityUid player,
        EntityUid target,
        string style,
        WeaponSnapshot weapon)
    {
        var targetDown = IsDown(ent, target);
        var ctx = new MartialContext(
            SelfDown: IsDown(ent, player),
            TargetDown: targetDown,
            TargetArmed: HasWeaponInHands(ent, target),
            StaminaCritical: IsStaminaCritical(ent, target),
            Hauls: HaulCount.GetValueOrDefault(target));

        var steps = MartialPlanner.Pick(ToStyle(style), ctx, out var phase);
        _phase = phase;

        // Knee Haul counts only while the target stays down; standing up resets the streak.
        if (!targetDown)
            HaulCount.Remove(target);

        return steps;
    }

    private static bool StyleRunsOverWeapon(IEntityManager ent, EntityUid player, WeaponSnapshot weapon)
    {
        var bareHanded = weapon.WeaponUid == player || weapon.Proto is "hands" or "";
        if (bareHanded || weapon.IsFirearmHeld)
            return bareHanded;
        var (rank, _) = MeleeWorld.ProbeThreat(player);
        return ComboPlan.StyleOutranksHeldWeapon(rank, styleKnown: true);
    }

    private static bool HasWeaponInHands(IEntityManager ent, EntityUid target)
    {
        try
        {
            var hands = ent.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
            if (!hands.TryGetActiveItem(target, out var held) || held is not { } item)
                return false;
            return ent.HasComponent<Content.Shared.Weapons.Melee.MeleeWeaponComponent>(item)
                   || ent.HasComponent<Content.Shared.Weapons.Ranged.Components.GunComponent>(item);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsDown(IEntityManager ent, EntityUid uid)
    {
        try
        {
            if (ent.HasComponent<KnockedDownComponent>(uid))
                return true;
            if (ent.TryGetComponent(uid, out StandingStateComponent? stand) && !stand.Standing)
                return true;
            return MeleeWorld.ReadMobState(uid) is Content.Shared.Mobs.MobState.Critical
                or Content.Shared.Mobs.MobState.Dead;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsStaminaCritical(IEntityManager ent, EntityUid uid)
    {
        var type = LiveSeam.Type(Stamina) ?? LiveSeam.TypeBySimpleName("StaminaComponent", "Content.Shared");
        if (type is null)
            return false;
        try
        {
            if (!ent.TryGetComponent(uid, type, out var box) || box is null)
                return false;
            var critical = type.GetProperty("Critical", BindingFlags.Instance | BindingFlags.Public);
            return critical?.GetValue(box) is true;
        }
        catch
        {
            return false;
        }
    }

    private static List<MeleeIntent> ReadLastAttacks(object combo)
    {
        var list = new List<MeleeIntent>();
        try
        {
            var raw = LiveSeam.GetProp(combo, "LastAttacks");
            if (raw is not System.Collections.IEnumerable en)
                return list;
            foreach (var item in en)
            {
                var name = item?.ToString() ?? "";
                if (name.Contains("Grab", StringComparison.OrdinalIgnoreCase))
                    list.Add(MeleeIntent.Grab);
                else if (name.Contains("Disarm", StringComparison.OrdinalIgnoreCase))
                    list.Add(MeleeIntent.Disarm);
                else if (name.Contains("Hug", StringComparison.OrdinalIgnoreCase))
                    list.Add(MeleeIntent.Hug);
                else if (name.Contains("HarmLight", StringComparison.OrdinalIgnoreCase))
                    list.Add(MeleeIntent.HarmLight);
                else if (name.Contains("Harm", StringComparison.OrdinalIgnoreCase))
                    list.Add(MeleeIntent.Harm);
            }
        }
        catch
        {
            // ignore
        }

        return list;
    }

    private static bool ExecuteIntent(EntityUid player, EntityUid target, WeaponSnapshot weapon, MeleeIntent intent)
    {
        return intent switch
        {
            MeleeIntent.Disarm => MeleeAttack.TryDisarmAttack(player, weapon, target),
            MeleeIntent.Grab => MeleeAttack.TryGrabAttack(player, target),
            MeleeIntent.Hug => MeleeAttack.TryLightAttack(player, weapon, target),
            MeleeIntent.HarmLight => MeleeAttack.TryLightAttack(player, weapon, target),
            _ => MeleeAttack.TryLightAttack(player, weapon, target),
        };
    }

    private static void LogIntent(MeleeIntent intent)
    {
        var line = _planStyle == "Mimejutsu"
            ? $"melee: intent {intent} ({_phase}/{MimBodyCycleUtil.Label(_mimPart)})"
            : $"melee: intent {intent} ({_phase})";
        if (string.Equals(_lastIntentLog, line, StringComparison.Ordinal))
            return;
        _lastIntentLog = line;
        MeleeHost.Log(line);
    }

    /// <summary>
    /// Kick Up fallback when the style combo cannot fire (e.g. no weapon entity): send the
    /// vanilla ForceStandUpEvent, throttled, so a prone fighter always recovers.
    /// </summary>
    public static bool TryForceStand(EntityUid player)
    {
        var now = Environment.TickCount64;
        if (now < _nextStandMs)
            return false;

        var timing = IoCManager.Resolve<IGameTiming>();
        if (!timing.IsFirstTimePredicted)
            return false;

        _nextStandMs = now + 250;
        try
        {
            var ent = IoCManager.Resolve<IEntityManager>();
            ent.RaisePredictiveEvent(new ForceStandUpEvent());
            return true;
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("martial-stand", ex);
            return false;
        }
    }
}
