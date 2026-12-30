using ECommons.ExcelServices;
using Questionable.Controller;
using Questionable.Controller.Planning;
using Questionable.Model.Questing;
using Xunit;
using Candidate = Questionable.Controller.Planning.SideQuestGoal.Candidate;

namespace Questionable.Tests.Planning;

public sealed class SideQuestGoalTests
{
    private static readonly QuestId First = new(1);
    private static readonly QuestId Second = new(2);
    private static readonly QuestId Third = new(3);

    [Fact]
    public void Pick_StartedQuestGoesFirst()
    {
        Candidate[] quests = [new(First, false, 130), new(Second, true, 200), new(Third, false, 130)];
        Assert.Equal(Second, SideQuestGoal.Pick(quests, 130)?.Id);
    }

    [Fact]
    public void Pick_PrefersThisZoneThenOrder()
    {
        Candidate[] quests = [new(First, false, 200), new(Second, false, 130), new(Third, false, 130)];
        Assert.Equal(Second, SideQuestGoal.Pick(quests, 130)?.Id);
        Assert.Equal(First, SideQuestGoal.Pick(quests[..2], 999)?.Id);
        Assert.Null(SideQuestGoal.Pick([], 130));
    }

    [Fact]
    public void Pick_GoesWhereMostQuestsStart()
    {
        Candidate[] quests = [new(First, false, 200), new(Second, false, 130), new(Third, false, 130)];
        Assert.Equal(Second, SideQuestGoal.Pick(quests, 999)?.Id);
    }

    [Fact]
    public void Pick_TakesTheNearestWithoutASwitch()
    {
        Candidate[] quests =
        [
            new(First, false, 130, Switches: true, new(1, 0, 0)), new(Second, false, 130, Position: new(50, 0, 0)), new(Third, false, 130, Position: new(20, 0, 0)),
        ];
        Assert.Equal(Third, SideQuestGoal.Pick(quests, 130, new(0, 0, 0))?.Id);
        Assert.Equal(First, SideQuestGoal.Pick(quests[..1], 130, new(0, 0, 0))?.Id);
    }

    [Fact]
    public void FailedQuest_WaitsLongerEachTime()
    {
        SideQuestGoal goal = new(null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);
        DateTime now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);
        goal.NoteEnd(First, ok: false, now);
        Assert.True(goal.IsWaiting(First, now.AddMinutes(10)));
        Assert.False(goal.IsWaiting(First, now.AddMinutes(30)));
        Assert.False(goal.IsWaiting(Second, now));

        Assert.Equal(now.AddMinutes(20), goal.NextRetry([First, Second], now));
        Assert.Null(goal.NextRetry([Second], now));

        goal.NoteEnd(First, ok: false, now);
        Assert.True(goal.IsWaiting(First, now.AddMinutes(30)));
        goal.NoteEnd(First, ok: true, now);
        Assert.False(goal.IsWaiting(First, now));

        goal.NoteEnd(First, ok: false, now);
        goal.Begin();
        Assert.False(goal.IsWaiting(First, now));
    }

    [Fact]
    public void FirstJobQuest_NeedsItsWeapon()
    {
        QuestStep[] steps =
        [
            new() { InteractionType = EInteractionType.EquipItem, ItemId = 1601 },
            new() { InteractionType = EInteractionType.CreateGearset },
            new() { InteractionType = EInteractionType.AcceptQuest },
        ];
        Assert.True(SideQuestGoal.StartsJob(steps, x => x == 1601));
        Assert.False(SideQuestGoal.StartsJob(steps, _ => false));
        Assert.False(SideQuestGoal.StartsJob(steps[2..], _ => true));
        Assert.False(SideQuestGoal.StartsJob(null, _ => true));
    }

    [Fact]
    public void Job_FitsQuestAndPrefersFighter()
    {
        (Job, int)[] gearsets = [(Job.CRP, 100), (Job.PLD, 60), (Job.WHM, 90)];
        Assert.Equal(Job.PLD, SideQuestGoal.PickJob([Job.PLD, Job.WHM], 50, Job.PLD, 60, gearsets));
        Assert.Equal(Job.WHM, SideQuestGoal.PickJob([], 50, Job.CRP, 100, gearsets));
        Assert.Equal(Job.WHM, SideQuestGoal.PickJob([], 80, Job.PLD, 60, gearsets));
        Assert.Equal(Job.CRP, SideQuestGoal.PickJob([Job.CRP], 50, Job.WHM, 90, gearsets));
        Assert.Null(SideQuestGoal.PickJob([Job.BLM], 50, Job.WHM, 90, gearsets));
        Assert.Equal(Job.PLD, SideQuestGoal.PickJob([], 50, Job.FSH, 20, [(Job.BLU, 80), (Job.PLD, 60), (Job.FSH, 20)]));
        Assert.Null(SideQuestGoal.PickJob([], 101, Job.WHM, 90, gearsets));
    }

    [Theory]
    [InlineData(QuestController.FinishedReason, "Level stop condition reached [50]", true)]
    [InlineData(QuestController.FinishedReason, QuestController.NoQuestReason, false)]
    [InlineData(QuestController.FinishedReason, QuestController.GroupDutyReason, false)]
    [InlineData("Step", "Task failed to update", false)]
    [InlineData(null, null, false)]
    public void StopCondition_IsNoFailure(string? kind, string? reason, bool expected) =>
        Assert.Equal(expected, Planner.IsStopCondition(kind, reason));
}
