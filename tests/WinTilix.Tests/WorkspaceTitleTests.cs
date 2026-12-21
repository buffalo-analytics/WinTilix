using WinTilix.Session;
using Xunit;

namespace WinTilix.Tests;

public class WorkspaceTitleTests
{
    [Theory]
    [InlineData("Backend team", "Shell", "Backend team")]
    [InlineData("  Backend team  ", "Shell", "Backend team")]
    [InlineData("", "Shell", "Shell")]
    [InlineData("   ", "Shell", "Shell")]
    [InlineData(null, "Shell", "Shell")]
    [InlineData("two\r\nlines", "Shell", "two lines")]
    [InlineData("tab\tseparated", "Shell", "tab separated")]
    public void Resolve_TrimsAndRevertsEmptyNames(string? proposed, string current, string expected) =>
        Assert.Equal(expected, WorkspaceTitle.Resolve(proposed, current));
}
