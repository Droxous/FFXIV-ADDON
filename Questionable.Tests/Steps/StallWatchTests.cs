// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System;
using System.Numerics;
using Questionable.Controller.Recovery;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class StallWatchTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(6);
    private readonly StallWatch _watch = new();

    private bool At(int second, float x = 0, uint health = 100, bool acting = false) =>
        _watch.Update(new Vector3(x, 0, 0), (1, health), acting, Patience, Start.AddSeconds(second));

    [Fact]
    public void StandingStill_IsNoticed()
    {
        Assert.False(At(0));
        Assert.False(At(5));
        // The others hurt the enemy in the meantime.
        Assert.True(At(6, health: 90));
    }

    [Fact]
    public void Walking_IsFine()
    {
        Assert.False(At(0));
        Assert.False(At(5, x: 3));
        Assert.False(At(10, x: 6));
    }

    [Fact]
    public void UselessAttacks_AreNoticed()
    {
        for (int second = 0; second < 20; ++second)
            Assert.False(At(second, acting: true));
        Assert.True(At(20, acting: true));
    }

    [Fact]
    public void GoodAttacks_AreFine()
    {
        for (int second = 0; second < 60; ++second)
            Assert.False(At(second, health: (uint)(100 - second), acting: true));
    }

    [Fact]
    public void Reset_StartsOver()
    {
        At(0);
        _watch.Reset();
        Assert.False(At(30));
    }
}
