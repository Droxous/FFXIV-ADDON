// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Recovery;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class ReachWatchTests
{
    private readonly ReachWatch _watch = new();
    private DateTime _now = new(2026, 1, 1);

    private bool After(double seconds, float gap, ulong target = 1, bool busy = false)
    {
        _now = _now.AddSeconds(seconds);
        return _watch.NeedsWalk(target, gap, 3, busy, _now);
    }

    [Fact]
    public void StandingFar_WalksAfterPatience()
    {
        Assert.False(After(0, 15));
        Assert.False(After(1, 15));
        Assert.True(After(1, 15));
        Assert.True(_watch.IsOut);
    }

    [Fact]
    public void PluginWalks_LeftAlone()
    {
        Assert.False(After(0, 15));
        Assert.False(After(1, 11));
        Assert.False(After(1, 7));
        Assert.False(After(1, 2.5f));
        Assert.False(_watch.IsOut);
    }

    [Fact]
    public void Dodge_WalksOnceItIsOver()
    {
        Assert.False(After(0, 8));
        Assert.False(After(3, 8, busy: true));
        Assert.True(After(0.1, 8));
    }

    [Fact]
    public void OutOfReachForGood_StopsTrying()
    {
        Assert.False(After(0, 15));
        for (int i = 0; i < ReachWatch.MaxWalks; i++)
            Assert.True(After(2, 15));

        Assert.False(After(2, 15));
        Assert.False(After(2, 15, target: 2));
        Assert.True(After(2, 15, target: 2));
    }
}
