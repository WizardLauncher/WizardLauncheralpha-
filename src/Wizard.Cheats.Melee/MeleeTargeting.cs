// layer: game | responsibility: Shitmed targeting via reflection (no hard _Shitmed compile dep on Vanilla)
using System.Collections;
using System.Reflection;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Wizard.Cheats.Melee.Logic;
using Wizard.Cheats.Melee.Seams;

namespace Wizard.Cheats.Melee;

internal static class MeleeTargeting
{
    private static Type? _targetingComp;
    private static Type? _changeEvent;
    private static PropertyInfo? _targetProp;
    private static PropertyInfo? _bodyStatusProp;
    private static bool _resolved;

    /// <summary>
    /// Currently aimed Shitmed body part (replicated TargetingComponent.Target).
    /// False when the fork gate is off, the component type is missing, or the player
    /// has no component — never throws, never resolves new engine types.
    /// </summary>
    public static bool TryGetAimedPart(EntityUid player, out string partName)
    {
        partName = "";
        if (!ForkCaps.ShitmedTarget)
            return false;
        try
        {
            EnsureTypes();
            if (_targetingComp is null || _targetProp is null)
                return false;

            var ent = IoCManager.Resolve<IEntityManager>();
            if (!ent.TryGetComponent(player, _targetingComp, out var box) || box is null)
                return false;

            partName = _targetProp.GetValue(box)?.ToString() ?? "";
            return partName.Length > 0;
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("targeting-aim", ex);
            return false;
        }
    }

    /// <summary>
    /// Head already severed/destroyed (replicated TargetingComponent.BodyStatus[Head] is
    /// Severed) — the head-gib counter must not show, full gib is the only remaining goal.
    /// Reference severity for a gone part is WoundableSeverity.Severed; «Missing» is kept
    /// for other forks that name it differently.
    /// </summary>
    public static bool IsHeadMissing(EntityUid player)
    {
        if (!ForkCaps.ShitmedTarget)
            return false;
        try
        {
            EnsureTypes();
            if (_targetingComp is null || _bodyStatusProp is null)
                return false;

            var ent = IoCManager.Resolve<IEntityManager>();
            if (!ent.TryGetComponent(player, _targetingComp, out var box) || box is null)
                return false;

            if (_bodyStatusProp.GetValue(box) is not IDictionary status)
                return false;

            foreach (DictionaryEntry entry in status)
            {
                if (!string.Equals(entry.Key?.ToString(), "Head", StringComparison.OrdinalIgnoreCase))
                    continue;
                var severity = entry.Value?.ToString() ?? "";
                return severity.Contains("Severed", StringComparison.OrdinalIgnoreCase)
                    || severity.Contains("Missing", StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("targeting-status", ex);
            return false;
        }
    }

    public static void SetPart(EntityUid player, MimBodyCycle cycle) =>
        SetBodyPart(player, CycleToPartName(cycle), MimBodyCycleUtil.Label(cycle));

    /// <summary>
    /// Silent Aim head mode (separate path, called from RangedAim with a gun out).
    /// Melee never calls this — melee swings carry the player's own selected intent
    /// via <see cref="SyncPlayerIntent"/> instead.
    /// </summary>
    public static void EnsureHead(EntityUid player)
    {
        if (!ForkCaps.ShitmedTarget)
            return;
        try
        {
            SetBodyPart(player, "Head", "Head");
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("targeting-head", ex);
        }
    }

    private static bool _intentDefaultLogged;

    /// <summary>
    /// 03-4: melee hits land on the body part the PLAYER selected, never a hardcoded
    /// one. The local <c>TargetingComponent.Target</c> is the replicated value of the
    /// player's own intent — re-send it with a TargetChangeEvent before every swing so
    /// the server-side intent always matches the selection (stale state left by any
    /// other path is re-asserted). Non-Shitmed forks skip silently; a missing component
    /// keeps the default (Chest) and logs once.
    /// </summary>
    public static void SyncPlayerIntent(EntityUid player)
    {
        if (!ForkCaps.ShitmedTarget)
            return;
        try
        {
            EnsureTypes();
            if (_targetingComp is null || _targetProp is null)
                return;

            var ent = IoCManager.Resolve<IEntityManager>();
            if (!ent.TryGetComponent(player, _targetingComp, out var box) || box is null)
            {
                LogIntentDefaultOnce();
                return;
            }

            // The player's actual selection, already the enum the event expects.
            var part = _targetProp.GetValue(box);
            if (part is null)
            {
                LogIntentDefaultOnce();
                return;
            }

            SendTargetChange(ent, player, part);
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("targeting-sync", ex);
        }
    }

    private static void LogIntentDefaultOnce()
    {
        if (_intentDefaultLogged)
            return;
        _intentDefaultLogged = true;
        MeleeHost.Log("targeting: intent not replicated, default chest");
    }

    private static string CycleToPartName(MimBodyCycle cycle) => cycle switch
    {
        MimBodyCycle.Hands => "LeftHand",
        MimBodyCycle.Legs => "LeftLeg",
        MimBodyCycle.Head => "Head",
        MimBodyCycle.Arms => "LeftArm",
        _ => "LeftHand",
    };

    private static void SetBodyPart(EntityUid player, string partName, string logLabel)
    {
        if (!ForkCaps.ShitmedTarget)
            return;
        EnsureTypes();
        if (_targetingComp is null || _targetProp is null)
            return;

        var ent = IoCManager.Resolve<IEntityManager>();
        if (!ent.TryGetComponent(player, _targetingComp, out var box) || box is null)
            return;

        // The guard reads the REPLICATED value: after SendTargetChange the server
        // applies the part (OnTargetChange) and replicates it back within ~1 RTT,
        // so repeats stop on their own once the server confirms.
        var current = _targetProp.GetValue(box)?.ToString();
        if (string.Equals(current, partName, StringComparison.OrdinalIgnoreCase))
            return;

        // Enum field on TargetingComponent.Target
        var enumType = _targetProp.PropertyType;
        if (!enumType.IsEnum)
            return;
        object? partVal = null;
        foreach (var name in Enum.GetNames(enumType))
        {
            if (string.Equals(name, partName, StringComparison.OrdinalIgnoreCase))
            {
                partVal = Enum.Parse(enumType, name);
                break;
            }
        }

        if (partVal is null)
            return;

        // 03-4: no local write of the replicated Target. A local write desynced the
        // vanilla TargetingUIController change-guard (bodyPart != targetingComponent.Target)
        // — the player's next intent selection was silently swallowed and melee kept
        // hitting the stale part. The server is the single writer now.
        SendTargetChange(ent, player, partVal);

        MeleeHost.Log($"melee: target {logLabel}");
    }

    /// <summary>
    /// Raw TargetChangeEvent send — the exact vanilla path (TargetingUIController does
    /// SendSystemNetworkMessage; the server's OnTargetChange applies the part with no
    /// validation and replicates it back). Never writes the component locally.
    /// </summary>
    private static void SendTargetChange(IEntityManager ent, EntityUid player, object partVal)
    {
        if (_changeEvent is null)
            return;
        try
        {
            var net = IoCManager.Resolve<IEntityNetworkManager>();
            var netEntity = ent.GetNetEntity(player);
            var ctor = _changeEvent.GetConstructors().FirstOrDefault(c => c.GetParameters().Length >= 2);
            if (ctor is null)
                return;

            var args = ctor.GetParameters();
            var a0 = args[0].ParameterType.IsInstanceOfType(netEntity)
                ? (object)netEntity
                : Convert.ChangeType(netEntity, args[0].ParameterType);
            var ev = ctor.Invoke([a0, partVal]);
            var send = net.GetType().GetMethod("SendSystemNetworkMessage", [ev.GetType()])
                       ?? net.GetType().GetMethods().FirstOrDefault(m =>
                           m.Name == "SendSystemNetworkMessage" && m.GetParameters().Length == 1);
            send?.Invoke(net, [ev]);
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("targeting-net", ex);
        }
    }

    private static void EnsureTypes()
    {
        if (_resolved)
            return;
        _resolved = true;
        _targetingComp = LiveSeam.Type("Content.Shared._Shitmed.Targeting.TargetingComponent");
        _changeEvent = LiveSeam.Type("Content.Shared._Shitmed.Targeting.Events.TargetChangeEvent");
        _targetProp = _targetingComp?.GetProperty("Target", BindingFlags.Instance | BindingFlags.Public);
        _bodyStatusProp = _targetingComp?.GetProperty("BodyStatus", BindingFlags.Instance | BindingFlags.Public);
    }

    // ---- friends: strip them from the vanilla melee arc so a stray swing never hits a friend.

    private static MonoMod.RuntimeDetour.Hook? _arcHook;

    private delegate HashSet<EntityUid> ArcOrig(
        object self, System.Numerics.Vector2 position, Robust.Shared.Maths.Angle angle,
        Robust.Shared.Maths.Angle arcWidth, float range, Robust.Shared.Map.MapId mapId, EntityUid ignore);

    private delegate HashSet<EntityUid> ArcDetour(
        ArcOrig orig, object self, System.Numerics.Vector2 position, Robust.Shared.Maths.Angle angle,
        Robust.Shared.Maths.Angle arcWidth, float range, Robust.Shared.Map.MapId mapId, EntityUid ignore);

    public static void EnsureFriendsHook()
    {
        if (_arcHook is not null || PlayerListStore.Friends.Count == 0)
            return;
        try
        {
            var method = typeof(Content.Shared.Weapons.Melee.SharedMeleeWeaponSystem).GetMethod(
                "ArcRayCast", BindingFlags.Instance | BindingFlags.Public);
            if (method is null)
                return;

            _arcHook = new MonoMod.RuntimeDetour.Hook(method, new ArcDetour(OnArcRayCast));
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("arc-friends-hook", ex);
        }
    }

    public static void DisposeFriendsHook()
    {
        _arcHook?.Dispose();
        _arcHook = null;
    }

    private static HashSet<EntityUid> OnArcRayCast(
        ArcOrig orig, object self, System.Numerics.Vector2 position,
        Robust.Shared.Maths.Angle angle, Robust.Shared.Maths.Angle arcWidth, float range,
        Robust.Shared.Map.MapId mapId, EntityUid ignore)
    {
        var result = orig(self, position, angle, arcWidth, range, mapId, ignore);
        try
        {
            if (result.Count > 1 && PlayerListStore.Friends.Count > 0)
                result.RemoveWhere(PlayerListStore.IsFriendByUid);
        }
        catch
        {
            // keep the original set on any reflection hiccup
        }

        return result;
    }
}

