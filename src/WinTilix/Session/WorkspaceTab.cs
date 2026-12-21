using System.ComponentModel;
using System.Runtime.CompilerServices;
using WinTilix.Agents;
using WinTilix.Controls;
using WinTilix.Layout;
using WinTilix.Terminal;

namespace WinTilix.Session;

public sealed class WorkspaceTab : IDisposable, INotifyPropertyChanged
{
    private string _title;
    private bool _isRenaming;
    private int _waitingCount;

    public WorkspaceTab(string title, string? clusterId = null)
    {
        _title = title;
        ClusterId = clusterId;
        Hub = new SessionHub();
        Tiling = new TilingHost();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id { get; } = Guid.NewGuid().ToString("N");

    public string Title
    {
        get => _title;
        set => SetField(ref _title, value);
    }

    /// <summary>True while the tab strip shows the inline rename box for this tab.</summary>
    public bool IsRenaming
    {
        get => _isRenaming;
        set => SetField(ref _isRenaming, value);
    }

    /// <summary>Panes in this workspace whose Claude Code agent is waiting for the user.</summary>
    public int WaitingCount
    {
        get => _waitingCount;
        private set => SetField(ref _waitingCount, value);
    }

    public string? ClusterId { get; set; }

    /// <summary>Opened from a Claude Dev Group: closing it can first ask the agents to stop and save.</summary>
    public bool IsAgentGroup { get; init; }

    /// <summary>Set while the agents have been asked to stop and save before the tab closes.</summary>
    public GroupShutdownRun? Shutdown { get; set; }
    public SessionHub Hub { get; }
    public TilingHost Tiling { get; }
    public TerminalPane? FocusedPane { get; set; }

    public void Deactivate() => SetInputEnabled(false);

    public void Activate()
    {
        SetInputEnabled(true);
        foreach (var pane in Tiling.Panes)
        {
            pane.RequestTerminalFit();
        }

        FocusedPane ??= Tiling.Panes.FirstOrDefault();
        FocusedPane?.FocusTerminal();
    }

    public void SetInputEnabled(bool enabled)
    {
        Tiling.IsHitTestVisible = enabled;
        Tiling.Focusable = enabled;
        foreach (var pane in Tiling.Panes)
        {
            pane.SetAcceptsInput(enabled);
        }
    }

    /// <summary>Recounts waiting agents from each pane's last lookup; no registry or process reads.</summary>
    public void RefreshWaitingCount() =>
        WaitingCount = AgentStatus.CountWaiting(Tiling.Panes.Select(pane => pane.Agent?.Status));

    public void Dispose() => Tiling.DisposeAll();

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
