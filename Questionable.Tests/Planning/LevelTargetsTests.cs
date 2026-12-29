// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Xunit;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Tests.Planning;

public sealed class LevelTargetsTests
{
    [Theory]
    [InlineData(0, 50)]
    [InlineData(49, 50)]
    [InlineData(50, 60)]
    [InlineData(52, 60)]
    [InlineData(99, 100)]
    [InlineData(100, 100)]
    public void Suggestion_IsNextExpansionEnd(int highest, int expected) => Assert.Equal(expected, LevelTargets.Suggest(highest));

    [Fact]
    public void OwnHighest_ComesFirst()
    {
        Assert.Equal([52, 50, 60, 70, 80, 90, 100], LevelTargets.Choices(52));
        Assert.Equal([60, 50, 70, 80, 90, 100], LevelTargets.Choices(60));
        Assert.Equal([50, 60, 70, 80, 90, 100], LevelTargets.Choices(0));
    }

    [Fact]
    public void Apply_ChangesOnlyLevelGoals()
    {
        List<PlanGoal> goals = [new() { Kind = EGoal.LevelJob }, new() { Kind = EGoal.Story }];
        LevelTargets.Apply(goals, 60);
        Assert.Equal([60, 100], goals.Select(x => x.Level));
    }

    [Fact]
    public void Explanations_NameNoFixedLevel() =>
        Assert.All(PlanTemplates.All, x => Assert.DoesNotContain("100", x.Explanation, StringComparison.Ordinal));
}
