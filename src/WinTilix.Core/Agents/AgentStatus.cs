namespace WinTilix.Agents;

/// <summary>Status values Claude Code writes to its session registry, and the "needs you" rules built on them.</summary>
public static class AgentStatus
{
    public const string Waiting = "waiting";
    public const string Idle = "idle";
    public const string Busy = "busy";

    /// <summary>True when the session has finished its turn and is not asking the user anything.</summary>
    public static bool IsIdle(string? status) =>
        string.Equals(status, Idle, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the session is blocked on the user (input or a permission question).</summary>
    public static bool IsWaiting(string? status) =>
        string.Equals(status, Waiting, StringComparison.OrdinalIgnoreCase);

    public static int CountWaiting(IEnumerable<string?> statuses) => statuses.Count(IsWaiting);
}
