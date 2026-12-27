// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Lumina.Excel.Sheets;
using Questionable.Controller.Steps.Shared;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, FishGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class FishGoal(FeeshIpc feesh, ClassJobUtils classJobUtils, IDataManager dataManager) : IGoalRunner
{
    // Few at a time: some bite rarely, and the plan can only repair or stop in between.
    internal const int Batch = 10;
    // Some only bite at certain hours or in certain weather.
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(45);

    private readonly Lazy<List<(uint ItemId, string Name)>> _all = new(() =>
        [.. dataManager.GetExcelSheet<FishParameter>().Where(x => x.IsInLog && x.FishingSpot.RowId != 0).Select(x => x.Item.RowId)
            .Concat(dataManager.GetExcelSheet<SpearfishingItem>().Where(x => x.TerritoryType.RowId > 1).Select(x => x.Item.RowId))
            .Where(x => x != 0).Distinct().Select(x => (x, dataManager.ItemName(x)))
            .OrderBy(x => x.Item2, StringComparer.CurrentCultureIgnoreCase)]);

    public EGoal Kind => EGoal.Fish;

    public IReadOnlyList<(uint ItemId, string Name)> All => _all.Value;

    public GoalCheck Check(PlanGoal goal) =>
        !feesh.IsAvailable() ? GoalCheck.Blocked(_L("Fishing needs Feesh, which is part of WahTools."))
        : goal.ItemId == 0 || goal.ItemCount <= 0 ? GoalCheck.Blocked(_L("Pick an item first."))
        : Inventory.Count(goal.ItemId) >= goal.ItemCount ? GoalCheck.Done(_LF("You have {0}", Inventory.Count(goal.ItemId)))
        : Inventory.FreeSlots() < GatherGoal.KeepFree ? GoalCheck.Blocked(_L("Your inventory is nearly full."))
        : !HasFisher(classJobUtils) ? GoalCheck.Blocked(_L("You need a gearset for Fisher."))
        : GoalCheck.Ready;

    public GoalRound CreateRound(PlanGoal goal)
    {
        int have = Inventory.Count(goal.ItemId);
        List<ITask> tasks = [];
        if (JobLeveling.CurrentJob != Job.FSH)
            tasks.AddRange([new SwitchClassJob.Task(Job.FSH), new WaitAtEnd.WaitDelay()]);
        tasks.Add(new Fish.Task(Quest: null, new() { ItemId = goal.ItemId, ItemCount = Until(have, goal.ItemCount) }, []));
        return new(_LF("Fishing for {0}", dataManager.ItemName(goal.ItemId)))
        {
            Tasks = tasks,
            Limit = Limit,
            Proof = GoalRound.Gained(goal.ItemId, have),
            GotSome = () => Inventory.Count(goal.ItemId) > have,
            Count = () => 1,
        };
    }

    // How many to have in the inventory at the end of a round.
    internal static int Until(int have, int wanted) => Math.Min(wanted, have + Batch);

    internal static bool HasFisher(ClassJobUtils classJobUtils) => JobLeveling.CurrentJob == Job.FSH || classJobUtils.GetJobGearSets(combatOnly: false).Any(x => x.ClassJob == Job.FSH);
}
