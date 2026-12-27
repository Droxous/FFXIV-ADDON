// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, DailiesGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class DailiesGoal(DailiesController dailies, Configuration configuration) : IGoalRunner
{
    public EGoal Kind => EGoal.Dailies;

    public GoalCheck Check(PlanGoal goal) => configuration.Dailies.Societies.Count == 0
        ? GoalCheck.Blocked(_L("Tick the societies for Do dailies on the Allied Societies page in Journal Progress first."))
        : GoalCheck.Ready;

    public GoalRound CreateRound(PlanGoal goal) => new(_L("Society dailies")) { StartRun = dailies.Start };
}
