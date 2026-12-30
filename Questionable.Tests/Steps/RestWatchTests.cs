using Questionable.Controller.Recovery;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class RestWatchTests
{
    private static readonly DateTime Now = new(2026, 1, 1);
    private readonly RestWatch _watch = new();

    private bool Needs(float health, int seconds = 0, bool mayRest = true) =>
        _watch.Needs(health, mayRest, RestWatch.Low, Now.AddSeconds(seconds));

    [Fact]
    public void LowHealth_RestsUntilHealthy()
    {
        Assert.False(Needs(0.7f));
        Assert.True(Needs(0.5f));
        Assert.True(Needs(0.9f, 10));
        Assert.False(Needs(0.96f, 12));
        Assert.False(_watch.IsResting);
    }

    [Fact]
    public void NoRecovery_RestsOnlyOnce()
    {
        Assert.True(Needs(0.5f));
        Assert.False(Needs(0.5f, 41));
        Assert.False(Needs(0.5f, 42));
        Assert.False(Needs(0.5f, 43, mayRest: false));
        Assert.True(Needs(0.5f, 44));
    }

    [Fact]
    public void Attacked_EndsTheRest()
    {
        Assert.True(Needs(0.5f));
        Assert.False(Needs(0.5f, 1, mayRest: false));
        Assert.False(_watch.IsResting);
    }
}
