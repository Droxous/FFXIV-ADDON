// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Shared;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, DeliveriesGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class DeliveriesGoal(SatisfyIpc satisfy, Configuration configuration) : IGoalRunner
{
    private static readonly TimeSpan RefusedWait = TimeSpan.FromHours(6);
    private readonly Dictionary<ulong, DateTime> _refusedUntil = [];

    public EGoal Kind => EGoal.Deliveries;

    public GoalCheck Check(PlanGoal goal) =>
        !satisfy.IsInstalled ? GoalCheck.Blocked(_L("Custom deliveries need the Satisfy plugin (vsatisfy)."))
        : configuration.General.DeliveryNpcs.Count == 0
            ? GoalCheck.Blocked(_L("Tick the NPCs to deliver to on the Custom Deliveries page in Journal Progress."))
        : CustomDeliveries.WeeklyLeft == 0 ? GoalCheck.Done(_L("All done for this week"), GameResets.WeeklyLocal)
        : CharacterRun.CurrentId is { } id && _refusedUntil.TryGetValue(id, out DateTime until) && DateTime.Now < until
            ? GoalCheck.Done(_L("Nothing left to deliver to the ticked NPCs"), until)
        : GoalCheck.Ready;

    public GoalRound CreateRound(PlanGoal goal)
    {
        int left = CustomDeliveries.WeeklyLeft;
        return new(_L("Custom Deliveries"))
        {
            Tasks = [.. configuration.General.DeliveryNpcs.Order()
                .Select(x => new CustomDelivery.Task(x, configuration.General.DeliveryItemFor(x)))],
            Count = () => CustomDeliveries.WeeklyLeft < left ? 1 : 0,
            // Satisfy skips NPCs that are done for the week, while other NPCs still have deliveries left.
            Ended = ok =>
            {
                if (ok && CustomDeliveries.WeeklyLeft == left && CharacterRun.CurrentId is { } id)
                    _refusedUntil[id] = DateTime.Now + RefusedWait;
            },
        };
    }
}
