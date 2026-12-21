namespace WinTilix.Session;

/// <summary>Rules for renaming a workspace tab.</summary>
public static class WorkspaceTitle
{
    /// <summary>
    /// The title to keep after an inline edit: the trimmed proposal on one line,
    /// or the current title when the proposal is empty.
    /// </summary>
    public static string Resolve(string? proposed, string current)
    {
        if (string.IsNullOrWhiteSpace(proposed))
        {
            return current;
        }

        var singleLine = string.Join(
            ' ',
            proposed.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return singleLine.Trim();
    }
}
