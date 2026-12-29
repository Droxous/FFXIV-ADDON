// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, FatesGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class FatesGoal(FateHunt fates) : IGoalRunner
{
    public EGoal Kind => EGoal.Fates;

    public GoalCheck Check(PlanGoal goal)
    {
        if (CombatController.CantFight(JobLeveling.CurrentJob))
            return GoalCheck.Blocked(CombatController.CantFightMessage.Shown);
        return fates.CanRun(JobLeveling.LevelOf(JobLeveling.CurrentJob), goal.TerritoryId)
            ? GoalCheck.Ready
            : GoalCheck.Blocked(_L("No zone with FATEs for your level has an aetheryte you're attuned to."));
    }

    public IEnumerable<uint> NextZones(PlanGoal goal) =>
        fates.NextZones(JobLeveling.LevelOf(JobLeveling.CurrentJob), goal.TerritoryId);

    public GoalRound? CreateRound(PlanGoal goal) =>
        fates.CreateRound(JobLeveling.LevelOf(JobLeveling.CurrentJob), goal.TerritoryId);
}
