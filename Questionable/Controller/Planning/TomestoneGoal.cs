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
    ClassJobUtils classJobUtils,
    IDataManager dataManager,
    Configuration configuration) : IGoalRunner
{
    private const int HoldLimit = 2000;
    internal const int MaxEmptyRuns = 2;
    private static readonly TimeSpan EmptyWait = TimeSpan.FromHours(12);
    private int _emptyRuns;
    private DateTime? _emptyUntil;

    public EGoal Kind => EGoal.Tomestones;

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
        return Decide(earned, limit, Held(), _emptyUntil, DateTime.Now);
    }

    internal static GoalCheck Decide(int earned, int limit, int held, DateTime? emptyUntil, DateTime now) =>
        limit <= 0 ? GoalCheck.Done(_L("No tomestones have a weekly limit right now"))
        : earned >= limit ? GoalCheck.Done(_L("All done for this week"), GameResets.WeeklyLocal)
        : held >= HoldLimit ? GoalCheck.Blocked(_L("You can't hold more of these tomestones. Spend some first."))
        : emptyUntil is { } until && now < until ? GoalCheck.Blocked(_L("The dungeon gave none of these tomestones."), until)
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

        if (storyCatchUp.FindDungeon(JobLeveling.LevelOf(job), configuration.Duties.BlacklistedDutyCfcIds.Contains) is not { } dungeon ||
            dungeon.RequiredLevel < JobLeveling.MaxLevel)
            return null;

        (int earned, int limit) = Week();
        return new(_LF("{0} ({1} of {2} tomestones)", dungeon.Name, earned, limit))
        {
            Tasks = [new Duty.StartAutoDutyTask(dungeon.Id, Duty.Mode.Support), new EquipRecommended.EquipTask()],
            Count = () => 1,
            Ended = ok => NoteRun(ok, Week().Earned > earned, DateTime.Now),
        };
    }

    internal bool NoteRun(bool ok, bool gained, DateTime now)
    {
        if (!ok)
            return false;

        _emptyRuns = gained ? 0 : _emptyRuns + 1;
        if (_emptyRuns < MaxEmptyRuns)
            return false;

        _emptyRuns = 0;
        _emptyUntil = now + EmptyWait;
        return true;
    }

    private static Job JobFor(PlanGoal goal) => goal.JobId == 0 ? JobLeveling.CurrentJob : (Job)goal.JobId;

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
