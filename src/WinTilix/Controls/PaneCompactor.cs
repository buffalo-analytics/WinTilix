using WinTilix.Agents;
using WinTilix.Terminal;

namespace WinTilix.Controls;

/// <summary>
/// Types <c>/compact</c> into one pane: queued from <c>wintilix compact</c> when the pane's agent
/// has auto-compact on, or right away from the badge menu.
/// </summary>
internal sealed class PaneCompactor(Func<ConPtySession?> session)
{
    // Claude Code treats text and Enter arriving in one burst as a paste, so Enter follows after a pause.
    private static readonly TimeSpan EnterDelay = TimeSpan.FromMilliseconds(300);

    private readonly AutoCompactQueue _queue = new(TimeProvider.System);

    public bool AutoCompact { get; set; }
    public bool IsQueued => _queue.IsQueued;

    /// <summary>The last thing that happened, for the badge tooltip; null until something did.</summary>
    public string? Note { get; private set; }

    public event Action<string>? NoteChanged;

    /// <summary>Null when auto-compact is off for this pane.</summary>
    public CompactRequestOutcome? Request()
    {
        if (!AutoCompact)
        {
            return null;
        }

        var outcome = _queue.Request();
        if (outcome == CompactRequestOutcome.Queued)
        {
            SetNote("auto-compact queued");
        }

        return outcome;
    }

    /// <summary>Called with each fresh registry status of the pane's agent.</summary>
    public async Task ObserveAsync(string? status)
    {
        switch (_queue.Observe(status))
        {
            case CompactDecision.Send:
                await TypeCompactAsync("auto-compact sent");
                break;
            case CompactDecision.Drop:
                SetNote("auto-compact dropped: the agent is asking you something");
                break;
        }
    }

    public async Task SendNowAsync()
    {
        _queue.RecordSent();
        await TypeCompactAsync("compact sent");
    }

    public void Cancel() => _queue.Cancel();

    private async Task TypeCompactAsync(string note)
    {
        var target = session();
        if (target is null)
        {
            return;
        }

        target.Write("/compact");
        await Task.Delay(EnterDelay);
        target.Write("\r");
        SetNote(note);
    }

    private void SetNote(string text)
    {
        Note = $"{text} at {DateTime.Now:HH:mm}";
        NoteChanged?.Invoke(Note);
    }
}
