namespace WinTilix.Agents;

public enum ShutdownStep
{
    /// <summary>Not typed yet: the agent was asking the user something, so typing would answer it.</summary>
    AwaitingTurn,
    Asked,
    Done,
}

/// <summary>
/// One agent's part in closing a group gracefully: the stop-and-save message is typed once the agent
/// is not asking the user anything, and the agent counts as done when it has worked and gone idle,
/// stayed idle for <see cref="QuietDone"/>, or exited.
/// </summary>
public sealed class ShutdownWatch(TimeProvider clock)
{
    public static readonly TimeSpan QuietDone = TimeSpan.FromSeconds(20);

    private bool _sawBusy;
    private DateTimeOffset? _idleSince;

    public ShutdownStep Step { get; private set; } = ShutdownStep.AwaitingTurn;

    /// <summary>The agent's status is waiting on the user right now (shown as "needs you").</summary>
    public bool NeedsYou { get; private set; }

    /// <summary>Feeds the latest registry status (null: no agent in the pane); true means type the message now.</summary>
    public bool Observe(string? status)
    {
        if (Step == ShutdownStep.Done)
        {
            return false;
        }

        if (status is null)
        {
            Step = ShutdownStep.Done;
            NeedsYou = false;
            return false;
        }

        NeedsYou = AgentStatus.IsWaiting(status);
        if (NeedsYou)
        {
            _idleSince = null;
            return false;
        }

        if (Step == ShutdownStep.AwaitingTurn)
        {
            Step = ShutdownStep.Asked;
            _sawBusy = false;
            _idleSince = null;
            return true;
        }

        if (!AgentStatus.IsIdle(status))
        {
            _sawBusy = true;
            _idleSince = null;
            return false;
        }

        var now = clock.GetUtcNow();
        _idleSince ??= now;
        if (_sawBusy || now - _idleSince.Value >= QuietDone)
        {
            Step = ShutdownStep.Done;
        }

        return false;
    }
}

public static class GroupShutdown
{
    /// <summary>
    /// Typed into each agent when its group tab is closed gracefully. One line: a newline would submit early.
    /// Agents often share a folder, so each gets its own file name or the last one replaces the other notes.
    /// </summary>
    public static string MessageFor(string? agentName) =>
        "WinTilix is closing this group. Stop at a safe point: start nothing new, finish or cleanly abort " +
        "any git, push, deploy or database step in flight, then save your state (handoff note or memory: " +
        "branch, sha, worktree, test pair, next step, traps) so a fresh session can continue. " +
        $"Other agents may share this folder: name a handoff file {HandoffFile(agentName)} and do not overwrite theirs. " +
        "Reply \"ready\" in one line and stop.";

    private static string HandoffFile(string? agentName) =>
        "HANDOFF-" + string.Concat((agentName ?? "agent").Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')) + ".md";
}
