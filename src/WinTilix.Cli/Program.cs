using System.IO.Pipes;
using System.Text;
using WinTilix.Remote;

// Pipes (Claude Code's Bash tool, scripts) get UTF-8; a console keeps its own encoding.
if (Console.IsOutputRedirected)
{
    Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
}

if (Console.IsErrorRedirected)
{
    Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
}

var parsed = RemoteCommandLine.Parse(args);
if (parsed.IsHelp)
{
    Console.WriteLine(RemoteCommandLine.Usage);
    return RemoteExitCode.Ok;
}

if (parsed.Request is null)
{
    return Fail(RemoteExitCode.Refused, parsed.Error ?? RemoteCommandLine.Usage);
}

var pipeName = Environment.GetEnvironmentVariable(RemoteProtocol.PipeVariable);
if (string.IsNullOrEmpty(pipeName) || !pipeName.StartsWith(RemoteProtocol.PipeNamePrefix(), StringComparison.Ordinal))
{
    return Fail(RemoteExitCode.NotInPane, "not inside a WinTilix pane");
}

try
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    await using var pipe = new NamedPipeClientStream(
        ".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
    await pipe.ConnectAsync(2000, timeout.Token);
    if (!RemoteProtocol.IsOwnedByCurrentUser(pipe))
    {
        return Fail(RemoteExitCode.AppNotRunning, "the wintilix pipe is not owned by you");
    }

    await RemoteProtocol.WriteRequestAsync(pipe, parsed.Request, timeout.Token);
    var response = await RemoteProtocol.ReadResponseAsync(pipe, timeout.Token);
    if (response.ExitCode == RemoteExitCode.Ok)
    {
        Console.WriteLine(response.Message);
        return RemoteExitCode.Ok;
    }

    return Fail(response.ExitCode, response.Message);
}
catch (TimeoutException)
{
    return Fail(RemoteExitCode.AppNotRunning, "WinTilix is not running");
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OperationCanceledException or InvalidDataException)
{
    return Fail(RemoteExitCode.AppNotRunning, "WinTilix did not answer: " + exception.Message);
}

static int Fail(int exitCode, string message)
{
    Console.Error.WriteLine("wintilix: " + message);
    return exitCode;
}
