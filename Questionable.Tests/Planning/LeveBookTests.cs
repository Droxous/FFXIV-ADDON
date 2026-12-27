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
        Assert.Equal(22, contents.Levemetes.Count);
        Assert.All(contents.Levemetes, x => Assert.True(x is { TerritoryId: > 0, QuestId: > 0, Leves.Count: > 0 }));
        Assert.NotEmpty(contents.Routes);
        Assert.All(contents.Routes, x => Assert.True(offered.Contains(x.Key) && x.Value.Spots.Count > 0));
    }

    [Fact]
    public void Ids_ReadsRanges() => Assert.Equal([3u, 7u, 8u, 9u], LeveBook.Ids("3,7-9").Order());

    [Theory]
    [InlineData(1, null)]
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
