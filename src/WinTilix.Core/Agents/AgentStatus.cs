namespace WinTilix.Agents;

/// <summary>Status values Claude Code writes to its session registry, and the "needs you" rules built on them.</summary>
public static class AgentStatus
{
    public const string Waiting = "waiting";

    /// <summary>True when the session is blocked on the user (input or a permission question).</summary>
    public static bool IsWaiting(string? status) =>
        string.Equals(status, Waiting, StringComparison.OrdinalIgnoreCase);

    public static int CountWaiting(IEnumerable<string?> statuses) => statuses.Count(IsWaiting);
}
