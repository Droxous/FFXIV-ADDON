// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Activities;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, CommandGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class CommandGoal : IGoalRunner
{
    public EGoal Kind => EGoal.Command;

    public GoalCheck Check(PlanGoal goal) => QuestStopPolicy.GetCommands(goal.Command).Any()
        ? GoalCheck.Ready
        : GoalCheck.Blocked(_L("Type a command that starts with / first."));

    public GoalRound CreateRound(PlanGoal goal) => new(goal.Command.Split('\n')[0].Trim())
    {
        Tasks = [new CommandStep.Task(goal.Command, TimeSpan.FromMinutes(Math.Max(0, goal.Minutes)), goal.EndCommand)],
        Count = () => 1,
    };
}
