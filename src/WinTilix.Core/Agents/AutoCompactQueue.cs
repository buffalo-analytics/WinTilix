namespace WinTilix.Agents;

public enum CompactRequestOutcome
{
    Queued,
    AlreadyQueued,
    CoolingDown,
}

public enum CompactDecision
{
    None,
    Send,
    Drop,
}

/// <summary>
/// One pane's pending <c>/compact</c> request. A request waits until the agent has been idle for
/// <see cref="IdleDelay"/>, is dropped when the agent starts asking the user something, and at most
/// one compact is sent per <see cref="Cooldown"/>.
/// </summary>
public sealed class AutoCompactQueue(TimeProvider clock)
{
    public static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(10);

    private DateTimeOffset? _idleSince;

    public bool IsQueued { get; private set; }
    public DateTimeOffset? LastSentAt { get; private set; }

    public CompactRequestOutcome Request()
    {
        if (IsQueued)
        {
            return CompactRequestOutcome.AlreadyQueued;
        }

        if (LastSentAt is { } sent && clock.GetUtcNow() - sent < Cooldown)
        {
            return CompactRequestOutcome.CoolingDown;
        }

        IsQueued = true;
        _idleSince = null;
        return CompactRequestOutcome.Queued;
    }

    /// <summary>Feeds the latest registry status; says whether to send the compact now or drop it.</summary>
    public CompactDecision Observe(string? status)
    {
        if (!IsQueued)
        {
            return CompactDecision.None;
        }

        if (AgentStatus.IsWaiting(status))
        {
            Cancel();
            return CompactDecision.Drop;
        }

        if (!AgentStatus.IsIdle(status))
        {
            _idleSince = null;
            return CompactDecision.None;
        }

        var now = clock.GetUtcNow();
        _idleSince ??= now;
        if (now - _idleSince.Value < IdleDelay)
        {
            return CompactDecision.None;
        }

        RecordSent();
        return CompactDecision.Send;
    }

    /// <summary>Marks a compact as sent (auto or manual) and clears any pending request.</summary>
    public void RecordSent()
    {
        LastSentAt = clock.GetUtcNow();
        Cancel();
    }

    public void Cancel()
    {
        IsQueued = false;
        _idleSince = null;
    }
}
