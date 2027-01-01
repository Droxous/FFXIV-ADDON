using ECommons.ExcelServices;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// The plugins a goal uses besides the required ones, by internal name.
internal static class GoalPlugins
{
    private const string Artisan = "Artisan";
    private const string AutoDuty = "AutoDuty";
    private const string AutoRetainer = "AutoRetainer";
    private const string GatherChill = "GatherChill";
    private const string Knightshopper = "Knightshopper";
    private const string Lifestream = "Lifestream";
    private const string Satisfy = "vsatisfy";
    private const string WahTools = "WahTools";

    // The name used here for one that can be busy.
    internal static string NameOf(IOperationProvider provider) => provider switch
    {
        GatherChillProvider => GatherChill,
        FeeshProvider => WahTools,
        _ => provider.Name,
    };

    internal static IReadOnlyList<string> For(PlanGoal goal, Job currentJob)
    {
        Job job = goal.JobId == 0 ? currentJob : (Job)goal.JobId;
        return goal.Kind switch
        {
            EGoal.LevelJob when goal.Jobs != EJobGroup.None => [.. JobGroups.Of(goal.Jobs).SelectMany(ForJob).Distinct()],
            EGoal.LevelJob or EGoal.Collectables => ForJob(job),
            // Gathering levequests are done without one.
            EGoal.Leves => IsCrafter(job) || job == Job.FSH ? ForJob(job) : [],
            EGoal.Story or EGoal.SideQuests or EGoal.Dungeon or EGoal.Tomestones or EGoal.HuntingLog or EGoal.WondrousTails => [AutoDuty],
            EGoal.Deliveries => [Satisfy],
            EGoal.Gather or EGoal.Treasure => [GatherChill],
            EGoal.Craft => [Artisan, GatherChill, Knightshopper],
            EGoal.Fish or EGoal.OceanFishing => [WahTools],
            EGoal.Buy => [Knightshopper],
            EGoal.Gear => [AutoDuty, Knightshopper],
            EGoal.Supply => [Artisan, GatherChill, WahTools, Knightshopper],
            _ => [],
        };
    }

    internal static HashSet<string> For(Configuration configuration, Job currentJob)
    {
        HashSet<string> needed = [.. configuration.Plan.Goals.Where(x => x.Enabled).SelectMany(x => For(x, currentJob))];
        if (configuration.Plan.DeliverGearBelow > 0)
            needed.Add(AutoRetainer);
        if (configuration.Plan.SellJunkBelow > 0)
            needed.Add(JunkAwayAccess.PluginName);
        if (configuration.Recovery.LogBackIn)
            needed.Add(Lifestream);
        return needed;
    }

    private static bool IsCrafter(Job job) => job is >= Job.CRP and <= Job.CUL;

    private static string[] ForJob(Job job) =>
        IsCrafter(job) ? [Artisan, GatherChill, Knightshopper]
        : job == Job.FSH ? [WahTools]
        : JobLeveling.IsGatherer(job) ? [GatherChill]
        : [AutoDuty];
}
