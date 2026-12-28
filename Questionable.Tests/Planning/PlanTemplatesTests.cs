// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller;
using Questionable.Controller.Planning;
using Questionable.Model;
using Xunit;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Tests.Planning;

public sealed class PlanTemplatesTests
{
    [Fact]
    public void Everything_GoesExpansionByExpansion()
    {
        List<PlanGoal> goals = PlanTemplates.All.Single(x => x.Name == "Unlock everything").Goals();
        Assert.Equal(EGoal.HuntingLog, goals[^1].Kind);
        int[] order = [.. goals.SkipLast(1).Select(x => x.Expansion)];
        Assert.Equal(order.Order(), order);
        Assert.Equal([1, 2, 3, 4, 5, 6], order.Distinct());
    }

    [Fact]
    public void OneExpansion_HasOnlyItsGoals()
    {
        List<PlanGoal> goals = PlanTemplates.Unlocks(EExpansionVersion.Heavensward);
        Assert.All(goals, x => Assert.Equal(2, x.Expansion));
        Assert.Contains(goals, x => x.Preset == PriorityPresets.BuiltInPrefix + "AetherCurrents1");
        Assert.Contains(goals, x => x.Kind == EGoal.Aetherytes);
        Assert.DoesNotContain(PlanTemplates.Unlocks(EExpansionVersion.ARealmReborn), x => x.Preset.Contains("AetherCurrents", StringComparison.Ordinal));
    }

    [Fact]
    public void EverySection_HasPlans()
    {
        Assert.All(Enum.GetValues<PlanTemplates.ESection>(), x => Assert.NotEmpty(PlanTemplates.In(x)));
        Assert.All(PlanTemplates.All, x => Assert.NotEmpty(x.Goals()));
        Assert.Distinct(PlanTemplates.All.Select(x => (x.Section, x.Name)));
    }

    [Fact]
    public void Goals_AreNewEachTime()
    {
        PlanTemplates.Template template = PlanTemplates.All.Single(x => x.Name == "Scrips");
        Assert.NotSame(template.Goals()[0], template.Goals()[0]);
    }

    [Theory]
    [InlineData(0, EExpansionVersion.Dawntrail, true)]
    [InlineData(1, EExpansionVersion.ARealmReborn, true)]
    [InlineData(1, EExpansionVersion.Heavensward, false)]
    [InlineData(6, EExpansionVersion.Dawntrail, true)]
    public void Expansion_LimitsGoal(int setting, EExpansionVersion expansion, bool fits) =>
        Assert.Equal(fits, GoalExpansion.Fits(new() { Expansion = setting }, expansion));
}
