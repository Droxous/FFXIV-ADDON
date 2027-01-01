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
    DutyCounter duties,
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
        Job job = leveling.FighterFor(goal);
        if (CombatController.CantFight(job) || JobLeveling.IsLimited(job))
            return GoalCheck.Blocked(_LF("{0} can't run dungeons.", job));
        if (JobLeveling.LevelOf(job) < JobLeveling.MaxLevel)
            return GoalCheck.Blocked(_LF("{0} needs to be level {1} for these tomestones.", job, JobLeveling.MaxLevel));
        if (!configuration.Duties.RunInstancedContentWithAutoDuty)
            return GoalCheck.Blocked(_L("Running duties with AutoDuty is turned off in the settings."));
        if (job != JobLeveling.CurrentJob && classJobUtils.GetJobGearSets(combatOnly: true).All(x => x.ClassJob != job))
            return GoalCheck.Blocked(_LF("No gearset found for {0}", job));
        bool hasDungeon = job != JobLeveling.CurrentJob || Find(job) != null;
        GoalCheck check = Decide(earned, limit, Held(), hasDungeon);
        return !hasDungeon && check.State == GoalCheck.EState.Blocked && storyCatchUp.NewestRestsUntil(JobLeveling.LevelOf(job), IsOut) is { } until
            ? GoalCheck.Blocked(_L("The dungeon for these tomestones just failed and gets another try later."), until)
            : check;
    }

    internal static GoalCheck Decide(int earned, int limit, int held, bool hasDungeon) =>
        limit <= 0 ? GoalCheck.Done(_L("No tomestones have a weekly limit right now"))
        : earned >= limit ? GoalCheck.Done(_L("All done for this week"), GameResets.WeeklyLocal)
        : held >= HoldLimit ? GoalCheck.Blocked(_L("You can't hold more of these tomestones. Spend some first."))
        : !hasDungeon ? GoalCheck.Blocked(_L("No dungeon that you can run with NPCs gives these tomestones."))
        : GoalCheck.Ready;

    public IEnumerable<uint> NextZones(PlanGoal goal) =>
        leveling.FighterFor(goal) is var job && job == JobLeveling.CurrentJob && Find(job) is { } dungeon ? [dungeon.TerritoryId] : [];

    public GoalRound? CreateRound(PlanGoal goal)
    {
        Job job = leveling.FighterFor(goal);
        // The dungeon depends on the job's gear, so it's picked after the switch.
        if (job != JobLeveling.CurrentJob)
            return JobLeveling.SwitchRound(job);

        if (Find(job) is not { } dungeon)
            return null;

        (int earned, int limit) = Week();
        int finished = duties.Finished;
        return new(_LF("{0} ({1} of {2} tomestones)", dungeon.Name, earned, limit))
        {
            Tasks = [new Duty.StartAutoDutyTask(dungeon.Id, Duty.Mode.Support), new EquipRecommended.EquipTask()],
            Count = () => 1,
            Proof = GoalRound.Need(() => Week().Earned > earned, _L("it brought none of these tomestones")),
            Ended = _ =>
            {
                // Finished, so a second time wouldn't bring any either.
                if (duties.Finished > finished && Week().Earned <= earned)
                    _empty.Add(dungeon.Id);
            },
        };
    }

    private TerritoryData.CfcData? Find(Job job) =>
        storyCatchUp.FindNewest(JobLeveling.LevelOf(job), IsOut);

    private bool IsOut(uint cfcId) => _empty.Contains(cfcId) || configuration.Duties.BlacklistedDutyCfcIds.Contains(cfcId);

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
