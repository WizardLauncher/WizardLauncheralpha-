// layer: game | responsibility: eye zoom slider up to 100 tiles via ContentEyeComponent (Cerberus Eye.Zoom)
using System.Numerics;
using Content.Shared.Examine;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Wizard.Cheats.Melee.Seams;

namespace Wizard.Cheats.Melee;

internal static class EyeZoom
{
    public const float MinZoom = 0.5f;
    public const float MaxZoom = 100f;
    private const float Step = 0.5f;

    private static float _applied = 1f;
    private static bool _wasActive;
    private static Vector2 _savedZoom = Vector2.One;
    private static bool _savedNetSync = true;
    private static bool _savedSkipChecks;
    private static bool _savedCheckInRange = true;

    public static void Tick()
    {
        if (!ForkCaps.EyeZoom || IoCManager.Instance is null)
            return;

        var want = CheatFlags.ZoomEnabled ? Math.Clamp(CheatFlags.Zoom, MinZoom, MaxZoom) : 1f;
        if (MathF.Abs(want - _applied) < 0.001f && CheatFlags.ZoomEnabled == _wasActive)
            return;

        try
        {
            var ent = IoCManager.Resolve<IEntityManager>();
            var player = MeleeWorld.LocalPlayerOrNull();
            if (player is not { } uid)
                return;

            // Take the eye off the server's network sync so our zoom is not overwritten each tick,
            // and widen the examiner so examine still works at long range (Cypher mechanism).
            if (ent.TryGetComponent(uid, out ContentEyeComponent? eye) && CheatFlags.ZoomEnabled)
            {
                if (!_wasActive)
                {
                    _savedZoom = eye.TargetZoom;
                    _savedNetSync = eye.NetSyncEnabled;
                }

                eye.NetSyncEnabled = false;
                eye.TargetZoom = new Vector2(want, want);
            }

            if (ent.TryGetComponent(uid, out ExaminerComponent? examiner) && CheatFlags.ZoomEnabled)
            {
                if (!_wasActive)
                {
                    _savedSkipChecks = examiner.SkipChecks;
                    _savedCheckInRange = examiner.CheckInRangeUnOccluded;
                }

                examiner.SkipChecks = true;
                examiner.CheckInRangeUnOccluded = false;
            }

            if (!CheatFlags.ZoomEnabled && _wasActive)
                Restore(ent, uid);

            _applied = want;
            _wasActive = CheatFlags.ZoomEnabled;
        }
        catch (Exception ex)
        {
            MeleeHost.ReportOnce("eye-zoom", ex);
        }
    }

    private static void Restore(IEntityManager ent, EntityUid uid)
    {
        if (ent.TryGetComponent(uid, out ContentEyeComponent? eye))
        {
            eye.NetSyncEnabled = _savedNetSync;
            eye.TargetZoom = _savedZoom;
        }

        if (ent.TryGetComponent(uid, out ExaminerComponent? examiner))
        {
            examiner.SkipChecks = _savedSkipChecks;
            examiner.CheckInRangeUnOccluded = _savedCheckInRange;
        }
    }

    public static void ZoomIn() => CheatFlags.Zoom = Math.Clamp(CheatFlags.Zoom + Step, MinZoom, MaxZoom);
    public static void ZoomOut() => CheatFlags.Zoom = Math.Clamp(CheatFlags.Zoom - Step, MinZoom, MaxZoom);

    public static void Reset()
    {
        CheatFlags.Zoom = 1f;
        CheatFlags.ZoomEnabled = false;
        _applied = 1f;
        try
        {
            if (IoCManager.Instance is null)
                return;
            var ent = IoCManager.Resolve<IEntityManager>();
            if (MeleeWorld.LocalPlayerOrNull() is { } uid && _wasActive)
                Restore(ent, uid);
        }
        catch
        {
            // ignore teardown races
        }

        _wasActive = false;
    }
}
