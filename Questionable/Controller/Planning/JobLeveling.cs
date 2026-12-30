using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;

namespace Questionable.Controller.Planning;

// Levels a job in the best dungeon it can run with NPCs, and in FATEs when there is none. Gatherers gather, crafters craft, and Fisher takes the boat.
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
    OceanBoat boat,
    WorkTimes times,
    IDataManager dataManager,
    Configuration configuration,
    RunLog runLog,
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
    // Up to here a dungeon is new enough not to try anything else.
    internal const int FreshGap = 2;
    private const int MaxTries = 2;
    private static readonly TimeSpan AvoidFor = TimeSpan.FromHours(2);
    private readonly Dictionary<(EWay Way, uint Id), (int Fails, DateTime At)> _failed = [];

    private readonly XpRates _rates = new();
    private EWay _told;

    // Between a fresh dungeon and one that is too old, it does both for a bit and stays with the one that brings more.
    internal static EWay Faster(int level, int? dungeonLevel, bool canDoFates, double? dungeonRate, double? fateRate)
    {
        EWay usual = Choose(level, dungeonLevel, canDoFates);
        if (usual != EWay.Dungeon || !canDoFates || level - dungeonLevel <= FreshGap || dungeonRate == null)
            return usual;
        return fateRate == null || fateRate > dungeonRate ? EWay.Fates : EWay.Dungeon;
    }

    internal static EWay Choose(int level, int? dungeonLevel, bool canDoFates) =>
        dungeonLevel is { } dungeon && (level - dungeon <= WorthwhileGap || !canDoFates) ? EWay.Dungeon
        : canDoFates ? EWay.Fates
        : EWay.None;

    // Duty Support doesn't let them in.
    internal static bool IsLimited(Job job) => job is Job.BLU or Job.BST;

    // "Current job" in a goal means the one at the start, not what another goal switched to.
    public Job? StartJob { get; private set; }

    // StartedOn: a plan that goes on keeps the job it began with.
    public void Begin(Job? startedOn = null)
    {
        StartJob = startedOn is null or Job.ADV ? CurrentJob : startedOn;
        _told = EWay.None;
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

    public Job JobFor(Job wanted) => wanted == Job.ADV ? StartJob ?? CurrentJob : wanted;

    // What it can't be leveled without, whether it's unlocked or not.
    public GoalCheck? Lacks(Job job)
    {
        bool gathers = IsGatherer(job);
        bool crafts = job.IsCrafter();
        bool fishes = job == Job.FSH;
        if (CombatController.CantFight(job) && !gathers && !crafts && !fishes)
            return GoalCheck.Blocked(_LF("{0} can't be leveled here.", job));
        if (crafts && CraftGoal.CheckArtisan(artisan) is { } blocked)
            return blocked;
        if (gathers && !gatherChill.IsAvailable())
            return GoalCheck.Blocked(_L("Gathering needs the Gather & Chill plugin."));
        if (gathers && Inventory.FreeSlots() < GatherGoal.KeepFree)
            return GoalCheck.Blocked(_L("Your inventory is nearly full."));
        return null;
    }

    public GoalCheck Check(Job wanted, int target)
    {
        Job job = JobFor(wanted);
        if (Lacks(job) is { } lacks)
            return lacks;

        int level = LevelOf(job);
        if (level == 0)
            return GoalCheck.Blocked(_LF("{0} isn't unlocked yet.", job));
        if (level >= Math.Min(target, MaxLevel))
            return GoalCheck.Done(_LF("{0} is level {1}", job, level));
        return job == CurrentJob || classJobUtils.GetJobGearSets(combatOnly: false).Any(x => x.ClassJob == job)
            ? (job == Job.FSH ? boat.Check() : null) ?? GoalCheck.Ready
            : GoalCheck.Blocked(_LF("No gearset found for {0}", job));
    }

    public static GoalRound SwitchRound(Job job) => new(_LF("Switching to {0}", job))
    {
        Tasks = [new SwitchClassJob.Task(job), new EquipRecommended.EquipTask(), new WaitAtEnd.WaitDelay()],
        IsStep = true,
        Proof = GoalRound.Need(() => CurrentJob == job, _L("the job didn't change")),
    };

    // The dungeon depends on the job's gear, so it's only known for the current one.
    public IEnumerable<uint> NextZones(Job wanted)
    {
        Job job = JobFor(wanted);
        if (job != CurrentJob || CombatController.CantFight(job))
            return [];

        int level = LevelOf(job);
        Pick pick = PickWay(job, level);
        return pick.Way switch
        {
            EWay.Dungeon when pick.Dungeon != null => [pick.Dungeon.TerritoryId],
            EWay.Fates => fates.NextZones(level, 0),
            _ => [],
        };
    }

    private sealed record Pick(EWay Way, TerritoryData.CfcData? Dungeon, double? DungeonRate, double? FateRate);

    private Pick PickWay(Job job, int level)
    {
        TerritoryData.CfcData? dungeon = IsLimited(job) || !configuration.Duties.RunInstancedContentWithAutoDuty
            ? null
            : storyCatchUp.FindDungeon(level, x => configuration.Duties.BlacklistedDutyCfcIds.Contains(x) || ShouldAvoid((EWay.Dungeon, x)));
        double? dungeonRate = _rates.PerHour(RateKey(job, EWay.Dungeon), level);
        double? fateRate = _rates.PerHour(RateKey(job, EWay.Fates), level);
        return new(Faster(level, dungeon?.RequiredLevel, configuration.Plan.LevelInFates && fates.CanRun(level, 0), dungeonRate, fateRate),
            dungeon, dungeonRate, fateRate);
    }

    public GoalRound? CreateRound(Job wanted)
    {
        Job job = JobFor(wanted);
        // The dungeon depends on the job's gear, so it's picked after the switch.
        if (job != CurrentJob)
            return SwitchRound(job);

        int level = LevelOf(job);
        if (IsGatherer(job))
            return CreateGathering(job, level) is { } gathering ? Timed(job, level, gathering) : null;
        if (job.IsCrafter())
            return CreateCrafting(job, level) is { } crafting ? Timed(job, level, crafting) : null;
        if (job == Job.FSH)
            return OceanBoat.CreateRound([new EquipRecommended.EquipTask()]) is { } trip ? Timed(job, level, trip) : null;

        (EWay way, TerritoryData.CfcData? dungeon, double? dungeonRate, double? fateRate) = PickWay(job, level);
        if (way != _told && dungeonRate is { } inDungeons && fateRate is { } inFates)
        {
            _told = way;
            runLog.Add(ERunEvent.Rerouted, _LF("{0} levels in {1} now: dungeons gave {2} XP per hour, FATEs {3}", job,
                way == EWay.Fates ? _L("FATEs") : _L("dungeons"), inDungeons.ToString("N0", CultureInfo.CurrentCulture), inFates.ToString("N0", CultureInfo.CurrentCulture)));
        }

        switch (way)
        {
            case EWay.Dungeon when dungeon != null:
                return Measured(EWay.Dungeon, job, level, new(dungeon.Name)
                {
                    Tasks =
                    [
                        new Duty.StartAutoDutyTask(dungeon.Id, Duty.Mode.Support),
                        new EquipRecommended.EquipTask(),
                    ],
                    Proof = duties.Proof(),
                    Ended = ok => Remember((EWay.Dungeon, dungeon.Id), dungeon.Name, ok),
                });

            case EWay.Fates:
                return fates.CreateRound(level, 0) is { } round ? Measured(EWay.Fates, job, level, round) : null;

            default:
                logger.LogInformation("Nothing to level in at level {Level}", level);
                return null;
        }
    }

    private static XpRates.Key RateKey(Job job, EWay way) => new(CharacterRun.CurrentId ?? 0, job.GetData().ExpArrayIndex, way);

    private GoalRound Measured(EWay way, Job job, int level, GoalRound round)
    {
        long before = Xp(job);
        DateTime from = DateTime.Now;
        return Timed(job, level, round with
        {
            Ended = ok =>
            {
                round.Ended?.Invoke(ok);
                _rates.Note(RateKey(job, way), level, Xp(job) - before, DateTime.Now - from);
            },
        });
    }

    // How long a whole level takes, from the share of one that the round brought.
    private GoalRound Timed(Job job, int level, GoalRound round)
    {
        long before = Xp(job);
        DateTime from = DateTime.Now;
        return round with
        {
            Ended = ok =>
            {
                round.Ended?.Invoke(ok);
                if (dataManager.GetExcelSheet<Lumina.Excel.Sheets.ParamGrow>().GetRowOrDefault((uint)level) is { ExpToNext: > 0 } grow)
                    times.Note(WorkTimes.LevelOf(job), Math.Max(0, Xp(job) - before) / (double)grow.ExpToNext, DateTime.Now - from);
            },
        };
    }

    // All the job ever got, so a level up in between doesn't matter.
    private unsafe long Xp(Job job)
    {
        PlayerState* player = PlayerState.Instance();
        int index = job.GetData().ExpArrayIndex;
        if (player == null || index < 0 || index >= player->ClassJobExperience.Length)
            return 0;

        int level = LevelOf(job);
        return dataManager.GetExcelSheet<Lumina.Excel.Sheets.ParamGrow>().Where(x => x.RowId > 0 && x.RowId < level).Sum(x => (long)x.ExpToNext) +
               player->ClassJobExperience[index];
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
