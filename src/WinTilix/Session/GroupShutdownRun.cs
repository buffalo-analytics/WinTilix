using System.Windows.Threading;
using WinTilix.Agents;
using WinTilix.Controls;

namespace WinTilix.Session;

/// <summary>
/// Closes an agent group gracefully: types <see cref="GroupShutdown.MessageFor"/> into every agent pane
/// (waiting for any agent that is asking the user something) and raises <see cref="Finished"/> once
/// every agent has saved and gone idle, or exited.
/// </summary>
public sealed class GroupShutdownRun : IDisposable
{
    private readonly Dictionary<TerminalPane, ShutdownWatch> _watches;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };

    public GroupShutdownRun(WorkspaceTab tab)
    {
        _watches = tab.Tiling.Panes.ToDictionary(pane => pane, _ => new ShutdownWatch(TimeProvider.System));
        _timer.Tick += async (_, _) => await TickAsync();
    }

    public event Action? Progress;
    public event Action? Finished;

    public int Total => _watches.Count;
    public int Done => _watches.Values.Count(watch => watch.Step == ShutdownStep.Done);
    public int NeedsYou => _watches.Values.Count(watch => watch.NeedsYou);

    public async Task StartAsync()
    {
        await TickAsync();
        _timer.Start();
    }

    public string Describe() =>
        NeedsYou > 0
            ? $"{Done} of {Total} agents saved; {NeedsYou} need you before they can stop."
            : $"{Done} of {Total} agents saved; the tab closes when all are done.";

    private async Task TickAsync()
    {
        foreach (var (pane, watch) in _watches)
        {
            if (watch.Observe(pane.Agent?.Status))
            {
                await pane.TypeLineAsync(GroupShutdown.MessageFor(pane.Agent?.Name));
            }
        }

        Progress?.Invoke();
        if (Done == Total)
        {
            _timer.Stop();
            Finished?.Invoke();
        }
    }

    public void Dispose() => _timer.Stop();
}
