using ECommons.ExcelServices;
using Questionable.Controller.Planning;
using Questionable.External;
using Questionable.Tests.Steps;
using Xunit;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Tests.Planning;

public sealed class GoalPluginsTests
{
    [Theory]
    [InlineData(Job.PLD, "AutoDuty")]
    [InlineData(Job.MIN, "GatherChill")]
    [InlineData(Job.FSH, "WahTools")]
    [InlineData(Job.CUL, "Artisan")]
    public void Leveling_DependsOnTheJob(Job job, string plugin)
    {
        Assert.Contains(plugin, GoalPlugins.For(new PlanGoal { Kind = EGoal.LevelJob, JobId = (uint)job }, Job.WHM));
        Assert.Contains(plugin, GoalPlugins.For(new PlanGoal { Kind = EGoal.LevelJob }, job));
    }

    [Fact]
    public void Professions_NeedAllTheirPlugins() =>
        Assert.Equal(["Artisan", "GatherChill", "Knightshopper", "WahTools"],
            GoalPlugins.For(new PlanGoal { Kind = EGoal.LevelJob, Jobs = EJobGroup.Professions }, Job.WHM).Order());

    [Fact]
    public void BusyPlugins_HaveTheSameNames()
    {
        using var operations = new ExternalOperationFixture();
        HashSet<string> used = [.. Enum.GetValues<EGoal>().SelectMany(x => GoalPlugins.For(new PlanGoal { Kind = x }, Job.CUL))];
        Assert.Contains(GoalPlugins.NameOf(operations.Provider<AutoDutyProvider>()), used);
        Assert.Contains(GoalPlugins.NameOf(operations.Provider<GatherChillProvider>()), used);
        Assert.Contains(GoalPlugins.NameOf(operations.Provider<KnightshopperProvider>()), used);
        Assert.Contains(GoalPlugins.NameOf(operations.Provider<FeeshProvider>()), used);
    }

    [Fact]
    public void OceanFishing_NeedsWahTools() =>
        Assert.Equal(["WahTools"], GoalPlugins.For(new PlanGoal { Kind = EGoal.OceanFishing }, Job.WHM));

    [Fact]
    public void SwitchedOffGoals_NeedNothing()
    {
        Questionable.Configuration configuration = new();
        configuration.Recovery.LogBackIn = false;
        configuration.Plan.DeliverGearBelow = 0;
        configuration.Plan.Goals.Add(new PlanGoal { Kind = EGoal.Buy, Enabled = false });
        Assert.Empty(GoalPlugins.For(configuration, Job.WHM));

        configuration.Plan.Goals[0].Enabled = true;
        configuration.Recovery.LogBackIn = true;
        Assert.Equal(["Knightshopper", "Lifestream"], GoalPlugins.For(configuration, Job.WHM).Order());

        configuration.Plan.SellJunkBelow = 20;
        Assert.Contains("JunkAway", GoalPlugins.For(configuration, Job.WHM));
    }

    // The setup can only offer plugins that it lists.
    [Fact]
    public void EveryPlugin_IsInTheSetup()
    {
        string setup = File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "../../../../Questionable/Windows/ConfigComponents/PluginConfigComponent.cs"));
        Job[] jobs = [Job.PLD, Job.MIN, Job.FSH, Job.CUL];
        foreach (string plugin in Enum.GetValues<EGoal>().SelectMany(x => jobs.SelectMany(y => GoalPlugins.For(new PlanGoal { Kind = x }, y))).Distinct())
            Assert.Contains($"\"{plugin}\",", setup, StringComparison.Ordinal);
    }
}
