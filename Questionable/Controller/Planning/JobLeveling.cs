// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;

namespace Questionable.Controller.Planning;

// Levels a job in the best dungeon it can run with NPCs, and in FATEs when there is none.
[RegisterSingleton]
internal sealed class JobLeveling(
    StoryCatchUp storyCatchUp,
    ClassJobUtils classJobUtils,
    Repair.Factory repair,
    FateHunt fates,
    Configuration configuration,
    ILogger<JobLeveling> logger)
{
    internal enum EWay
    {
        None,
        Dungeon,
        Fates,
    }

    // Below this a dungeon gives next to nothing.
    internal const int WorthwhileGap = 9;
    private const int MaxTries = 2;
    private static readonly TimeSpan AvoidFor = TimeSpan.FromHours(2);
    private readonly Dictionary<uint, (int Fails, DateTime At)> _failed = [];

    internal static EWay Choose(int level, int? dungeonLevel, bool canDoFates) =>
        dungeonLevel is { } dungeon && (level - dungeon <= WorthwhileGap || !canDoFates) ? EWay.Dungeon
        : canDoFates ? EWay.Fates
        : EWay.None;

    // Duty Support doesn't let them in.
    internal static bool IsLimited(Job job) => job is Job.BLU or Job.BST;

    public static unsafe Job CurrentJob => (Job)PlayerState.Instance()->CurrentClassJobId;

    public static unsafe int LevelOf(Job job) => PlayerState.Instance()->GetClassJobLevel((int)job, shouldGetSynced: false);

    public static unsafe int MaxLevel => PlayerState.Instance()->MaxLevel;

    public GoalCheck Check(Job wanted, int target)
    {
        Job job = wanted == Job.ADV ? CurrentJob : wanted;
        if (CombatController.CantFight(job))
            return GoalCheck.Blocked(_LF("{0} is a crafter or gatherer. Only combat jobs can be leveled here.", job));

        int level = LevelOf(job);
        if (level == 0)
            return GoalCheck.Blocked(_LF("{0} isn't unlocked yet.", job));
        if (level >= Math.Min(target, MaxLevel))
            return GoalCheck.Done(_LF("{0} is level {1}", job, level));
        return job == CurrentJob || classJobUtils.GetJobGearSets(combatOnly: true).Any(x => x.ClassJob == job)
            ? GoalCheck.Ready
            : GoalCheck.Blocked(_LF("No gearset found for {0}", job));
    }

    public GoalRound? CreateRound(Job wanted)
    {
        Job job = wanted == Job.ADV ? CurrentJob : wanted;
        // The dungeon depends on the job's gear, so it's picked after the switch.
        if (job != CurrentJob)
            return new(_LF("Switching to {0}", job))
            {
                Tasks = [new SwitchClassJob.Task(job), new EquipRecommended.EquipTask(), new WaitAtEnd.WaitDelay()],
            };

        int level = LevelOf(job);
        TerritoryData.CfcData? dungeon = IsLimited(job) || !configuration.Duties.RunInstancedContentWithAutoDuty
            ? null
            : storyCatchUp.FindDungeon(level, ShouldAvoid);
        switch (Choose(level, dungeon?.RequiredLevel, configuration.Plan.LevelInFates && fates.CanRun(level, 0)))
        {
            case EWay.Dungeon when dungeon != null:
                return new(dungeon.Name)
                {
                    Tasks =
                    [
                        .. RepairTasks(),
                        new Duty.StartAutoDutyTask(dungeon.Id, Duty.Mode.Support),
                        new EquipRecommended.EquipTask(),
                    ],
                    Ended = ok => Remember(dungeon, ok),
                };

            case EWay.Fates:
                return fates.CreateRound(level, 0, RepairTasks());

            default:
                logger.LogInformation("Nothing to level in at level {Level}", level);
                return null;
        }
    }

    public IReadOnlyList<ITask> RepairTasks() => configuration.Plan.Repair ? repair.CreateTasks() : [];

    private bool ShouldAvoid(uint cfcId) =>
        _failed.TryGetValue(cfcId, out var failed) && failed.Fails >= MaxTries && DateTime.Now - failed.At < AvoidFor;

    private void Remember(TerritoryData.CfcData dungeon, bool ok)
    {
        if (ok)
        {
            _failed.Remove(dungeon.Id);
            return;
        }

        int fails = _failed.GetValueOrDefault(dungeon.Id).Fails + 1;
        _failed[dungeon.Id] = (fails, DateTime.Now);
        if (fails == MaxTries)
            logger.LogWarning("'{Dungeon}' failed {Fails} times, leveling elsewhere for a while", dungeon.Name, fails);
    }
}
