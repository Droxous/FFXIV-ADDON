// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;

namespace Questionable.Controller.Planning;

// Levels a job in the best dungeon it can run with NPCs, and in FATEs when there is none. Gatherers gather, crafters craft.
[RegisterSingleton]
internal sealed class JobLeveling(
    StoryCatchUp storyCatchUp,
    ClassJobUtils classJobUtils,
    FateHunt fates,
    GatheringData gatheringData,
    GatherChillIpc gatherChill,
    ArtisanIpc artisan,
    CraftPick craftPick,
    ZoneEntry zoneEntry,
    DutyCounter duties,
    IDataManager dataManager,
    Configuration configuration,
    ILogger<JobLeveling> logger)
{
    internal enum EWay
    {
        None,
        Dungeon,
        Fates,
        Gather,
        Craft,
    }

    // Below this a dungeon gives next to nothing.
    internal const int WorthwhileGap = 9;
    private const int MaxTries = 2;
    private static readonly TimeSpan AvoidFor = TimeSpan.FromHours(2);
    private readonly Dictionary<(EWay Way, uint Id), (int Fails, DateTime At)> _failed = [];

    internal static EWay Choose(int level, int? dungeonLevel, bool canDoFates) =>
        dungeonLevel is { } dungeon && (level - dungeon <= WorthwhileGap || !canDoFates) ? EWay.Dungeon
        : canDoFates ? EWay.Fates
        : EWay.None;

    // Duty Support doesn't let them in.
    internal static bool IsLimited(Job job) => job is Job.BLU or Job.BST;

    // "Current job" in a goal means the one at the start, not what another goal switched to.
    public Job? StartJob { get; private set; }

    public void Begin()
    {
        StartJob = CurrentJob;
        craftPick.Begin();
    }

    // The job a goal fights with. An earlier goal may have left the player on a crafter.
    public Job FighterFor(Configuration.PlanGoal goal)
    {
        if (goal.JobId != 0)
            return (Job)goal.JobId;

        Job start = StartJob ?? CurrentJob;
        return !CombatController.CantFight(start) ? start
            : !CombatController.CantFight(CurrentJob) ? CurrentJob
            : classJobUtils.StoryJobToSwitchTo() ?? start;
    }

    public static unsafe Job CurrentJob => (Job)PlayerState.Instance()->CurrentClassJobId;

    public static unsafe int LevelOf(Job job) => PlayerState.Instance()->GetClassJobLevel((int)job, shouldGetSynced: false);

    public static unsafe int MaxLevel => PlayerState.Instance()->MaxLevel;

    public GoalCheck Check(Job wanted, int target)
    {
        Job job = wanted == Job.ADV ? StartJob ?? CurrentJob : wanted;
        bool gathers = IsGatherer(job);
        bool crafts = job.IsCrafter();
        if (CombatController.CantFight(job) && !gathers && !crafts)
            return GoalCheck.Blocked(_LF("{0} can't be leveled here.", job));
        if (crafts && CraftGoal.CheckArtisan(artisan) is { } blocked)
            return blocked;
        if (gathers && !gatherChill.IsAvailable())
            return GoalCheck.Blocked(_L("Gathering needs the Gather & Chill plugin."));
        if (gathers && Inventory.FreeSlots() < GatherGoal.KeepFree)
            return GoalCheck.Blocked(_L("Your inventory is nearly full."));

        int level = LevelOf(job);
        if (level == 0)
            return GoalCheck.Blocked(_LF("{0} isn't unlocked yet.", job));
        if (level >= Math.Min(target, MaxLevel))
            return GoalCheck.Done(_LF("{0} is level {1}", job, level));
        return job == CurrentJob || classJobUtils.GetJobGearSets(combatOnly: !gathers && !crafts).Any(x => x.ClassJob == job)
            ? GoalCheck.Ready
            : GoalCheck.Blocked(_LF("No gearset found for {0}", job));
    }

    public static GoalRound SwitchRound(Job job) => new(_LF("Switching to {0}", job))
    {
        Tasks = [new SwitchClassJob.Task(job), new EquipRecommended.EquipTask(), new WaitAtEnd.WaitDelay()],
        IsStep = true,
        Proof = GoalRound.Need(() => CurrentJob == job, _L("the job didn't change")),
    };

    public GoalRound? CreateRound(Job wanted)
    {
        Job job = wanted == Job.ADV ? StartJob ?? CurrentJob : wanted;
        // The dungeon depends on the job's gear, so it's picked after the switch.
        if (job != CurrentJob)
            return SwitchRound(job);

        int level = LevelOf(job);
        if (IsGatherer(job))
            return CreateGathering(job, level);
        if (job.IsCrafter())
            return CreateCrafting(job, level);

        TerritoryData.CfcData? dungeon = IsLimited(job) || !configuration.Duties.RunInstancedContentWithAutoDuty
            ? null
            : storyCatchUp.FindDungeon(level, x => configuration.Duties.BlacklistedDutyCfcIds.Contains(x) || ShouldAvoid((EWay.Dungeon, x)));
        switch (Choose(level, dungeon?.RequiredLevel, configuration.Plan.LevelInFates && fates.CanRun(level, 0)))
        {
            case EWay.Dungeon when dungeon != null:
                return new(dungeon.Name)
                {
                    Tasks =
                    [
                        new Duty.StartAutoDutyTask(dungeon.Id, Duty.Mode.Support),
                        new EquipRecommended.EquipTask(),
                    ],
                    Proof = duties.Proof(),
                    Ended = ok => Remember((EWay.Dungeon, dungeon.Id), dungeon.Name, ok),
                };

            case EWay.Fates:
                return fates.CreateRound(level, 0);

            default:
                logger.LogInformation("Nothing to level in at level {Level}", level);
                return null;
        }
    }

    internal static bool IsGatherer(Job job) => job is Job.MIN or Job.BTN;

    // The highest item the job can gather gives the most.
    private GoalRound? CreateGathering(Job job, int level)
    {
        GatheringData.Spot? spot = gatheringData.SpotsFor(job, level)
            .FirstOrDefault(x => zoneEntry.CanEnter(x.TerritoryId) && !ShouldAvoid((EWay.Gather, x.ItemId)) && gatherChill.CanGather(x.ItemId));
        if (spot == null)
            return null;

        string name = dataManager.ItemName(spot.ItemId);
        GoalRound round = GatherGoal.CreateRound(spot.ItemId, Inventory.Count(spot.ItemId) + GatherGoal.Batch, name);
        return round with
        {
            Tasks = [new EquipRecommended.EquipTask(), .. round.Tasks],
            Ended = ok => Remember((EWay.Gather, spot.ItemId), name, ok),
        };
    }

    private GoalRound? CreateCrafting(Job job, int level)
    {
        if (craftPick.For(job, level).FirstOrDefault(x => !ShouldAvoid((EWay.Craft, x.ItemId))) is not { } item)
            return null;

        int have = Inventory.Count(item.ItemId);
        int until = have + CraftPick.Runs * item.Yield;
        return new(_LF("Crafting {0}", item.Name))
        {
            Tasks = [new EquipRecommended.EquipTask(), .. CraftOrder.Tasks(job, item.ItemId, until, item.Name, switchJob: false)],
            Proof = GoalRound.Gained(item.ItemId, have),
            Ended = ok => Remember((EWay.Craft, item.ItemId), item.Name, ok),
        };
    }

    private bool ShouldAvoid((EWay, uint) key) =>
        _failed.TryGetValue(key, out var failed) && failed.Fails >= MaxTries && DateTime.Now - failed.At < AvoidFor;

    private void Remember((EWay, uint) key, string name, bool ok)
    {
        if (ok)
        {
            _failed.Remove(key);
            return;
        }

        int fails = _failed.GetValueOrDefault(key).Fails + 1;
        _failed[key] = (fails, DateTime.Now);
        if (fails == MaxTries)
            logger.LogWarning("'{Name}' failed {Fails} times, leveling elsewhere for a while", name, fails);
    }
}
