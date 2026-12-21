using WinTilix.Agents;
using Xunit;

namespace WinTilix.Tests;

[Collection("LocalAppData")]
public class AgentLaunchSpecJsonTests : IDisposable
{
    private readonly string? _previous = Environment.GetEnvironmentVariable("LOCALAPPDATA");
    private readonly string _root = Path.Combine(Path.GetTempPath(), "WinTilix-tests-" + Guid.NewGuid().ToString("N"));

    public AgentLaunchSpecJsonTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("LOCALAPPDATA", _root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("LOCALAPPDATA", _previous);
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Save_WritesAutoCompactInCamelCaseAndLoadsItBack()
    {
        AgentGroupStore.Save(new AgentGroupDefinition
        {
            Name = "Team",
            Agents =
            [
                new AgentLaunchSpec { Name = "coordinator", AutoCompact = true },
                new AgentLaunchSpec { Name = "builder" },
            ],
        });

        Assert.Contains("\"autoCompact\": true", File.ReadAllText(AgentGroupStore.StorePath));
        var agents = AgentGroupStore.LoadAll().Single().Agents;
        Assert.True(agents[0].AutoCompact);
        Assert.False(agents[1].AutoCompact);
    }

    [Fact]
    public void LoadAll_ReadsOldFilesWithoutAutoCompactAsOff()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(AgentGroupStore.StorePath)!);
        File.WriteAllText(
            AgentGroupStore.StorePath,
            """[{"id":"a1","name":"Old","agents":[{"name":"qa","role":"Qa","model":"sonnet"}]}]""");

        var agent = AgentGroupStore.LoadAll().Single().Agents.Single();

        Assert.Equal("qa", agent.Name);
        Assert.False(agent.AutoCompact);
    }

    [Fact]
    public void WithUniqueNamesAndTemplateCopy_KeepAutoCompact()
    {
        var specs = new[] { new AgentLaunchSpec { Name = "builder", AutoCompact = true } };

        Assert.True(ClaudeLauncher.WithUniqueNames(specs).Single().AutoCompact);
        Assert.True(AgentGroupTemplates.Copy(new AgentGroupDefinition { Agents = [.. specs] }).Agents.Single().AutoCompact);
    }
}
