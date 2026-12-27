// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Recovery;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class FightWatchTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly FightWatch _watch = new();

    [Fact]
    public void NobodyHurt_IsHopeless()
    {
        Assert.False(_watch.IsHopeless(1, 100, Start));
        // Another target alone isn't progress.
        Assert.False(_watch.IsHopeless(2, 50, Start.AddSeconds(30)));
        Assert.False(_watch.WalksOn(Start.AddSeconds(30)));
        Assert.True(_watch.IsHopeless(null, 0, Start.Add(FightWatch.Limit)));
        Assert.True(_watch.WalksOn(Start.Add(FightWatch.Limit)));
        Assert.False(_watch.WalksOn(Start.Add(FightWatch.Limit + FightWatch.WalkOn)));
    }

    [Fact]
    public void EnemyLosesHealth_KeepsFighting()
    {
        Assert.False(_watch.IsHopeless(1, 100, Start));
        Assert.False(_watch.IsHopeless(1, 90, Start.AddSeconds(50)));
        Assert.False(_watch.IsHopeless(1, 90, Start.AddSeconds(100)));
        Assert.True(_watch.IsHopeless(1, 90, Start.AddSeconds(110)));
    }

    [Fact]
    public void NewFight_StartsOver()
    {
        Assert.False(_watch.IsHopeless(1, 100, Start));
        _watch.Begin();
        Assert.False(_watch.IsHopeless(1, 100, Start.AddMinutes(5)));
    }
}
