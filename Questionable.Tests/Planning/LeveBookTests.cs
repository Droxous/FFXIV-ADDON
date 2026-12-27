// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Steps.Activities;
using Questionable.Data;
using Questionable.Functions;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class LeveBookTests
{
    [Fact]
    public void Contents_AreComplete()
    {
        LeveBook.Contents contents = LeveBook.Read();
        HashSet<uint> offered = [.. contents.Levemetes.SelectMany(x => x.Leves)];
        Assert.Equal(27, contents.Levemetes.Count);
        Assert.All(contents.Levemetes, x => Assert.True(x is { TerritoryId: > 0, QuestId: > 0, Leves.Count: > 0 }));
        Assert.NotEmpty(contents.Routes);
        Assert.All(contents.Routes, x => Assert.True(offered.Contains(x.Key) && x.Value.Spots.Count > 0));
    }

    // No list has them, so taking one would wait for nothing.
    [Fact]
    public void TrialLeves_AreNotOffered() =>
        Assert.DoesNotContain(LeveBook.Read().Levemetes, x => x.Leves.Overlaps(TrialLeves.All));

    [Fact]
    public void Things_LeaveOutEnemies() =>
        Assert.Equal([2000707u, 2001092u, 2001104u], LeveBook.ThingsOf([47, 2001092, 49]).Order());

    [Theory]
    [InlineData(5, 1)]
    [InlineData(1, 0)]
    public void Calm_OnlyWhereItIsWanted(uint rule, int expected) =>
        Assert.Equal(expected, LeveBook.CalmOf(rule, [(867, 3, 60), (338, 0, 0), (867, 1, 60)]).Count);

    [Fact]
    public void Ids_ReadsRanges() => Assert.Equal([3u, 7u, 8u, 9u], LeveBook.Ids("3,7-9").Order());

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, Job.ADV)]
    [InlineData(2, Job.MIN)]
    [InlineData(4, Job.FSH)]
    [InlineData(5, Job.CRP)]
    [InlineData(12, Job.CUL)]
    [InlineData(13, null)]
    public void JobOf_FollowsTheGame(uint type, Job? expected) => Assert.Equal(expected, LeveBook.JobOf(type));

    [Theory]
    [InlineData(60, 500, 294u)]
    [InlineData(95, 500, 218u)]
    [InlineData(90, 500, 220u)]
    [InlineData(20, 120, 220u)]
    [InlineData(20, 10, null)]
    [InlineData(100, 500, null)]
    public void Boost_CheapestThatIsEnough(int chance, uint gp, uint? expected) =>
        Assert.Equal(expected, LeveGather.PickBoost(Job.BTN, 50, gp, chance));

    [Fact]
    public void MenuText_IgnoresNumbers() =>
        Assert.True(LeveFunctions.IsSame("Large-scale Leves. (Allowances required: 10)", "Large-scale leves. (Allowances required: )"));
}
