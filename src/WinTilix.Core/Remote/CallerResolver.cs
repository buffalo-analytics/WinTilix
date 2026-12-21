namespace WinTilix.Remote;

/// <summary>
/// Works out which pane a <c>wintilix</c> caller runs in by walking its parent processes up to a
/// pane's root process (the pane's PtyHost). This is the only way a request is tied to a pane.
/// </summary>
public static class CallerResolver
{
    private const int MaxDepth = 64;

    /// <summary>Resolves against a fresh snapshot of the running processes.</summary>
    public static int? FindPaneRoot(int callerProcessId, IReadOnlySet<int> paneRoots) =>
        FindPaneRoot(
            callerProcessId,
            paneRoots.Contains,
            Native.ProcessSnapshot.ReadParents(),
            Native.ProcessSnapshot.StartTimeOf);

    /// <param name="callerProcessId">The client process id the pipe reports.</param>
    /// <param name="isPaneRoot">True for the root process of a live pane.</param>
    /// <param name="parents">Process id to parent process id, from one snapshot.</param>
    /// <param name="startTimeOf">Start time of a process, or null when unknown.</param>
    /// <returns>The pane root the caller descends from, or null when it is not inside a pane.</returns>
    public static int? FindPaneRoot(
        int callerProcessId,
        Func<int, bool> isPaneRoot,
        IReadOnlyDictionary<int, int> parents,
        Func<int, DateTime?> startTimeOf)
    {
        var seen = new HashSet<int>();
        var processId = callerProcessId;
        for (var depth = 0; depth < MaxDepth && processId > 0 && seen.Add(processId); depth++)
        {
            if (isPaneRoot(processId))
            {
                return processId;
            }

            if (!parents.TryGetValue(processId, out var parentId) || IsReusedParent(parentId, processId, startTimeOf))
            {
                return null;
            }

            processId = parentId;
        }

        return null;
    }

    // Windows keeps a dead parent's id in the child's entry, and the id can be reused later by an
    // unrelated process. A real parent always started before its child.
    private static bool IsReusedParent(int parentId, int childId, Func<int, DateTime?> startTimeOf) =>
        startTimeOf(parentId) is { } parentStart &&
        startTimeOf(childId) is { } childStart &&
        parentStart > childStart;
}
