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
        for (int i = 1; i < LevelGoal.MaxTries; i++)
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

    [Fact]
    public void RestedJob_GetsAllTriesAgain()
    {
        LevelGoal goal = new(null!, null!, null!);
        for (int i = 0; i < LevelGoal.MaxTries; i++)
            goal.Note(Job.CUL, ok: false, isStep: false, Now);

        DateTime later = Now.AddHours(1);
        for (int i = 1; i < LevelGoal.MaxTries; i++)
            goal.Note(Job.CUL, ok: false, isStep: false, later);
        Assert.Null(goal.RestsUntil(Job.CUL, later));
        goal.Note(Job.CUL, ok: false, isStep: false, later);
        Assert.Equal(later.AddHours(1), goal.RestsUntil(Job.CUL, later));
    }

    [Fact]
    public void RestBeforeTheBoat_EndsTheWait()
    {
        GoalCheck check = LevelGoal.Combine([GoalCheck.Blocked("a"), GoalCheck.Wait("boat", Now.AddHours(2)), GoalCheck.Blocked("b", Now.AddMinutes(5))], "done");
        Assert.Equal(GoalCheck.Wait("boat", Now.AddMinutes(5)), check);
    }

    [Fact]
    public void FullBags_KeepTheGroupSoon() =>
        Assert.True(LevelGoal.Combine([GoalCheck.Blocked("a"), GoalCheck.FullBags], "done").IsSoon(Now));
}
