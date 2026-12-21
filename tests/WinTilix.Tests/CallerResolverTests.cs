using WinTilix.Remote;
using Xunit;

namespace WinTilix.Tests;

public class CallerResolverTests
{
    // 1 WinTilix -> 10 pane A host -> 11 pwsh -> 12 claude -> 13 bash -> 14 wintilix
    //            -> 20 pane B host -> 21 bash
    // 30 explorer -> 31 outside shell -> 32 wintilix
    private static readonly Dictionary<int, int> Parents = new()
    {
        [10] = 1, [11] = 10, [12] = 11, [13] = 12, [14] = 13,
        [20] = 1, [21] = 20,
        [31] = 30, [32] = 31,
    };

    private static readonly HashSet<int> PaneRoots = [10, 20];

    private static DateTime? StartedInOrder(int processId) => new DateTime(2026, 12, 21).AddSeconds(processId);

    [Theory]
    [InlineData(14, 10)]
    [InlineData(12, 10)]
    [InlineData(21, 20)]
    public void FindPaneRoot_WalksUpToTheCallersOwnPane(int caller, int expectedRoot) =>
        Assert.Equal(expectedRoot, CallerResolver.FindPaneRoot(caller, PaneRoots.Contains, Parents, StartedInOrder));

    [Theory]
    [InlineData(32)]
    [InlineData(1)]
    [InlineData(999)]
    public void FindPaneRoot_IsNullOutsideEveryPane(int caller) =>
        Assert.Null(CallerResolver.FindPaneRoot(caller, PaneRoots.Contains, Parents, StartedInOrder));

    [Fact]
    public void FindPaneRoot_RejectsAParentIdReusedByALaterProcess()
    {
        // 40's real parent died; its id 20 now belongs to pane B's host, which started after 40.
        var parents = new Dictionary<int, int>(Parents) { [40] = 20 };
        DateTime? StartTime(int processId) => processId == 40 ? new DateTime(2026, 1, 1) : StartedInOrder(processId);

        Assert.Null(CallerResolver.FindPaneRoot(40, PaneRoots.Contains, parents, StartTime));
    }

    [Fact]
    public void FindPaneRoot_ToleratesUnknownStartTimes() =>
        Assert.Equal(10, CallerResolver.FindPaneRoot(14, PaneRoots.Contains, Parents, _ => null));

    [Fact]
    public void FindPaneRoot_StopsOnACycle()
    {
        var parents = new Dictionary<int, int> { [50] = 51, [51] = 50 };

        Assert.Null(CallerResolver.FindPaneRoot(50, PaneRoots.Contains, parents, _ => null));
    }
}
