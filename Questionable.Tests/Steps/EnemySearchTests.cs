// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Numerics;
using Questionable.Controller;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class EnemySearchTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);
    private static readonly Vector3 Center = new(100, 30, -50);

    [Fact]
    public void NobodyThere_WalksAfterWait()
    {
        EnemySearch search = new(Center);

        Assert.Null(search.Next(isAlone: true, Start));
        Assert.Null(search.Next(isAlone: true, Start + EnemySearch.Wait / 2));
        Assert.NotNull(search.Next(isAlone: true, Start + EnemySearch.Wait));
    }

    [Fact]
    public void EnemySeen_StartsWaitAgain()
    {
        EnemySearch search = new(Center);

        Assert.Null(search.Next(isAlone: true, Start));
        Assert.Null(search.Next(isAlone: false, Start + EnemySearch.Wait));
        Assert.Null(search.Next(isAlone: true, Start + EnemySearch.Wait * 1.5));
    }

    [Fact]
    public void Places_GetFartherThenReturn()
    {
        EnemySearch search = new(Center);
        List<float> distances = [];
        for (int i = 0; i < 13; i++)
        {
            Assert.Null(search.Next(isAlone: true, Start));
            distances.Add(Vector3.Distance(Center, search.Next(isAlone: true, Start + EnemySearch.Wait)!.Value));
        }

        Assert.All(distances[..4], x => Assert.Equal(40, x, 0.01f));
        Assert.All(distances[4..12], x => Assert.Equal(80, x, 0.01f));
        Assert.Equal(0, distances[12], 0.01f);
    }
}
