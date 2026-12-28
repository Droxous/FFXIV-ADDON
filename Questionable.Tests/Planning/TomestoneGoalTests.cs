// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class TomestoneGoalTests
{
    [Fact]
    public void Decide_StopsAtEachLimit()
    {
        Assert.Equal(GoalCheck.EState.Ready, TomestoneGoal.Decide(0, 900, 0, hasDungeon: true).State);
        Assert.Equal(GoalCheck.EState.Done, TomestoneGoal.Decide(900, 900, 0, hasDungeon: true).State);
        Assert.Equal(GoalCheck.EState.Done, TomestoneGoal.Decide(0, 0, 0, hasDungeon: true).State);
        Assert.Equal(GoalCheck.EState.Blocked, TomestoneGoal.Decide(0, 900, 2000, hasDungeon: true).State);
        Assert.Equal(GoalCheck.EState.Blocked, TomestoneGoal.Decide(0, 900, 0, hasDungeon: false).State);
    }

    [Fact]
    public void Templates_NameKnownPresets()
    {
        string source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "../../../../Questionable/Controller/PriorityPresets.cs"));
        foreach (string preset in PlanTemplates.All.SelectMany(x => x.Goals()).Where(x => x.Kind == EGoal.SideQuests && x.Preset.Length > 0)
                     .Select(x => x.Preset[Questionable.Controller.PriorityPresets.BuiltInPrefix.Length..]))
            Assert.True(preset.StartsWith("AetherCurrents", StringComparison.Ordinal) || source.Contains($"\"{preset}\"", StringComparison.Ordinal), preset);
    }
}
