// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Shared;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, GatherGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class GatherGoal(GatherChillIpc gatherChill, IDataManager dataManager) : IGoalRunner
{
    // Small batches, so the plan can stop or repair in between.
    internal const int Batch = 99;
    internal const int KeepFree = 3;

    public EGoal Kind => EGoal.Gather;

    public GoalCheck Check(PlanGoal goal) =>
        !gatherChill.IsAvailable() ? GoalCheck.Blocked(_L("Gathering needs the Gather & Chill plugin."))
        : goal.ItemId == 0 || goal.ItemCount <= 0 ? GoalCheck.Blocked(_L("Pick an item first."))
        : Inventory.Count(goal.ItemId) >= goal.ItemCount ? GoalCheck.Done(_LF("You have {0}", Inventory.Count(goal.ItemId)))
        : Inventory.FreeSlots() < KeepFree ? GoalCheck.Blocked(_L("Your inventory is nearly full."))
        : !gatherChill.CanGather(goal.ItemId) ? GoalCheck.Blocked(_LF("Gather & Chill can't gather {0}.", dataManager.ItemName(goal.ItemId)))
        : GoalCheck.Ready;

    public GoalRound CreateRound(PlanGoal goal) =>
        CreateRound(goal.ItemId, Math.Min(goal.ItemCount, Inventory.Count(goal.ItemId) + Batch), dataManager.ItemName(goal.ItemId));

    // Until: how many to have in the inventory at the end.
    internal static GoalRound CreateRound(uint itemId, int until, string name) => new(_LF("Gathering {0}", name))
    {
        Tasks = [new Gather.Task(new() { ItemId = itemId, ItemCount = until })],
        Proof = GoalRound.Gained(itemId, Inventory.Count(itemId)),
        Count = () => 1,
    };
}
