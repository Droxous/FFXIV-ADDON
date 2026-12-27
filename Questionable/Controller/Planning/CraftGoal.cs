// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, CraftGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class CraftGoal(ArtisanIpc artisan, CraftPick pick, IDataManager dataManager) : IGoalRunner
{
    // Small batches, so the plan can stop or repair in between.
    private const int Batch = 30;

    public EGoal Kind => EGoal.Craft;

    public GoalCheck Check(PlanGoal goal) =>
        CheckArtisan(artisan) is { } blocked ? blocked
        : goal.ItemId == 0 || goal.ItemCount <= 0 ? GoalCheck.Blocked(_L("Pick an item first."))
        : Inventory.Count(goal.ItemId) >= goal.ItemCount ? GoalCheck.Done(_LF("You have {0}", Inventory.Count(goal.ItemId)))
        : pick.JobFor(goal.ItemId) == null ? GoalCheck.Blocked(_LF("None of your crafters with a gearset can craft {0} yet.", dataManager.ItemName(goal.ItemId)))
        : GoalCheck.Ready;

    public GoalRound? CreateRound(PlanGoal goal)
    {
        if (pick.JobFor(goal.ItemId) is not { } job)
            return null;

        string name = dataManager.ItemName(goal.ItemId);
        int until = Math.Min(goal.ItemCount, Inventory.Count(goal.ItemId) + Batch);
        return new(_LF("Crafting {0}", name))
        {
            Tasks = CraftOrder.Tasks(job, goal.ItemId, until, name, switchJob: job != JobLeveling.CurrentJob),
            Proof = GoalRound.Gained(goal.ItemId, Inventory.Count(goal.ItemId)),
            Count = () => 1,
        };
    }

    internal static GoalCheck? CheckArtisan(ArtisanIpc artisan) =>
        !artisan.IsLoaded() ? GoalCheck.Blocked(_L("Crafting needs the Artisan plugin."))
        : Inventory.FreeSlots() < GatherGoal.KeepFree ? GoalCheck.Blocked(_L("Your inventory is nearly full."))
        : null;
}
