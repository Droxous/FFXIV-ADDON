// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class LevelGoalTests
{
    private static readonly DateTime Now = new(2026, 12, 28, 20, 0, 0, DateTimeKind.Local);

    [Fact]
    public void OneReadyJob_IsEnough() =>
        Assert.Equal(GoalCheck.EState.Ready, LevelGoal.Combine([GoalCheck.Done(), GoalCheck.Blocked("a"), GoalCheck.Ready], "done").State);

    [Fact]
    public void AllDone_EndsGroup() =>
        Assert.Equal(GoalCheck.Done("done"), LevelGoal.Combine([GoalCheck.Done("x"), GoalCheck.Done("y")], "done"));

    [Fact]
    public void NothingReady_WaitsForTheBoat()
    {
        GoalCheck boat = GoalCheck.Wait("boat", Now);
        Assert.Equal(boat, LevelGoal.Combine([GoalCheck.Blocked("a"), GoalCheck.Blocked("b", Now), boat], "done"));
    }

    [Fact]
    public void NothingReady_NamesEachReason()
    {
        GoalCheck[] checks = [GoalCheck.Blocked("a"), GoalCheck.Blocked("a"), GoalCheck.Blocked("b"), GoalCheck.Blocked("c"), GoalCheck.Blocked("d")];
        Assert.Equal(GoalCheck.Blocked("a b c"), LevelGoal.Combine(checks, "done"));
    }

    [Fact]
    public void FailingJob_RestsAnHour()
    {
        LevelGoal goal = new(null!, null!, null!);
        goal.Note(Job.CUL, ok: false, isStep: false, Now);
        Assert.Null(goal.RestsUntil(Job.CUL, Now));
        goal.Note(Job.CUL, ok: true, isStep: true, Now);
        goal.Note(Job.CUL, ok: false, isStep: false, Now);
        Assert.Equal(Now.AddHours(1), goal.RestsUntil(Job.CUL, Now));
        Assert.Null(goal.RestsUntil(Job.CUL, Now.AddHours(1)));
        Assert.Null(goal.RestsUntil(Job.WVR, Now));

        goal.Note(Job.CUL, ok: true, isStep: false, Now);
        Assert.Null(goal.RestsUntil(Job.CUL, Now));
    }
}
