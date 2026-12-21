namespace WinTilix.Remote;

/// <summary>A parsed <c>wintilix</c> command line: a request for the app, help, or a usage error.</summary>
public sealed record ParsedCommand(RemoteRequest? Request, bool IsHelp = false, string? Error = null);

public static class RemoteCommandLine
{
    public const string Usage = "usage: wintilix tab get | tab rename \"<name>\" | compact | help";

    public static ParsedCommand Parse(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0 || IsHelpWord(arguments[0]))
        {
            return arguments.Count <= 1 ? new ParsedCommand(null, IsHelp: true) : Fail("help takes no arguments");
        }

        var command = arguments[0].ToLowerInvariant();
        if (command == "compact")
        {
            return arguments.Count == 1
                ? new ParsedCommand(new RemoteRequest(RemoteVerb.Compact))
                : Fail("compact takes no arguments");
        }

        if (command != "tab")
        {
            return Fail($"unknown command '{arguments[0]}'");
        }

        var action = arguments.Count > 1 ? arguments[1].ToLowerInvariant() : "";
        switch (action)
        {
            case "get":
                return arguments.Count == 2
                    ? new ParsedCommand(new RemoteRequest(RemoteVerb.TabGet))
                    : Fail("tab get takes no arguments");
            case "rename":
                var name = string.Join(' ', arguments.Skip(2)).Trim();
                return name.Length > 0
                    ? new ParsedCommand(new RemoteRequest(RemoteVerb.TabRename, name))
                    : Fail("tab rename needs a name");
            default:
                return Fail("tab needs 'get' or 'rename'");
        }
    }

    private static bool IsHelpWord(string argument) =>
        argument.ToLowerInvariant() is "help" or "--help" or "-h" or "/?";

    private static ParsedCommand Fail(string reason) => new(null, Error: $"{reason}; {Usage}");
}
