using ECommons.ExcelServices;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Brings a job to an item level, with what takes the least time first.
[RegisterSingleton<IGoalRunner, GearGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class GearGoal(
    StoryCatchUp storyCatchUp,
    JobLeveling leveling,
    JobStart jobStart,
    GearShop gearShop,
    GearCraft gearCraft,
    ClassJobUtils classJobUtils,
    DutyCounter duties,
    Configuration configuration) : IGoalRunner
{
    private const int MaxRunsWithoutGain = 5;
    private const int MaxFails = 2;
    // Tomestones and levels may bring something new until then.
    private static readonly TimeSpan LookAgain = TimeSpan.FromHours(12);

    private readonly Dictionary<Job, Search> _searches = [];

    // What was tried since the item level last went up.
    internal sealed class Search
    {
        public int ItemLevel { get; private set; }
        public bool IsWorn { get; set; }
        public int Runs { get; set; }
        public int Fails { get; set; }
        public DateTime? EndedAt { get; set; }

        public bool CanRun => Runs < MaxRunsWithoutGain && Fails < MaxFails;

        public void Note(int itemLevel)
        {
            if (itemLevel <= ItemLevel)
                return;

            (ItemLevel, IsWorn, Runs, Fails, EndedAt) = (itemLevel, false, 0, 0, null);
        }
    }

    public EGoal Kind => EGoal.Gear;

    public void Begin() => _searches.Clear();

    public GoalCheck Check(PlanGoal goal)
    {
        Job job = leveling.FighterFor(goal);
        if (CombatController.CantFight(job))
            return GoalCheck.Blocked(_LF("{0} can't get gear here.", job));
        if (ItemLevelOf(job) is not { } itemLevel)
            return GoalCheck.Blocked(_LF("No gearset found for {0}", job));

        Search search = SearchOf(job, itemLevel);
        return Decide(goal.ItemLevel, itemLevel, search.EndedAt + LookAgain is { } until && until > DateTime.Now ? until : null);
    }

    // SearchedUntil: nothing better was found, and that long nothing new is expected.
    internal static GoalCheck Decide(int wanted, int itemLevel, DateTime? searchedUntil) =>
        wanted > 0 && itemLevel >= wanted ? GoalCheck.Done(_LF("Item level {0}", itemLevel))
        : searchedUntil is not { } until ? GoalCheck.Ready
        : wanted == 0 ? GoalCheck.Done(_LF("Item level {0}, nothing better found", itemLevel), until)
        : GoalCheck.Blocked(_LF("Nothing found that brings more than item level {0}.", itemLevel), until);

    public IEnumerable<uint> NextZones(PlanGoal goal) =>
        leveling.FighterFor(goal) is var job && job == JobLeveling.CurrentJob && FindDungeon(job) is { } dungeon ? [dungeon.TerritoryId] : [];

    public GoalOutlook? Look(PlanGoal goal) =>
        ItemLevelOf(leveling.FighterFor(goal)) is { } itemLevel ? new(_LF("Item level {0} now", itemLevel)) : null;

    public GoalRound? CreateRound(PlanGoal goal)
    {
        Job job = leveling.FighterFor(goal);
        if (job != JobLeveling.CurrentJob)
            return JobLeveling.SwitchRound(job);
        if (ItemLevelOf(job) is not { } itemLevel)
            return null;

        Search search = SearchOf(job, itemLevel);
        if (!search.IsWorn)
        {
            search.IsWorn = true;
            return Step(_L("Putting on the best gear"), [new EquipRecommended.EquipTask(), new WaitAtEnd.WaitDelay()]);
        }

        if (storyCatchUp.Coffers() is { Count: > 0 } coffers)
            return Step(_L("Opening gear coffers"), coffers);
        if (jobStart.CreateOwnQuest(job) is { } quest)
            return quest;
        // A shop takes minutes, a dungeon half an hour.
        if (gearShop.Buys(urgent: true, saves: true) is { Count: > 0 } buys)
            return Step(_L("Buying better gear"), buys);
        if (gearShop.TomestoneBuys() is { Count: > 0 } trades)
            return Step(_L("Buying better gear"), trades);
        if (gearCraft.CreateRound() is { } craft)
            // Afterwards it has to be put on.
            return craft with { Ended = _ => search.IsWorn = false };
        if (search.CanRun && FindDungeon(job) is { } dungeon)
            return new(dungeon.Name)
            {
                Tasks = [new Duty.StartAutoDutyTask(dungeon.Id, Duty.Mode.Support), new EquipRecommended.EquipTask(), new WaitAtEnd.WaitDelay()],
                Count = () => 1,
                Proof = duties.Proof(),
                Ended = ok =>
                {
                    if (ok)
                        search.Runs++;
                    else
                        search.Fails++;
                },
            };

        search.EndedAt = DateTime.Now;
        return Step(_L("Looking for better gear"), [new WaitAtEnd.WaitDelay()]);
    }

    private static GoalRound Step(string label, IReadOnlyList<ITask> tasks) => new(label) { Tasks = tasks, IsStep = true };

    private Search SearchOf(Job job, int itemLevel)
    {
        if (!_searches.TryGetValue(job, out Search? search))
            _searches[job] = search = new();
        search.Note(itemLevel);
        return search;
    }

    // What is worn is only known for the current job. The others have it in their gearset.
    private int? ItemLevelOf(Job job) => job == JobLeveling.CurrentJob && storyCatchUp.ItemLevel() is { } worn
        ? worn
        : classJobUtils.GetJobGearSets(combatOnly: true).Where(x => x.ClassJob == job).Select(x => (int?)x.ItemLevel).Max();

    private TerritoryData.CfcData? FindDungeon(Job job) => JobLeveling.IsLimited(job) || !configuration.Duties.RunInstancedContentWithAutoDuty
        ? null
        : storyCatchUp.FindDungeon(JobLeveling.LevelOf(job), configuration.Duties.BlacklistedDutyCfcIds.Contains);
}
