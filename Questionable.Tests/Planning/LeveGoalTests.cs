// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Planning;
using Questionable.Data;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class LeveGoalTests
{
    private static LeveBook.Leve Leve(uint id, int level, long exp = 0, uint item = 0, int amount = 1, int handIns = 1) =>
        new(id, "", Job.CRP, level, exp, item, amount, handIns, new(1, 1, default));

    [Fact]
    public void Offers_SortedByLevelBagsAndExp()
    {
        LeveBook.Leve[] leves = [Leve(1, 10, exp: 900), Leve(2, 20, exp: 100), Leve(3, 20, exp: 50, handIns: 3), Leve(4, 20, exp: 10)];
        Assert.Equal([4u, 3u, 2u, 1u], LeveGoal.Sort(leves, x => x.Id is 1 or 4).Select(x => x.Id));
    }

    private static LeveBook.Leve FightLeve(uint id, int level, uint friend = 0, int calm = 0) => new(id, "", Job.ADV, level, 0, 0, 0, 1, new(1, 1, default),
        new(1, default, 1, new HashSet<uint>(), calm > 0 ? new Dictionary<uint, int> { [5] = calm } : [], friend));

    [Fact]
    public void Offers_DelicateOnesLast() =>
        Assert.Equal([3u, 4u, 1u, 2u], LeveGoal.Sort([FightLeve(1, 20, friend: 9), FightLeve(2, 20, calm: 50), FightLeve(3, 25, friend: 9), FightLeve(4, 20)],
            _ => false).Select(x => x.Id));

    [Theory]
    [InlineData(Job.WAR, true)]
    [InlineData(Job.CRP, false)]
    [InlineData(Job.MIN, false)]
    public void FightLeve_OnlyForFighters(Job job, bool expected) => Assert.Equal(expected, FightLeve(1, 20).IsFor(job));

    [Theory]
    [InlineData(20, 50, false)]
    [InlineData(30, 50, false)]
    [InlineData(31, 50, true)]
    [InlineData(100, 0, false)]
    public void CalmLeve_NotForStrongJobs(int level, int calm, bool expected) =>
        Assert.Equal(expected, FightLeve(1, 20, calm: calm).IsTooWeakFor(level));

    [Fact]
    public void Needs_AddsUpSameItem()
    {
        LeveBook.Leve[] leves = [Leve(1, 1, item: 7, amount: 2, handIns: 3), Leve(2, 1, item: 7), Leve(3, 1, item: 8, amount: 5, handIns: 3)];
        Dictionary<uint, int> needs = LeveGoal.Needs(leves, x => x.Id == 3);
        Assert.Equal(7, needs[7]);
        Assert.Equal(5, needs[8]);
    }

    [Theory]
    [InlineData(Job.CRP, true)]
    [InlineData(Job.CUL, true)]
    [InlineData(Job.MIN, true)]
    [InlineData(Job.FSH, true)]
    [InlineData(Job.WAR, true)]
    [InlineData(Job.ADV, false)]
    public void Leves_ForEveryJob(Job job, bool expected) => Assert.Equal(expected, LeveGoal.HasLeves(job));

    [Fact]
    public void Zones_EndAtTheClient()
    {
        LeveBook.Client client = new(1, 130, default);
        LeveBook.Leve[] open = [Leve(1, 20) with { Client = client }, Leve(2, 20) with { Client = client }, Leve(3, 20) with { Client = new(2, 9, default) }];
        Assert.Equal([145u, 146u, 130u], LeveGoal.Zones(open, x => 144 + x.Id, _ => true));
        Assert.Equal([146u, 130u], LeveGoal.Zones(open, x => 144 + x.Id, x => x != 145));
        Assert.Equal([130u], LeveGoal.Zones(open, _ => null, _ => true));
    }

    [Theory]
    [InlineData(0, 7, 3)]
    [InlineData(4, 0, 3)]
    [InlineData(4, 3, 1)]
    [InlineData(4, 4, 3)]
    [InlineData(1, 0, 1)]
    public void Trip_TakesWhatIsLeft(int wanted, int done, int expected) => Assert.Equal(expected, LeveGoal.TripSize(wanted, done));
}
