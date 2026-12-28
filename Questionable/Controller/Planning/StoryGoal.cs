// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// The priority list, then the story, like the Start button. The planner handles how it ends.
[RegisterSingleton<IGoalRunner, StoryGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class StoryGoal(QuestStarter questStarter, QuestController questController) : IGoalRunner
{
    public EGoal Kind => EGoal.Story;
    public GoalCheck Check(PlanGoal goal) => GoalCheck.Ready;

    public IEnumerable<uint> NextZones(PlanGoal goal) => MapsAhead.QuestZones(questController);

    public GoalRound CreateRound(PlanGoal goal) => new(_L("Quests"))
    {
        StartRun = () =>
        {
            SetAsideQuests.ReleaseFailed();
            questStarter.Start("Plan");
        },
    };
}
