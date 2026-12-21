using System.Diagnostics;

namespace WinTilix.Links;

/// <summary>Builds the process start for a link: Chrome with the URL as one argument, or the default browser.</summary>
public static class BrowserStartInfo
{
    public static ProcessStartInfo ForChrome(string chromePath, Uri address)
    {
        var start = new ProcessStartInfo(chromePath) { UseShellExecute = false };
        start.ArgumentList.Add(address.AbsoluteUri);
        return start;
    }

    public static ProcessStartInfo ForDefaultBrowser(Uri address) =>
        new(address.AbsoluteUri) { UseShellExecute = true };
}
