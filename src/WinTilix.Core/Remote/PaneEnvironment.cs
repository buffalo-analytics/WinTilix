namespace WinTilix.Remote;

/// <summary>
/// The environment changes for a pane's process tree, so <c>wintilix</c> works inside panes without
/// touching the system PATH. A null value removes the variable.
/// </summary>
public static class PaneEnvironment
{
    public const string CliFolderName = "cli";
    public const string CliFileName = "wintilix.exe";

    /// <summary>wintilix.exe in the cli folder beside the app, or null when it is missing.</summary>
    public static string? LocateCli(string appDirectory)
    {
        var path = Path.Combine(appDirectory, CliFolderName, CliFileName);
        return File.Exists(path) ? path : null;
    }

    public static Dictionary<string, string?> Build(string? currentPath, string? cliPath, string pipeName)
    {
        var variables = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            [RemoteProtocol.PipeVariable] = pipeName,
            [RemoteProtocol.CliVariable] = cliPath,
        };

        if (cliPath is not null && Path.GetDirectoryName(cliPath) is { Length: > 0 } cliDirectory)
        {
            var others = (currentPath ?? "")
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                .Where(entry => !string.Equals(entry.TrimEnd('\\'), cliDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            variables["PATH"] = string.Join(Path.PathSeparator, new[] { cliDirectory }.Concat(others));
        }

        return variables;
    }
}
