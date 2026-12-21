using WinTilix.Remote;
using Xunit;

namespace WinTilix.Tests;

public class RemoteCommandLineTests
{
    [Theory]
    [InlineData]
    [InlineData("help")]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("HELP")]
    public void Parse_HelpWordsAndNoArgumentsGiveHelp(params string[] arguments)
    {
        var parsed = RemoteCommandLine.Parse(arguments);

        Assert.True(parsed.IsHelp);
        Assert.Null(parsed.Request);
    }

    [Fact]
    public void Parse_TabGet() =>
        Assert.Equal(new RemoteRequest(RemoteVerb.TabGet), RemoteCommandLine.Parse(["tab", "get"]).Request);

    [Fact]
    public void Parse_TabRenameKeepsTheQuotedName() =>
        Assert.Equal(
            new RemoteRequest(RemoteVerb.TabRename, "LIMS backend"),
            RemoteCommandLine.Parse(["tab", "rename", "LIMS backend"]).Request);

    [Fact]
    public void Parse_TabRenameJoinsUnquotedWords() =>
        Assert.Equal(
            new RemoteRequest(RemoteVerb.TabRename, "LIMS backend"),
            RemoteCommandLine.Parse(["Tab", "RENAME", "LIMS", "backend"]).Request);

    [Fact]
    public void Parse_Compact() =>
        Assert.Equal(new RemoteRequest(RemoteVerb.Compact), RemoteCommandLine.Parse(["compact"]).Request);

    [Theory]
    [InlineData("tab")]
    [InlineData("tab", "rename")]
    [InlineData("tab", "rename", "  ")]
    [InlineData("tab", "get", "extra")]
    [InlineData("tab", "close")]
    [InlineData("compact", "now")]
    [InlineData("help", "me")]
    [InlineData("rename")]
    public void Parse_BadCommandsGiveAnErrorWithUsage(params string[] arguments)
    {
        var parsed = RemoteCommandLine.Parse(arguments);

        Assert.Null(parsed.Request);
        Assert.False(parsed.IsHelp);
        Assert.Contains(RemoteCommandLine.Usage, parsed.Error);
    }
}
