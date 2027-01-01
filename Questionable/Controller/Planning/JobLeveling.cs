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

    // What a fighter lacked when it was last looked at. Otherwise two jobs without a way would take turns forever.
    private static readonly TimeSpan KeepLack = TimeSpan.FromMinutes(20);
    private readonly Dictionary<Job, (int Level, GoalCheck Check)> _lacks = [];
    // Asking Gather & Chill about every item takes a moment.
    private static readonly TimeSpan SearchAgain = TimeSpan.FromMinutes(1);
    private readonly Dictionary<Job, (int Level, DateTime At)> _noSpots = [];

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
        _lacks.Clear();
        craftPick.Begin();
    }

    // The player may have fixed what was wrong.
    public void ForgetFailures()
    {
        _failed.Clear();
        _noSpots.Clear();
        craftPick.Forget();
    }

    // Counts what a round of crafting costs.
    public Action WatchGil() => craftPick.WatchGil();

    // The job a goal fights with. An earlier goal may have left the player on a crafter.
    public Job FighterFor(Configuration.PlanGoal goal)
    {
        if (goal.JobId != 0)
            return (Job)goal.JobId;

        Job start = StartJob ?? CurrentJob;
        return !CombatController.CantFight(start) && (start == CurrentJob || ClassJobUtils.CanEquip(start)) ? start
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
            return GoalCheck.FullBags;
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
            ? CheckWay(job, level)
            : GoalCheck.Blocked(_LF("No gearset found for {0}", job));
    }

    // Whether there is anything to level in, and if not, why.
    private GoalCheck CheckWay(Job job, int level)
    {
        if (job == Job.FSH)
            return boat.Check() ?? GoalCheck.Ready;
        if (job.IsCrafter())
            return craftPick.For(job, level).ToList() is not { Count: > 0 } items ? GoalCheck.Blocked(craftPick.Lack(job, level))
                : items.All(x => ShouldAvoid((EWay.Craft, x.ItemId))) ? Failing(job, items.Min(x => AvoidedUntil((EWay.Craft, x.ItemId))))
                : GoalCheck.Ready;
        if (IsGatherer(job))
            return HasSpot(job, level) ? GoalCheck.Ready
                : gatheringData.SpotsFor(job, level).Min(x => AvoidedUntil((EWay.Gather, x.ItemId))) is { } until ? Failing(job, until)
                : GoalCheck.Blocked(_LF("There is nothing {0} can gather at level {1} in a zone you can go to.", job, level));
        // The dungeon depends on the job's gear, so it's only known for the current one.
        if (job != CurrentJob)
            return _lacks.TryGetValue(job, out var lack) && lack.Level == level && lack.Check.Until > DateTime.Now ? lack.Check : GoalCheck.Ready;
        if (PickWay(job, level).Way != EWay.None)
        {
            _lacks.Remove(job);
            return GoalCheck.Ready;
        }

        GoalCheck check = CheckFighter(job, level);
        _lacks[job] = (level, check with { Until = check.Until ?? DateTime.Now + KeepLack });
        return check;
    }

    // Why it has no dungeon and no FATEs now.
    private GoalCheck CheckFighter(Job job, int level) =>
        FindRetry(job, level) is { } retry
            ? GoalCheck.Blocked(_LF("Every dungeon {0} can level in just failed. '{1}' gets another try at {2}.", job, retry.Duty.Name,
                retry.At.ToString("t", CultureInfo.CurrentCulture)), retry.At)
            : GoalCheck.Blocked(configuration.Duties.RunInstancedContentWithAutoDuty
                ? _LF("There is no dungeon with NPCs and no zone with FATEs for {0} at level {1}.", job, level)
                : _L("Running duties with AutoDuty is turned off in the settings."));

    private static GoalCheck Failing(Job job, DateTime? until) =>
        GoalCheck.Blocked(_LF("Everything {0} can level with just failed and gets another try later.", job), until);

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
        EWay way = Faster(level, dungeon?.RequiredLevel, configuration.Plan.LevelInFates && fates.CanRun(level, 0), dungeonRate, fateRate);
        // One that failed is better than nothing, after a while.
        return way == EWay.None && FindRetry(job, level) is { } retry && retry.At <= DateTime.Now
            ? new(EWay.Dungeon, retry.Duty, dungeonRate, fateRate)
            : new(way, dungeon, dungeonRate, fateRate);
    }

    private (TerritoryData.CfcData Duty, DateTime At)? FindRetry(Job job, int level) =>
        IsLimited(job) || !configuration.Duties.RunInstancedContentWithAutoDuty
            ? null
            : storyCatchUp.FindRetry(level, x => _failed.TryGetValue((EWay.Dungeon, x), out var failed) ? failed.At : null);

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
    private GatheringData.Spot? FindSpot(Job job, int level) => gatheringData.SpotsFor(job, level)
        .FirstOrDefault(x => zoneEntry.CanEnter(x.TerritoryId) && !ShouldAvoid((EWay.Gather, x.ItemId)) && gatherChill.CanGather(x.ItemId));

    private bool HasSpot(Job job, int level)
    {
        if (_noSpots.TryGetValue(job, out var none) && none.Level == level && DateTime.Now - none.At < SearchAgain)
            return false;
        if (FindSpot(job, level) != null)
            return true;

        _noSpots[job] = (level, DateTime.Now);
        return false;
    }

    private GoalRound? CreateGathering(Job job, int level)
    {
        if (FindSpot(job, level) is not { } spot)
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

    private bool ShouldAvoid((EWay, uint) key) => AvoidedUntil(key) != null;

    private DateTime? AvoidedUntil((EWay, uint) key) =>
        _failed.TryGetValue(key, out var failed) && failed.Fails >= MaxTries && DateTime.Now - failed.At < AvoidFor ? failed.At + AvoidFor : null;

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
