// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Recovery;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class WallWatchTests
{
    [Fact]
    public void OnTheWay_NoJumpsFromTheFirstHit()
    {
        for (int hits = 1; hits <= WallWatch.MaxHits; hits++)
            Assert.True(WallWatch.LeavesOutJumps(hits, nearGoal: false));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void NearTheGoal_JumpsStayAtFirst(int hits, bool leavesOut) =>
        Assert.Equal(leavesOut, WallWatch.LeavesOutJumps(hits, nearGoal: true));
}
