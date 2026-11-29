// layer: test | responsibility: combat toggle retry/fallback decision table
using Wizard.Cheats.Melee.Logic;

namespace Wizard.Launcher.Tests;

public sealed class CombatToggleTests
{
    [Fact]
    public void First_want_on_sends_toggle()
    {
        var state = new CombatToggleState();
        Assert.Equal(CombatToggleStep.SendToggle,
            state.Want(on: true, replicatedOn: false, actionAvailable: true, nowMs: 0));
        Assert.Equal(1, state.Attempts);
    }

    [Fact]
    public void Retry_interval_blocks_resend()
    {
        var state = new CombatToggleState();
        state.Want(on: true, replicatedOn: false, actionAvailable: true, nowMs: 0);
        Assert.Equal(CombatToggleStep.WaitRetry,
            state.Want(on: true, replicatedOn: false, actionAvailable: true,
                nowMs: MeleeTuning.CombatToggleRetryMs - 1));
        Assert.Equal(1, state.Attempts);
    }

    [Fact]
    public void Retry_after_interval_sends_again()
    {
        var state = new CombatToggleState();
        state.Want(on: true, replicatedOn: false, actionAvailable: true, nowMs: 0);
        Assert.Equal(CombatToggleStep.SendToggle,
            state.Want(on: true, replicatedOn: false, actionAvailable: true,
                nowMs: MeleeTuning.CombatToggleRetryMs));
        Assert.Equal(2, state.Attempts);
    }

    [Fact]
    public void Missing_action_falls_back_immediately()
    {
        var state = new CombatToggleState();
        Assert.Equal(CombatToggleStep.SendFallback,
            state.Want(on: true, replicatedOn: false, actionAvailable: false, nowMs: 0));
        Assert.Equal(1, state.Attempts);
    }

    [Fact]
    public void Replicated_on_stops_sending()
    {
        var state = new CombatToggleState();
        state.Want(on: true, replicatedOn: false, actionAvailable: true, nowMs: 0);
        Assert.Equal(CombatToggleStep.None,
            state.Want(on: true, replicatedOn: true, actionAvailable: true, nowMs: 100));
        // want stays armed and the pre-cheat value is kept for the later restore
        Assert.True(state.WantOn);
        Assert.False(state.RestoreOn);
    }

    [Fact]
    public void Want_off_restores_precheat_state()
    {
        var state = new CombatToggleState();
        state.Want(on: true, replicatedOn: false, actionAvailable: true, nowMs: 0);
        // armed while the player was out of combat; the server now confirms combat on — turn it back off
        Assert.Equal(CombatToggleStep.SendToggle,
            state.Want(on: false, replicatedOn: true, actionAvailable: true,
                nowMs: MeleeTuning.CombatToggleRetryMs));
        // server confirmed the pre-cheat value again — done, state reset
        Assert.Equal(CombatToggleStep.None,
            state.Want(on: false, replicatedOn: false, actionAvailable: true,
                nowMs: MeleeTuning.CombatToggleRetryMs + 100));
        Assert.False(state.WantOn);
    }

    [Fact]
    public void Want_off_when_never_armed_is_none()
    {
        var state = new CombatToggleState();
        Assert.Equal(CombatToggleStep.None,
            state.Want(on: false, replicatedOn: true, actionAvailable: true, nowMs: 0));
    }
}
