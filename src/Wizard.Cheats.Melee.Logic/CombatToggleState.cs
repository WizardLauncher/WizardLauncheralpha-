// layer: game | responsibility: pure combat-toggle retry/fallback decision state
namespace Wizard.Cheats.Melee.Logic;

public enum CombatToggleStep
{
    None,
    SendToggle,
    SendFallback,
    WaitRetry,
}

/// <summary>
/// Pure decision table for the combat-mode toggle: send via the engine action, fall back
/// to a local write when the action is unavailable, and retry on an interval until the
/// server confirms. The engine-facing caller owns entities, components, and sends.
/// </summary>
public sealed class CombatToggleState
{
    /// <summary>Sentinel for "no attempt yet": the first Want is never throttled.</summary>
    private const long NoAttemptMs = -MeleeTuning.CombatToggleRetryMs;

    private bool _wantOn;
    private bool _restoreOn;
    private long _lastAttemptMs = NoAttemptMs;
    private int _attempts;

    public int Attempts => _attempts;
    public bool WantOn => _wantOn;

    /// <summary>Combat-mode value the player had before the cheat asked for combat.</summary>
    public bool RestoreOn => _restoreOn;

    /// <summary>The single decision point: what to do about combat mode this frame.</summary>
    public CombatToggleStep Want(bool on, bool replicatedOn, bool actionAvailable, long nowMs)
    {
        if (!on)
        {
            if (!_wantOn)
                return CombatToggleStep.None;
            if (replicatedOn == _restoreOn)
            {
                Reset();
                return CombatToggleStep.None;
            }

            if (nowMs - _lastAttemptMs < MeleeTuning.CombatToggleRetryMs)
                return CombatToggleStep.WaitRetry;

            _lastAttemptMs = nowMs;
            _attempts++;
            return CombatToggleStep.SendToggle;
        }

        // Already in combat (server confirmed or a local write) — stay quiet, keep the
        // want armed and the restore context for when the caller disarms.
        if (replicatedOn)
            return CombatToggleStep.None;

        if (!_wantOn)
        {
            _wantOn = true;
            _restoreOn = replicatedOn;
        }

        if (nowMs - _lastAttemptMs < MeleeTuning.CombatToggleRetryMs)
            return CombatToggleStep.WaitRetry;

        _lastAttemptMs = nowMs;
        _attempts++;
        return actionAvailable ? CombatToggleStep.SendToggle : CombatToggleStep.SendFallback;
    }

    public void Reset()
    {
        _wantOn = false;
        _restoreOn = false;
        _lastAttemptMs = NoAttemptMs;
        _attempts = 0;
    }
}
