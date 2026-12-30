using Questionable.Controller.Recovery;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class LeftOutEnemiesTests
{
    [Fact]
    public void LeftOut_ComesBackLater()
    {
        DateTime now = new(2026, 1, 1);
        var enemies = new LeftOutEnemies();
        enemies.Add(7, now);
        Assert.True(enemies.Contains(7, now.AddSeconds(60)));
        Assert.False(enemies.Contains(8, now));
        enemies.Remove(7);
        Assert.False(enemies.Contains(7, now));
        enemies.Add(7, now);
        enemies.Add(8, now + LeftOutEnemies.KeepFor);
        Assert.False(enemies.Contains(7, now + LeftOutEnemies.KeepFor));
    }
}
