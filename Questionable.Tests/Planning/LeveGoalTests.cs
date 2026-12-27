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
    [InlineData(Job.WAR, false)]
    public void Leves_OnlyForWorkers(Job job, bool expected) => Assert.Equal(expected, LeveGoal.HasLeves(job));

    [Theory]
    [InlineData(0, 7, 3)]
    [InlineData(4, 0, 3)]
    [InlineData(4, 3, 1)]
    [InlineData(4, 4, 3)]
    [InlineData(1, 0, 1)]
    public void Trip_TakesWhatIsLeft(int wanted, int done, int expected) => Assert.Equal(expected, LeveGoal.TripSize(wanted, done));
}
