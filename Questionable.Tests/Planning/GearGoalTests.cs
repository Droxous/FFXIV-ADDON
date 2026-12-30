using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class GearGoalTests
{
    private static readonly DateTime Later = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Local);

    [Fact]
    public void WantedLevel_EndsTheGoal()
    {
        Assert.Equal(GoalCheck.EState.Done, GearGoal.Decide(50, 50, null).State);
        Assert.Equal(GoalCheck.EState.Ready, GearGoal.Decide(50, 49, null).State);
    }

    [Fact]
    public void NothingBetter_EndsOnlyTheOpenGoal()
    {
        Assert.Equal(GoalCheck.EState.Ready, GearGoal.Decide(0, 49, null).State);
        Assert.Equal(GoalCheck.EState.Done, GearGoal.Decide(0, 49, Later).State);
        Assert.Equal(GoalCheck.EState.Blocked, GearGoal.Decide(50, 49, Later).State);
    }

    [Fact]
    public void Gain_StartsTheSearchOver()
    {
        GearGoal.Search search = new();
        search.Note(40);
        (search.Runs, search.IsWorn, search.EndedAt) = (5, true, Later);
        search.Note(40);
        Assert.False(search.CanRun);

        search.Note(41);
        Assert.True(search.CanRun);
        Assert.False(search.IsWorn);
        Assert.Null(search.EndedAt);
    }

    [Fact]
    public void FailedRuns_EndTheSearch()
    {
        GearGoal.Search search = new() { Fails = 2 };
        Assert.False(search.CanRun);
    }
}
