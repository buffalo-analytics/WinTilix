using WinTilix.Agents;
using Xunit;

namespace WinTilix.Tests;

public class AutoCompactQueueTests
{
    private readonly ManualClock _clock = new();
    private readonly AutoCompactQueue _queue;

    public AutoCompactQueueTests() => _queue = new AutoCompactQueue(_clock);

    [Fact]
    public void Observe_DoesNothingWithoutARequest()
    {
        Assert.Equal(CompactDecision.None, _queue.Observe("idle"));
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(CompactDecision.None, _queue.Observe("idle"));
    }

    [Fact]
    public void Observe_SendsOnlyAfterFiveSecondsOfIdle()
    {
        Assert.Equal(CompactRequestOutcome.Queued, _queue.Request());
        Assert.Equal(CompactDecision.None, _queue.Observe("busy"));
        Assert.Equal(CompactDecision.None, _queue.Observe("idle"));
        _clock.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(CompactDecision.None, _queue.Observe("idle"));
        _clock.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal(CompactDecision.Send, _queue.Observe("idle"));
        Assert.False(_queue.IsQueued);
        Assert.Equal(_clock.GetUtcNow(), _queue.LastSentAt);
    }

    [Fact]
    public void Observe_BusyRestartsTheIdleWait()
    {
        _queue.Request();
        _queue.Observe("idle");
        _clock.Advance(TimeSpan.FromSeconds(4));
        _queue.Observe("busy");
        _clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(CompactDecision.None, _queue.Observe("idle"));
        _clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Equal(CompactDecision.None, _queue.Observe("idle"));
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(CompactDecision.Send, _queue.Observe("idle"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("shell")]
    [InlineData("busy")]
    public void Observe_NeverSendsWhileNotIdle(string? status)
    {
        _queue.Request();
        for (var tick = 0; tick < 10; tick++)
        {
            Assert.Equal(CompactDecision.None, _queue.Observe(status));
            _clock.Advance(TimeSpan.FromSeconds(3));
        }

        Assert.True(_queue.IsQueued);
    }

    [Fact]
    public void Observe_DropsTheRequestWhenTheAgentAsksTheUser()
    {
        _queue.Request();
        _queue.Observe("idle");
        _clock.Advance(TimeSpan.FromSeconds(3));

        Assert.Equal(CompactDecision.Drop, _queue.Observe("waiting"));
        Assert.False(_queue.IsQueued);
        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(CompactDecision.None, _queue.Observe("idle"));
        Assert.Null(_queue.LastSentAt);
    }

    [Fact]
    public void Request_IsDebouncedForTenMinutesAfterASend()
    {
        _queue.Request();
        _queue.Observe("idle");
        _clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(CompactDecision.Send, _queue.Observe("idle"));

        _clock.Advance(TimeSpan.FromMinutes(9));
        Assert.Equal(CompactRequestOutcome.CoolingDown, _queue.Request());
        Assert.False(_queue.IsQueued);

        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(CompactRequestOutcome.Queued, _queue.Request());
    }

    [Fact]
    public void Request_TwiceKeepsOneRequest()
    {
        Assert.Equal(CompactRequestOutcome.Queued, _queue.Request());
        Assert.Equal(CompactRequestOutcome.AlreadyQueued, _queue.Request());
    }

    [Fact]
    public void Cancel_DropsAPendingRequest()
    {
        _queue.Request();
        _queue.Cancel();
        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(CompactDecision.None, _queue.Observe("idle"));
    }

    [Fact]
    public void RecordSent_ClearsTheQueueAndStartsTheCooldown()
    {
        _queue.Request();
        _queue.RecordSent();

        Assert.False(_queue.IsQueued);
        Assert.Equal(CompactRequestOutcome.CoolingDown, _queue.Request());
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
