using WinTilix.Agents;
using Xunit;

namespace WinTilix.Tests;

public class AgentLocatorTests
{
    [Theory]
    [InlineData("COORDINATOR + lims.earth deploy owner [98]", AgentRoleKind.Coordinator)]
    [InlineData("GATE REVIEWER, read-only [ed]", AgentRoleKind.Reviewer)]
    [InlineData("SECOND GATE REVIEWER, read-only", AgentRoleKind.Reviewer)]
    [InlineData("BACKEND [64]: Telegram, ingest", AgentRoleKind.Backend)]
    [InlineData("UI + DEPLOY SCRIPT [c3]", AgentRoleKind.Ui)]
    [InlineData("HMI BUILDER [0a]", AgentRoleKind.Builder)]
    [InlineData("BUILDER, standby [new]", AgentRoleKind.Builder)]
    [InlineData("UX QA, review-only [60]", AgentRoleKind.Qa)]
    [InlineData("build things", AgentRoleKind.Unknown)]
    [InlineData(null, AgentRoleKind.Unknown)]
    public void Classify_MapsRoleTextToKind(string? role, AgentRoleKind expected) =>
        Assert.Equal(expected, AgentRoleCatalog.Classify(role));

    [Fact]
    public void ColorHex_GivesEveryKindADistinctColour()
    {
        var colours = Enum.GetValues<AgentRoleKind>().Select(AgentRoleCatalog.ColorHex).ToList();
        Assert.Equal(colours.Count, colours.Distinct().Count());
    }

    [Fact]
    public void FindSessionPid_PrefersTheNearestDescendant()
    {
        var children = new Dictionary<int, List<int>>
        {
            [1] = [2],
            [2] = [3, 4],
            [3] = [5],
        };

        var found = AgentLocator.FindSessionPid(1, pid => pid is 5 or 4, children);

        Assert.Equal(4, found);
    }

    [Fact]
    public void FindSessionPid_ReturnsNullWhenNoSessionInTree()
    {
        var children = new Dictionary<int, List<int>> { [1] = [2] };

        Assert.Null(AgentLocator.FindSessionPid(1, _ => false, children));
    }

    [Fact]
    public void ReadSessions_ReadsNameAndStatusAndSkipsBadFiles()
    {
        var dir = Path.Combine(Path.GetTempPath(), "WinTilix-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "10.json"), """{"pid":10,"name":"davidp-12","status":"busy"}""");
            File.WriteAllText(Path.Combine(dir, "11.json"), "{ not json");
            File.WriteAllText(Path.Combine(dir, "12.json"), """{"pid":12}""");

            var sessions = AgentLocator.ReadSessions(dir);

            Assert.Equal(new AgentSession("davidp-12", "busy", null), sessions[10]);
            Assert.Single(sessions);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ReadSessions_ReadsWaitingForAndIgnoresNonStringValues()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WinTilix-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(
                Path.Combine(directory, "20.json"),
                """{"pid":20,"name":"davidp-18","status":"waiting","waitingFor":"input needed"}""");
            File.WriteAllText(
                Path.Combine(directory, "21.json"),
                """{"pid":21,"name":"davidp-19","status":"idle","waitingFor":null}""");
            File.WriteAllText(
                Path.Combine(directory, "22.json"),
                """{"pid":22,"name":"davidp-20","status":7,"waitingFor":{"kind":"permission"}}""");
            File.WriteAllText(Path.Combine(directory, "20.key"), "not a session");

            var sessions = AgentLocator.ReadSessions(directory);

            Assert.Equal(new AgentSession("davidp-18", "waiting", "input needed"), sessions[20]);
            Assert.Equal(new AgentSession("davidp-19", "idle", null), sessions[21]);
            Assert.Equal(new AgentSession("davidp-20", null, null), sessions[22]);
            Assert.Equal(3, sessions.Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("waiting", true)]
    [InlineData("Waiting", true)]
    [InlineData("busy", false)]
    [InlineData("idle", false)]
    [InlineData("shell", false)]
    [InlineData(null, false)]
    public void IsWaiting_MatchesOnlyTheWaitingStatus(string? status, bool expected)
    {
        Assert.Equal(expected, AgentStatus.IsWaiting(status));
        Assert.Equal(expected, new AgentInfo("agent", null, AgentRoleKind.Unknown, status).IsWaiting);
    }

    [Fact]
    public void CountWaiting_CountsOnlyWaitingPanes()
    {
        string?[] statuses = ["waiting", "busy", null, "idle", "waiting", "shell", "WAITING"];

        Assert.Equal(3, AgentStatus.CountWaiting(statuses));
        Assert.Equal(0, AgentStatus.CountWaiting([]));
    }
}
