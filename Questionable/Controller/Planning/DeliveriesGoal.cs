// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Shared;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, DeliveriesGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class DeliveriesGoal(SatisfyIpc satisfy, Configuration configuration) : IGoalRunner
{
    public EGoal Kind => EGoal.Deliveries;

    public GoalCheck Check(PlanGoal goal) =>
        !satisfy.IsInstalled ? GoalCheck.Blocked(_L("Custom deliveries need the Satisfy plugin (vsatisfy)."))
        : configuration.General.DeliveryNpcs.Count == 0
            ? GoalCheck.Blocked(_L("Tick the NPCs to deliver to on the Custom Deliveries page in Journal Progress."))
        : CustomDeliveries.WeeklyLeft == 0 ? GoalCheck.Done(_L("All done for this week"), GameResets.WeeklyLocal)
        : GoalCheck.Ready;

    public GoalRound CreateRound(PlanGoal goal) => new(_L("Custom Deliveries"))
    {
        Tasks = [.. configuration.General.DeliveryNpcs.Order()
            .Select(x => new CustomDelivery.Task(x, configuration.General.DeliveryItemFor(x)))],
        Count = () => 1,
    };
}
