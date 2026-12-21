using System.Windows.Threading;
using WinTilix.Agents;
using WinTilix.Controls;
using WinTilix.Remote;

namespace WinTilix.Session;

/// <summary>
/// Answers <c>wintilix</c> requests. The caller's pane comes only from its process ancestry, so a
/// session can read or rename its own tab and compact its own pane, never another one.
/// </summary>
public sealed class PaneCommandHandler(WorkspaceManager workspaces, Dispatcher dispatcher)
{
    private static readonly RemoteResponse NotInPane = new(RemoteExitCode.NotInPane, "not inside a WinTilix pane");

    /// <summary>Raised on the UI thread after a caller renamed its tab.</summary>
    public event Action<WorkspaceTab>? TabRenamed;

    /// <summary>Called from the pipe server's thread.</summary>
    public async Task<RemoteResponse> HandleAsync(int callerProcessId, RemoteRequest request)
    {
        var paneRoots = await dispatcher.InvokeAsync(ReadPaneRoots);
        var root = CallerResolver.FindPaneRoot(callerProcessId, paneRoots);
        return root is null
            ? NotInPane
            : await dispatcher.InvokeAsync(() => Execute(root.Value, request));
    }

    private HashSet<int> ReadPaneRoots() =>
        workspaces.Tabs
            .SelectMany(tab => tab.Tiling.Panes)
            .Select(pane => pane.SessionProcessId)
            .OfType<int>()
            .ToHashSet();

    private RemoteResponse Execute(int paneRoot, RemoteRequest request)
    {
        foreach (var tab in workspaces.Tabs)
        {
            if (tab.Tiling.Panes.FirstOrDefault(pane => pane.SessionProcessId == paneRoot) is { } pane)
            {
                return Execute(tab, pane, request);
            }
        }

        // The pane closed while the caller's ancestry was being checked.
        return NotInPane;
    }

    private RemoteResponse Execute(WorkspaceTab tab, TerminalPane pane, RemoteRequest request) =>
        request.Verb switch
        {
            RemoteVerb.TabGet => new RemoteResponse(RemoteExitCode.Ok, tab.Title),
            RemoteVerb.TabRename => Rename(tab, request.Argument),
            RemoteVerb.Compact => Compact(pane),
            _ => new RemoteResponse(RemoteExitCode.Refused, "unknown request"),
        };

    private RemoteResponse Rename(WorkspaceTab tab, string proposed)
    {
        if (string.IsNullOrWhiteSpace(proposed))
        {
            return new RemoteResponse(RemoteExitCode.Refused, "tab name is empty");
        }

        if (tab.IsRenaming)
        {
            return new RemoteResponse(RemoteExitCode.Refused, "the tab is being renamed by hand right now");
        }

        tab.Title = WorkspaceTitle.Resolve(proposed, tab.Title);
        TabRenamed?.Invoke(tab);
        return new RemoteResponse(RemoteExitCode.Ok, tab.Title);
    }

    private static RemoteResponse Compact(TerminalPane pane) =>
        pane.RequestCompact() switch
        {
            null => new RemoteResponse(RemoteExitCode.Refused, "auto-compact is off for this agent"),
            CompactRequestOutcome.Queued => new RemoteResponse(
                RemoteExitCode.Ok,
                $"compact queued; it is sent after the agent has been idle for {AutoCompactQueue.IdleDelay.TotalSeconds:0} s"),
            CompactRequestOutcome.AlreadyQueued => new RemoteResponse(RemoteExitCode.Ok, "compact already queued"),
            _ => new RemoteResponse(
                RemoteExitCode.Refused,
                $"a compact was sent less than {AutoCompactQueue.Cooldown.TotalMinutes:0} minutes ago"),
        };
}
