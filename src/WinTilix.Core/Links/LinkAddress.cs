namespace WinTilix.Links;

/// <summary>Decides which link targets a pane may hand to a browser: absolute http and https only.</summary>
public static class LinkAddress
{
    public static bool TryParse(string? text, out Uri address)
    {
        address = null!;
        if (string.IsNullOrWhiteSpace(text)
            || !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var parsed)
            || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(parsed.Host))
        {
            return false;
        }

        address = parsed;
        return true;
    }
}
