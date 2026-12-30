using Microsoft.Extensions.Logging.Abstractions;
using Questionable.Controller.Planning;
using Questionable.Controller.Recovery;
using Xunit;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Tests.Planning;

public sealed class TestBookTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Local);
    private readonly TrackRecord _trackRecord = new((string?)null, NullLogger<TrackRecord>.Instance);
    private readonly TestBook _tests;

    public TestBookTests() => _tests = new((string?)null, _trackRecord, NullLogger<TestBook>.Instance);

    [Fact]
    public void OwnGoal_IsUsedButOnlyOnce()
    {
        PlanGoal own = new() { Kind = EGoal.Craft, ItemId = 5, ItemCount = 200, Enabled = false, Command = "x" };
        PlanGoal goal = TestBook.GoalFor(EGoal.Craft, [new() { Kind = EGoal.Buy }, own], _ => 12);
        Assert.NotSame(own, goal);
        Assert.Equal((5u, 13, 1, true, "x"), (goal.ItemId, goal.ItemCount, goal.Count, goal.Enabled, goal.Command));
        Assert.Equal((200, 0, false), (own.ItemCount, own.Count, own.Enabled));
    }

    [Fact]
    public void EveryKind_HasSomethingToTry()
    {
        foreach (EGoal kind in TestBook.Kinds)
        {
            PlanGoal goal = TestBook.GoalFor(kind, [], _ => 0);
            Assert.True(goal is { Count: 1, Minutes: > 0 } && goal.Kind == kind);
            Assert.Equal(kind is EGoal.Buy or EGoal.Craft or EGoal.Gather or EGoal.Fish, goal.ItemId != 0);
        }

        Assert.DoesNotContain(EGoal.Command, TestBook.Kinds);
    }

    [Fact]
    public void Test_CountsMoreThanAPlan()
    {
        Assert.Null(_tests.Of(EGoal.Fates));
        _tests.Note(EGoal.Fates, ETestResult.Failed, "no zone", Now);
        _tests.Note(EGoal.Hunts, ETestResult.Worked, null, Now);
        Assert.Equal((ETestResult.Failed, false), (_tests.Of(EGoal.Fates)!.Outcome, _tests.Of(EGoal.Fates)!.FromPlan));
        Assert.StartsWith("test Fates: Failed", _tests.Describe()[0], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, false, true, "Worked")]
    [InlineData(0, true, false, "Worked")]
    [InlineData(0, true, true, "Failed")]
    [InlineData(0, false, false, "NotNow")]
    public void TestResult_FollowsWhatItBrought(int count, bool ran, bool outOfTime, string expected) =>
        Assert.Equal(expected, Planner.ResultOf(count, ran, outOfTime).ToString());
}
