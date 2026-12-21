namespace WinTilix.Links;

/// <summary>
/// Drops a second request for the same URL that arrives straight after the first, so one click that
/// reaches the host by two routes (link handler and popup request) opens one browser tab.
/// </summary>
public sealed class RepeatedLinkFilter
{
    private readonly TimeSpan _window;
    private readonly object _lock = new();
    private string? _lastAddress;
    private DateTime _lastOpenedUtc;

    public RepeatedLinkFilter(TimeSpan window) => _window = window;

    public bool ShouldOpen(Uri address, DateTime nowUtc)
    {
        lock (_lock)
        {
            if (address.AbsoluteUri == _lastAddress && nowUtc - _lastOpenedUtc < _window)
            {
                return false;
            }

            _lastAddress = address.AbsoluteUri;
            _lastOpenedUtc = nowUtc;
            return true;
        }
    }
}
