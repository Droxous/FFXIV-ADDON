// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Recovery;
using System.Numerics;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class AwayWatchTests
{
    private readonly AwayWatch _watch = new();
    private DateTime _now = new(2026, 1, 1);

    private bool Second(float input, float x = 0, bool acting = false)
    {
        _now = _now.AddSeconds(1);
        return _watch.Update(input, new Vector3(x, 0, 0), acting, _now);
    }

    [Fact]
    public void Untouched_IsAway()
    {
        for (int i = 0; i < 20; i++)
            Assert.False(Second(i));
        Assert.True(Second(20));
    }

    [Fact]
    public void AntiAfkTap_StaysAway()
    {
        for (int i = 0; i <= 35; i++)
            Second(i);
        for (int round = 0; round < 3; round++)
        {
            Assert.True(Second(0.8f));
            Assert.True(Second(0.6f));
            for (int i = 1; i < 34; i++)
                Assert.True(Second(i + 0.6f));
        }
    }

    [Fact]
    public void PlayerComesBack_IsNoticed()
    {
        for (int i = 0; i <= 35; i++)
            Second(i);
        Second(0);
        Second(0);
        Assert.False(Second(0));
        Assert.False(Second(1));
    }

    [Fact]
    public void OwnReset_IsNoInput()
    {
        Second(0);
        for (int i = 1; i < 20; i++)
        {
            Assert.False(Second(1));
            _watch.SetBack();
        }

        Assert.True(Second(1));
    }

    [Fact]
    public void Fighting_IsNotAway()
    {
        for (int i = 0; i < 40; i++)
            Assert.False(Second(i, acting: i % 3 == 0));
    }

    [Fact]
    public void Walking_IsNotAway()
    {
        for (int i = 0; i < 40; i++)
            Assert.False(Second(i, x: i * 2));
    }

    [Fact]
    public void TimerAlwaysReset_LongStillCounts()
    {
        for (int i = 0; i < 120; i++)
            Assert.False(Second(0));
        Assert.True(Second(0));
    }

    [Fact]
    public void AfterOwnFight_StaysAway()
    {
        Second(0);
        _watch.Fought(_now);
        for (int i = 0; i < 4; i++)
            Assert.False(Second(0));
        Assert.True(Second(0));

        _watch.Returned();
        for (int i = 0; i < 20; i++)
            Assert.False(Second(i));
    }
}
