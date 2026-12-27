// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Runs the best dungeon with NPCs until the week's limited tomestones are earned.
[RegisterSingleton<IGoalRunner, TomestoneGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class TomestoneGoal(
    StoryCatchUp storyCatchUp,
    JobLeveling leveling,
    ClassJobUtils classJobUtils,
    IDataManager dataManager,
    Configuration configuration) : IGoalRunner
{
    private const int HoldLimit = 2000;
    // Older dungeons give other tomestones.
    private readonly HashSet<uint> _empty = [];

    public EGoal Kind => EGoal.Tomestones;

    public void Begin() => _empty.Clear();

    public GoalCheck Check(PlanGoal goal)
    {
        (int earned, int limit) = Week();
        Job job = JobFor(goal);
        if (CombatController.CantFight(job) || JobLeveling.IsLimited(job))
            return GoalCheck.Blocked(_LF("{0} can't run dungeons.", job));
        if (JobLeveling.LevelOf(job) < JobLeveling.MaxLevel)
            return GoalCheck.Blocked(_LF("{0} needs to be level {1} for these tomestones.", job, JobLeveling.MaxLevel));
        if (!configuration.Duties.RunInstancedContentWithAutoDuty)
            return GoalCheck.Blocked(_L("Running duties with AutoDuty is turned off in the settings."));
        if (job != JobLeveling.CurrentJob && classJobUtils.GetJobGearSets(combatOnly: true).All(x => x.ClassJob != job))
            return GoalCheck.Blocked(_LF("No gearset found for {0}", job));
        return Decide(earned, limit, Held(), job != JobLeveling.CurrentJob || Find(job) != null);
    }

    internal static GoalCheck Decide(int earned, int limit, int held, bool hasDungeon) =>
        limit <= 0 ? GoalCheck.Done(_L("No tomestones have a weekly limit right now"))
        : earned >= limit ? GoalCheck.Done(_L("All done for this week"), GameResets.WeeklyLocal)
        : held >= HoldLimit ? GoalCheck.Blocked(_L("You can't hold more of these tomestones. Spend some first."))
        : !hasDungeon ? GoalCheck.Blocked(_L("No dungeon that you can run with NPCs gives these tomestones."))
        : GoalCheck.Ready;

    public GoalRound? CreateRound(PlanGoal goal)
    {
        Job job = JobFor(goal);
        // The dungeon depends on the job's gear, so it's picked after the switch.
        if (job != JobLeveling.CurrentJob)
            return new(_LF("Switching to {0}", job))
            {
                Tasks = [new SwitchClassJob.Task(job), new EquipRecommended.EquipTask(), new WaitAtEnd.WaitDelay()],
            };

        if (Find(job) is not { } dungeon)
            return null;

        (int earned, int limit) = Week();
        return new(_LF("{0} ({1} of {2} tomestones)", dungeon.Name, earned, limit))
        {
            Tasks = [new Duty.StartAutoDutyTask(dungeon.Id, Duty.Mode.Support), new EquipRecommended.EquipTask()],
            Count = () => 1,
            Ended = ok =>
            {
                if (ok && Week().Earned <= earned)
                    _empty.Add(dungeon.Id);
            },
        };
    }

    private TerritoryData.CfcData? Find(Job job) =>
        storyCatchUp.FindNewest(JobLeveling.LevelOf(job), x => _empty.Contains(x) || configuration.Duties.BlacklistedDutyCfcIds.Contains(x));

    // An earlier goal may have left the player on a crafter.
    private Job JobFor(PlanGoal goal)
    {
        if (goal.JobId != 0)
            return (Job)goal.JobId;

        Job start = leveling.StartJob ?? JobLeveling.CurrentJob;
        return !CombatController.CantFight(start) ? start
            : !CombatController.CantFight(JobLeveling.CurrentJob) ? JobLeveling.CurrentJob
            : classJobUtils.StoryJobToSwitchTo() ?? start;
    }

    private static unsafe (int Earned, int Limit) Week()
    {
        InventoryManager* inventory = InventoryManager.Instance();
        return inventory == null ? (0, 0) : (inventory->GetWeeklyAcquiredTomestoneCount(), InventoryManager.GetLimitedTomestoneWeeklyLimit());
    }

    private int Held() => dataManager.GetExcelSheet<TomestonesItem>()
        .Where(x => x.Item.RowId != 0 && x.Tomestones.ValueNullable?.WeeklyLimit > 0)
        .Select(x => Inventory.Count(x.Item.RowId, EItemQuality.NQ))
        .FirstOrDefault();
}
