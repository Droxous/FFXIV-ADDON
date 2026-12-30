using Questionable.Windows.ConfigComponents;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// What would stop a plan while nobody is there, to read before leaving it alone.
[RegisterSingleton]
internal sealed class NightCheck(
    Planner planner,
    PluginConfigComponent plugins,
    PluginAdvice advice,
    NavigationSwap navigation,
    GatherWalking gathering,
    IQuestGameState gameState,
    IClientState clientState,
    Configuration configuration)
{
    internal const int LowSlots = 15;
    internal const int LowGil = 20_000;
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(30);
    private DateTime _nextCheck;
    private List<string> _warnings = [];

    internal sealed record Facts(string MissingPlugins, bool KeepsRunning, bool SkipsQuests, bool LogsBackIn, bool NeedsDungeons,
        bool HasAutoDuty, int FreeSlots, bool DeliversGear, long Gil, IReadOnlyList<(string Goal, string Problem)> Blocked,
        IReadOnlyList<string> Advice);

    // Null: not logged in, so nothing can be told.
    public IReadOnlyList<string>? Warnings
    {
        get
        {
            if (!clientState.IsLoggedIn)
                return null;

            DateTime now = DateTime.Now;
            if (now >= _nextCheck)
            {
                _nextCheck = now + CheckEvery;
                _warnings = Find(Read());
            }

            return _warnings;
        }
    }

    public void Refresh() => _nextCheck = DateTime.MinValue;

    private Facts Read()
    {
        planner.Forget();
        List<PlanGoal> goals = [.. configuration.Plan.Goals.Where(x => x.Enabled)];
        return new(plugins.MissingRequiredPlugins(), configuration.Recovery.Enabled, configuration.Recovery.SkipFailingQuests,
            configuration.Recovery.LogBackIn,
            goals.Any(x => x.Kind is EGoal.Dungeon or EGoal.LevelJob or EGoal.Tomestones or EGoal.Story or EGoal.SideQuests
                or EGoal.WondrousTails or EGoal.HuntingLog or EGoal.Gear),
            AutoDutyIpc.LoadedPlugin != null && configuration.Duties.RunInstancedContentWithAutoDuty,
            Inventory.FreeSlots(), configuration.Plan.DeliverGearBelow > 0, gameState.Gil,
            [.. goals.Select(x => (Goal: GoalNames.Of(x), Check: planner.Check(x)))
                .Where(x => x.Check is { State: GoalCheck.EState.Blocked, IsWait: false }).Select(x => (x.Goal, x.Check.Note ?? _L("can't run now")))],
            [
                .. advice.Find().Select(x => x.Text),
                .. navigation.LacksOriginal && goals.Any(x => GoalPlugins.For(x, JobLeveling.CurrentJob).Contains("WahTools"))
                    ? [NavigationSwap.LacksOriginalText.Shown]
                    : Array.Empty<string>(),
                .. gathering.LacksPlugin && goals.Any(x => GoalPlugins.For(x, JobLeveling.CurrentJob).Contains("GatherChill"))
                    ? [GatherWalking.LacksPluginText.Shown]
                    : Array.Empty<string>(),
            ]);
    }

    internal static List<string> Find(Facts facts)
    {
        List<string> found = [];
        if (facts.MissingPlugins.Length > 0)
            found.Add(_LF("Nothing runs without these plugins: {0}", facts.MissingPlugins));
        found.AddRange(facts.Advice);
        if (facts.NeedsDungeons && !facts.HasAutoDuty)
            found.Add(_L("AutoDuty isn't loaded or is turned off in the settings, so dungeons, and quests with one, are left for you."));
        foreach ((string goal, string problem) in facts.Blocked)
            found.Add(_LF("{0}: {1}", goal, problem));
        if (!facts.KeepsRunning)
            found.Add(_L("'Carry on after a problem' is off on the Overnight page, so the first problem ends a goal."));
        else if (!facts.SkipsQuests)
            found.Add(_L("Skipping quests that keep failing is off on the Overnight page, so one bad quest can hold up the night."));
        if (!facts.LogsBackIn)
            found.Add(_L("After a lost connection the plan ends. 'Log in again and carry on' on the Overnight page changes that; it needs Lifestream."));
        if (facts.FreeSlots < LowSlots && !facts.DeliversGear)
            found.Add(_LF("Only {0} bag slots are free. Loot and rewards may not fit.", facts.FreeSlots));
        if (facts.Gil < LowGil)
            found.Add(_LF("You have {0:N0} gil. Teleports and repairs may use it up.", facts.Gil));
        return found;
    }
}
