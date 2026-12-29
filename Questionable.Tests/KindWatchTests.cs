// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller;
using Xunit;

namespace Questionable.Tests;

public sealed class KindWatchTests
{
    private const uint Marmot = 351;
    private const uint Hornet = 385;
    private static readonly DateTime Now = new(2026, 12, 29, 20, 0, 0, DateTimeKind.Local);

    [Fact]
    public void TwoUnmarked_KindIsDone()
    {
        KindWatch watch = new();
        Assert.False(watch.See(Marmot, 1, marked: false, Now));
        Assert.False(watch.See(Marmot, 2, marked: false, Now));
        Assert.True(watch.See(Marmot, 2, marked: false, Now + KindWatch.ForTwo));
        Assert.True(watch.IsDone(Marmot));
        Assert.False(watch.IsDone(Hornet));
        Assert.False(watch.See(Marmot, 1, marked: false, Now + KindWatch.ForOne));
    }

    [Fact]
    public void OneUnmarked_TakesLonger()
    {
        KindWatch watch = new();
        watch.See(Marmot, 1, marked: false, Now);
        Assert.False(watch.See(Marmot, 1, marked: false, Now + KindWatch.ForTwo));
        Assert.True(watch.See(Marmot, 1, marked: false, Now + KindWatch.ForOne));
    }

    [Fact]
    public void MarkedAgain_KindIsWanted()
    {
        KindWatch watch = new();
        watch.See(Marmot, 1, marked: false, Now);
        watch.See(Marmot, 1, marked: false, Now + KindWatch.ForOne);
        watch.See(Marmot, 2, marked: true, Now + KindWatch.ForOne);
        Assert.False(watch.IsDone(Marmot));
        Assert.False(watch.See(Marmot, 1, marked: false, Now + KindWatch.ForOne));
    }

    [Fact]
    public void Step_EndsOnlyWithAllKindsDone()
    {
        byte[] some = [0, 0x33, 0, 0, 0, 0];
        Assert.True(CombatController.IsAllDone([Marmot, Hornet], _ => true, some));
        Assert.False(CombatController.IsAllDone([Marmot, Hornet], x => x == Marmot, some));
        Assert.False(CombatController.IsAllDone([Marmot], _ => true, new byte[6]));
        Assert.False(CombatController.IsAllDone([Marmot], _ => true, null));
        Assert.False(CombatController.IsAllDone([], _ => true, some));
    }
}
