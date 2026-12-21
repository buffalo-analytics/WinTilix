using System.Diagnostics;
using WinTilix.Remote;
using Xunit;

namespace WinTilix.Tests;

/// <summary>
/// Runs the real wintilix.exe against a test-only pipe server. The test process stands in for a
/// pane's root, so the client (its child) resolves to it through the real process snapshot.
/// </summary>
public class RemotePipeEndToEndTests
{
    private static readonly string CliPath = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "WinTilix.Cli", "bin",
        new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name, "net8.0-windows", "wintilix.exe"));

    [Fact]
    public async Task TabGet_AnswersACallerInsideThePane()
    {
        using var server = StartServer(paneRoots: [Environment.ProcessId]);

        var (exitCode, output) = await RunCliAsync(server.PipeName, "tab", "get");

        Assert.Equal((RemoteExitCode.Ok, "Test tab"), (exitCode, output));
    }

    [Fact]
    public async Task TabRename_SendsTheNameAndPrintsTheResult()
    {
        using var server = StartServer(paneRoots: [Environment.ProcessId]);

        var (exitCode, output) = await RunCliAsync(server.PipeName, "tab", "rename", "Release 0.1.15");

        Assert.Equal((RemoteExitCode.Ok, "renamed to Release 0.1.15"), (exitCode, output));
    }

    [Fact]
    public async Task Request_FromOutsideEveryPaneExitsThree()
    {
        using var server = StartServer(paneRoots: [int.MaxValue]);

        var (exitCode, output) = await RunCliAsync(server.PipeName, "tab", "get");

        Assert.Equal(RemoteExitCode.NotInPane, exitCode);
        Assert.Contains("not inside a WinTilix pane", output);
    }

    [Fact]
    public async Task Request_WithoutThePaneVariableExitsThree()
    {
        var (exitCode, _) = await RunCliAsync(pipeName: null, "tab", "get");

        Assert.Equal(RemoteExitCode.NotInPane, exitCode);
    }

    [Fact]
    public async Task Request_WhenNoServerListensExitsFour()
    {
        var (exitCode, output) = await RunCliAsync(RemoteProtocol.PipeNamePrefix() + "absent-" + Guid.NewGuid().ToString("N"), "compact");

        Assert.Equal(RemoteExitCode.AppNotRunning, exitCode);
        Assert.Contains("not running", output);
    }

    [Fact]
    public async Task Help_PrintsUsageWithoutAServer()
    {
        var (exitCode, output) = await RunCliAsync(pipeName: null, "help");

        Assert.Equal((RemoteExitCode.Ok, RemoteCommandLine.Usage), (exitCode, output));
    }

    private static RemoteServer StartServer(HashSet<int> paneRoots)
    {
        var server = new RemoteServer(
            RemoteProtocol.PipeNamePrefix() + "test-" + Guid.NewGuid().ToString("N"),
            (callerProcessId, request) => Task.FromResult(
                CallerResolver.FindPaneRoot(callerProcessId, paneRoots) is null
                    ? new RemoteResponse(RemoteExitCode.NotInPane, "not inside a WinTilix pane")
                    : request.Verb == RemoteVerb.TabRename
                        ? new RemoteResponse(RemoteExitCode.Ok, "renamed to " + request.Argument)
                        : new RemoteResponse(RemoteExitCode.Ok, "Test tab")));
        server.Start();
        return server;
    }

    private static async Task<(int ExitCode, string Output)> RunCliAsync(string? pipeName, params string[] arguments)
    {
        Assert.True(File.Exists(CliPath), $"wintilix.exe not built at {CliPath}");
        var start = new ProcessStartInfo(CliPath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Remove(RemoteProtocol.PipeVariable);
        if (pipeName is not null)
        {
            start.Environment[RemoteProtocol.PipeVariable] = pipeName;
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await process.WaitForExitAsync(timeout.Token);
        return (process.ExitCode, ((await output) + (await error)).Trim());
    }
}
