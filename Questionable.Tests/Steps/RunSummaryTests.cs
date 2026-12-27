// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Recovery;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class RunSummaryTests
{
    [Fact]
    public void Gained_ListsOnlyHigherLevels() =>
        Assert.Equal([("1", 10, 12)], RunSummary.Gained([5, 10, 90], [5, 12, 90], x => $"{x}"));

    [Fact]
    public void Gained_SurvivesMissingLevels() =>
        Assert.Empty(RunSummary.Gained([], [5, 12], x => $"{x}"));

    [Fact]
    public void Describe_LeavesOutZeros()
    {
        string text = RunSummary.Describe(new(3, 0, 1, 0, 0, [("PLD", 50, 52)]), TimeSpan.FromMinutes(125));

        Assert.Equal("2 h 5 min, 3 quests, 1 duties, PLD 50 to 52", text);
    }
}
