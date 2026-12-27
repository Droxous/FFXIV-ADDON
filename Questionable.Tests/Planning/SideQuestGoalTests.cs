// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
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
        Assert.Equal(First, SideQuestGoal.Pick(quests, 999)?.Id);
        Assert.Null(SideQuestGoal.Pick([], 130));
    }

    [Fact]
    public void FailedQuest_WaitsLongerEachTime()
    {
        SideQuestGoal goal = new(null!, null!, null!, null!, null!, null!, null!, null!, null!);
        DateTime now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);
        goal.NoteEnd(First, ok: false, now);
        Assert.True(goal.IsWaiting(First, now.AddMinutes(10)));
        Assert.False(goal.IsWaiting(First, now.AddMinutes(30)));
        Assert.False(goal.IsWaiting(Second, now));

        goal.NoteEnd(First, ok: false, now);
        Assert.True(goal.IsWaiting(First, now.AddMinutes(30)));
        goal.NoteEnd(First, ok: true, now);
        Assert.False(goal.IsWaiting(First, now));
    }
}
