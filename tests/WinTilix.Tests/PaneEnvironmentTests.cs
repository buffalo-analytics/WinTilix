using WinTilix.Remote;
using Xunit;

namespace WinTilix.Tests;

public class PaneEnvironmentTests
{
    [Fact]
    public void Build_PrependsTheCliFolderAndSetsBothVariables()
    {
        var variables = PaneEnvironment.Build(@"C:\Windows;C:\Tools", @"C:\App\cli\wintilix.exe", "pipe-1");

        Assert.Equal(@"C:\App\cli;C:\Windows;C:\Tools", variables["PATH"]);
        Assert.Equal(@"C:\App\cli\wintilix.exe", variables[RemoteProtocol.CliVariable]);
        Assert.Equal("pipe-1", variables[RemoteProtocol.PipeVariable]);
    }

    [Fact]
    public void Build_DoesNotRepeatTheCliFolderInheritedFromAnOuterPane()
    {
        var variables = PaneEnvironment.Build(@"C:\App\cli\;C:\Windows", @"C:\App\cli\wintilix.exe", "pipe-2");

        Assert.Equal(@"C:\App\cli;C:\Windows", variables["PATH"]);
    }

    [Fact]
    public void Build_WithoutTheCliLeavesPathAloneAndClearsAStaleCliVariable()
    {
        var variables = PaneEnvironment.Build(@"C:\Windows", cliPath: null, "pipe-3");

        Assert.False(variables.ContainsKey("PATH"));
        Assert.True(variables.ContainsKey(RemoteProtocol.CliVariable));
        Assert.Null(variables[RemoteProtocol.CliVariable]);
    }
}
