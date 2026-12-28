// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Movement;
using Questionable.Controller.Steps.Shared;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Treasure maps for one player: the ones in the bags, and the one that can be gathered every 18 hours.
[RegisterSingleton<IGoalRunner, TreasureGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class TreasureGoal(
    TreasureMaps maps,
    JobLeveling jobLeveling,
    ClassJobUtils classJobUtils,
    GatherChillIpc gatherChill,
    ZoneEntry zoneEntry,
    ILogger<TreasureGoal> logger) : IGoalRunner
{
    private const int MaxTries = 2;
    private const float DigRange = 5;
    private static readonly TimeSpan GatherLimit = TimeSpan.FromMinutes(45);
    private static readonly TimeSpan GatherAgain = TimeSpan.FromHours(2);

    private (TreasureMaps.Spot? Spot, int Fails) _failed;
    private DateTime _noMapUntil;

    public EGoal Kind => EGoal.Treasure;

    public void Begin() => (_failed, _noMapUntil) = (default, default);

    private Job FighterOf(PlanGoal goal) => goal.JobId == 0 ? jobLeveling.StartJob ?? JobLeveling.CurrentJob : (Job)goal.JobId;

    public GoalCheck Check(PlanGoal goal)
    {
        Job job = FighterOf(goal);
        if (CombatController.CantFight(job))
            return GoalCheck.Blocked(_L("Pick a job that fights. Coffers are guarded."));
        if (job != JobLeveling.CurrentJob && classJobUtils.GetJobGearSets().All(x => x.ClassJob != job))
            return GoalCheck.Blocked(_LF("No gearset found for {0}", job));
        if (Inventory.FreeSlots() < GatherGoal.KeepFree)
            return GoalCheck.Blocked(_L("Your inventory is nearly full."));

        int level = JobLeveling.LevelOf(job);
        if (maps.Open is { } spot)
            return spot.ForGroups ? GoalCheck.Blocked(_LF("Your open map, {0}, is for a group.", spot.Name))
                : spot.Level > level ? GoalCheck.Blocked(_LF("Your open map, {0}, is for level {1}.", spot.Name, spot.Level))
                : !zoneEntry.CanEnter(spot.TerritoryId) ? GoalCheck.Blocked(_LF("Your open map leads to {0}, and you have no aetheryte there.", TerritoryData.GetNameAndId(spot.TerritoryId)))
                : Fails(spot) >= MaxTries ? GoalCheck.Blocked(_LF("The treasure of your open map, {0}, couldn't be reached or opened.", spot.Name))
                : GoalCheck.Ready;

        if (Held(goal, level) != null)
            return GoalCheck.Ready;
        if (ToGather(goal, level) == null)
            return GoalCheck.Done(_L("No map in your bags that you can do alone, and none you can gather"), DateTime.Now + GatherAgain);

        DateTime next = TreasureMaps.NextGathering > _noMapUntil ? TreasureMaps.NextGathering : _noMapUntil;
        return next > DateTime.Now ? GoalCheck.Done(_L("The next map can be gathered later"), next.AddMinutes(1)) : GoalCheck.Ready;
    }

    public IEnumerable<uint> NextZones(PlanGoal goal) => maps.Open is { } spot ? [spot.TerritoryId] : [];

    public GoalRound? CreateRound(PlanGoal goal)
    {
        Job job = FighterOf(goal);
        int level = JobLeveling.LevelOf(job);
        if (maps.Open == null && Held(goal, level) is { } held)
            return new(_LF("Deciphering {0}", held.Name)) { Tasks = [new MapDecipher.Task(held)], IsStep = true };

        if (maps.Open is { } spot)
        {
            List<ITask> tasks = job == JobLeveling.CurrentJob ? []
                : [new SwitchClassJob.Task(job), new EquipRecommended.EquipTask(), new WaitAtEnd.WaitDelay()];
            return new(_LF("Digging with {0}", spot.Name))
            {
                Tasks = [.. tasks, new Travel.Task(spot.TerritoryId, spot.Position, null, DigRange), new TreasureDig.Task(spot)],
                Proof = GoalRound.Need(() => maps.Open == null, _L("the map is still open, so its treasure wasn't found")),
                Count = () => maps.Open == null ? 1 : 0,
                Ended = ok =>
                {
                    if (ok)
                        return;
                    _failed = (spot, Fails(spot) + 1);
                    logger.LogWarning("The treasure at {Spot} failed {Fails} times", spot, _failed.Fails);
                },
            };
        }

        if (ToGather(goal, level) is not { } map)
            return null;

        return GatherGoal.CreateRound(map.ItemId, 1, map.Name) with
        {
            Limit = GatherLimit,
            Count = () => 0,
            Ended = _ =>
            {
                if (Inventory.Count(map.ItemId) == 0)
                    _noMapUntil = DateTime.Now + GatherAgain;
            },
        };
    }

    private int Fails(TreasureMaps.Spot spot) => _failed.Spot == spot ? _failed.Fails : 0;

    private TreasureMaps.Map? Held(PlanGoal goal, int level) =>
        TreasureMaps.Best(maps.Solo.Where(x => Inventory.Count(x.ItemId) > 0), goal.ItemId, level, int.MaxValue);

    private TreasureMaps.Map? ToGather(PlanGoal goal, int level)
    {
        if (!gatherChill.IsAvailable())
            return null;

        int gatherer = classJobUtils.GetJobGearSets(combatOnly: false).Where(x => JobLeveling.IsGatherer(x.ClassJob))
            .Select(x => (int)x.Level).DefaultIfEmpty(0).Max();
        return TreasureMaps.Best(maps.Solo.Where(x => gatherChill.CanGather(x.ItemId)), goal.ItemId, level, gatherer);
    }
}
