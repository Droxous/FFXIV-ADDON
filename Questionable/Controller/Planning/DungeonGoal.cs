// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, DungeonGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class DungeonGoal(TerritoryData territoryData, DutyRuns dutyRuns, DutyCounter duties) : IGoalRunner
{
    public EGoal Kind => EGoal.Dungeon;

    public GoalCheck Check(PlanGoal goal) =>
        territoryData.GetCfc(goal.DutyId) is not { } duty ? GoalCheck.Blocked(_L("Pick a dungeon first."))
        : HasItem(goal) ? GoalCheck.Done(_LF("You have {0}", Inventory.Count(goal.ItemId)))
        : dutyRuns.Check(duty);

    public IEnumerable<uint> NextZones(PlanGoal goal) => territoryData.GetCfc(goal.DutyId) is { } duty ? [duty.TerritoryId] : [];

    public GoalRound? CreateRound(PlanGoal goal) => territoryData.GetCfc(goal.DutyId) is not { } duty ? null : new(duty.Name)
    {
        Tasks = dutyRuns.Tasks(duty),
        Proof = duties.Proof(),
        Count = () => 1,
    };

    private static bool HasItem(PlanGoal goal) => goal.ItemId != 0 && Inventory.Count(goal.ItemId) >= Math.Max(1, goal.ItemCount);
}
