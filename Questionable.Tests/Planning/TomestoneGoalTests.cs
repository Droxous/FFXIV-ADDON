// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class TomestoneGoalTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);

    [Fact]
    public void Decide_StopsAtEachLimit()
    {
        Assert.Equal(GoalCheck.EState.Ready, TomestoneGoal.Decide(0, 900, 0, null, Now).State);
        Assert.Equal(GoalCheck.EState.Done, TomestoneGoal.Decide(900, 900, 0, null, Now).State);
        Assert.Equal(GoalCheck.EState.Done, TomestoneGoal.Decide(0, 0, 0, null, Now).State);
        Assert.Equal(GoalCheck.EState.Blocked, TomestoneGoal.Decide(0, 900, 2000, null, Now).State);
        Assert.Equal(GoalCheck.EState.Blocked, TomestoneGoal.Decide(0, 900, 0, Now.AddHours(1), Now).State);
        Assert.Equal(GoalCheck.EState.Ready, TomestoneGoal.Decide(0, 900, 0, Now.AddHours(-1), Now).State);
    }

    [Fact]
    public void EmptyRuns_StopOnlyInARow()
    {
        TomestoneGoal goal = new(null!, null!, null!, null!);
        Assert.False(goal.NoteRun(ok: true, gained: false, Now));
        Assert.False(goal.NoteRun(ok: true, gained: true, Now));
        Assert.False(goal.NoteRun(ok: true, gained: false, Now));
        Assert.False(goal.NoteRun(ok: false, gained: false, Now));
        Assert.True(goal.NoteRun(ok: true, gained: false, Now));
    }

    [Fact]
    public void Templates_NameKnownPresets()
    {
        string source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "../../../../Questionable/Controller/PriorityPresets.cs"));
        foreach (string preset in PlanTemplates.All.SelectMany(x => x.Goals()).Where(x => x.Kind == EGoal.SideQuests)
                     .Select(x => x.Preset[Questionable.Controller.PriorityPresets.BuiltInPrefix.Length..]))
            Assert.True(preset.StartsWith("AetherCurrents", StringComparison.Ordinal) || source.Contains($"\"{preset}\"", StringComparison.Ordinal), preset);
    }
}
