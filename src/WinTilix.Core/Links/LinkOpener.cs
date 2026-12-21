using System.Diagnostics;
using WinTilix.Diagnostics;

namespace WinTilix.Links;

/// <summary>Opens a pane's http/https link in Google Chrome, or in the default browser without Chrome.</summary>
public sealed class LinkOpener
{
    public static LinkOpener Shared { get; } = new(ChromeLocator.ForThisMachine(), new RepeatedLinkFilter(TimeSpan.FromSeconds(1)));

    private readonly ChromeLocator _chromeLocator;
    private readonly RepeatedLinkFilter _repeatedLinkFilter;

    public LinkOpener(ChromeLocator chromeLocator, RepeatedLinkFilter repeatedLinkFilter)
    {
        _chromeLocator = chromeLocator;
        _repeatedLinkFilter = repeatedLinkFilter;
    }

    /// <returns>False when the text is not an http/https URL or was just opened.</returns>
    public bool Open(string? text)
    {
        if (!LinkAddress.TryParse(text, out var address))
        {
            DebugLog.Warn("Refused to open a link that is not an absolute http or https URL");
            return false;
        }

        if (!_repeatedLinkFilter.ShouldOpen(address, DateTime.UtcNow))
        {
            return false;
        }

        var chromePath = _chromeLocator.Find();
        var start = chromePath is null
            ? BrowserStartInfo.ForDefaultBrowser(address)
            : BrowserStartInfo.ForChrome(chromePath, address);
        try
        {
            using var process = Process.Start(start);
            return true;
        }
        catch (Exception ex)
        {
            DebugLog.Error($"Opening a link in {(chromePath is null ? "the default browser" : "Chrome")} failed", ex);
            return false;
        }
    }
}
