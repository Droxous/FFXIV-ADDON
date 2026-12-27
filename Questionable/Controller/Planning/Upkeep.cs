// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Common;
using Questionable.Controller.Steps.Shared;

namespace Questionable.Controller.Planning;

// What has to be done now and then between the rounds of a plan. None of it counts as a failure of the goal.
[RegisterSingleton]
internal sealed class Upkeep(
    Repair.Factory repair,
    RetainerPass retainers,
    Configuration configuration)
{
    private static readonly TimeSpan RepairWait = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan FoodWait = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan BellWait = TimeSpan.FromMinutes(30);

    private DateTime _nextRepair;
    private DateTime _nextFood;
    private DateTime _nextBell;

    public void Reset() => _nextRepair = _nextFood = _nextBell = DateTime.MinValue;

    public GoalRound? Next(DateTime now)
    {
        if (configuration.Plan.Repair && now >= _nextRepair && repair.CreateTasks() is { Count: > 0 } tasks)
        {
            _nextRepair = now + RepairWait;
            return Extra(_L("Repairing gear"), tasks);
        }

        if (configuration.General.SendRetainers && now >= _nextBell && retainers.HasReadyRetainers)
        {
            _nextBell = now + BellWait;
            // Without its group end, which would do a quest step again.
            return Extra(_L("Sending out retainers"), [.. SummoningBell.Tasks(configuration.General.RetainerBell).Where(x => x is not SummoningBell.Done)]);
        }

        // Last, so that it isn't eaten before a trip to town.
        if (now >= _nextFood && Food.IsNeeded(configuration.Plan.FoodId))
        {
            _nextFood = now + FoodWait;
            return Extra(_L("Eating"), [new Food.Task(configuration.Plan.FoodId)]);
        }

        return null;
    }

    private static GoalRound Extra(string label, IReadOnlyList<ITask> tasks) => new(label) { Tasks = tasks, IsExtra = true };
}
