// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, OceanGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class OceanGoal(OceanBoat boat, ClassJobUtils classJobUtils) : IGoalRunner
{
    public EGoal Kind => EGoal.OceanFishing;

    public GoalCheck Check(PlanGoal goal) =>
        FishGoal.HasFisher(classJobUtils) ? boat.Check() ?? GoalCheck.Ready : GoalCheck.Blocked(_L("You need a gearset for Fisher."));

    public bool CannotWait(PlanGoal goal) => OceanBoat.IsDue(DateTime.UtcNow);

    public GoalRound CreateRound(PlanGoal goal) => OceanBoat.CreateRound(JobLeveling.CurrentJob == Job.FSH
        ? []
        : [new SwitchClassJob.Task(Job.FSH), new EquipRecommended.EquipTask(), new WaitAtEnd.WaitDelay()]);
}
