// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, LevelGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class LevelGoal(JobLeveling leveling) : IGoalRunner
{
    public EGoal Kind => EGoal.LevelJob;
    public GoalCheck Check(PlanGoal goal) => leveling.Check((Job)goal.JobId, goal.Level);
    public bool CannotWait(PlanGoal goal) => leveling.JobFor((Job)goal.JobId) == Job.FSH && OceanBoat.IsDue(DateTime.UtcNow);
    public GoalRound? CreateRound(PlanGoal goal) => leveling.CreateRound((Job)goal.JobId);
}
