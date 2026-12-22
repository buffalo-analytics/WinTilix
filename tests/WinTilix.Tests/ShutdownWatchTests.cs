using WinTilix.Agents;
using Xunit;

namespace WinTilix.Tests;

public class ShutdownWatchTests
{
    private readonly ManualClock _clock = new();
    private readonly ShutdownWatch _watch;

    public ShutdownWatchTests() => _watch = new ShutdownWatch(_clock);

    [Fact]
    public void Observe_TypesOnceForAnIdleOrBusyAgent()
    {
        Assert.True(_watch.Observe("idle"));
        Assert.Equal(ShutdownStep.Asked, _watch.Step);
        Assert.False(_watch.Observe("idle"));
    }

    [Fact]
    public void Observe_WaitsWhileTheAgentIsAskingTheUser()
    {
        Assert.False(_watch.Observe("waiting"));
        Assert.True(_watch.NeedsYou);
        Assert.Equal(ShutdownStep.AwaitingTurn, _watch.Step);

        Assert.True(_watch.Observe("busy"));
        Assert.False(_watch.NeedsYou);
    }

    [Fact]
    public void Observe_IsDoneWhenTheAgentWorkedAndWentIdle()
    {
        _watch.Observe("idle");
        _watch.Observe("busy");
        _watch.Observe("idle");

        Assert.Equal(ShutdownStep.Done, _watch.Step);
    }

    [Fact]
    public void Observe_IsDoneAfterTwentyQuietSeconds()
    {
        _watch.Observe("idle");
        _watch.Observe("idle");
        _clock.Advance(TimeSpan.FromSeconds(19));
        _watch.Observe("idle");
        Assert.Equal(ShutdownStep.Asked, _watch.Step);

        _clock.Advance(TimeSpan.FromSeconds(1));
        _watch.Observe("idle");
        Assert.Equal(ShutdownStep.Done, _watch.Step);
    }

    [Fact]
    public void Observe_APermissionQuestionMidSaveIsNotDone()
    {
        _watch.Observe("idle");
        _watch.Observe("busy");
        _watch.Observe("waiting");

        Assert.Equal(ShutdownStep.Asked, _watch.Step);
        Assert.True(_watch.NeedsYou);
    }

    [Fact]
    public void Observe_AnExitedAgentIsDone()
    {
        Assert.False(_watch.Observe(null));
        Assert.Equal(ShutdownStep.Done, _watch.Step);
    }

    [Fact]
    public void EachAgentGetsItsOwnHandoffFile()
    {
        Assert.Contains("HANDOFF-qa.md", GroupShutdown.MessageFor("qa"));
        Assert.Contains("HANDOFF-data-qa-1-.md", GroupShutdown.MessageFor("data/qa 1\n"));
        Assert.DoesNotContain('\n', GroupShutdown.MessageFor("a\nb"));
    }
}
