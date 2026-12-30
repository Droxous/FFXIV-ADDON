using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// The priority list, then the story, like the Start button. The planner handles how it ends.
[RegisterSingleton<IGoalRunner, StoryGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class StoryGoal(QuestStarter questStarter, QuestController questController, StoryAhead ahead) : IGoalRunner
{
    public EGoal Kind => EGoal.Story;
    public GoalCheck Check(PlanGoal goal) => GoalCheck.Ready;

    public IEnumerable<uint> NextZones(PlanGoal goal) => MapsAhead.QuestZones(questController);

    public GoalOutlook Look(PlanGoal goal)
    {
        StoryAhead.Outlook story = ahead.Look();
        if (story.First == null)
            return new(_L("The main story is done, so only your priority quests are left."));

        string text = story.Quests >= StoryAhead.MostQuests
            ? _LF("The next {0} quests of the story can go on by themselves, from '{1}'.", story.Quests, story.First)
            : _LF("{0} quests of the story, from '{1}'.", story.Quests, story.First);
        if (story.LevelTo > 0)
            text += " " + _LF("It levels up to {0} for them.", story.LevelTo);
        return new(text, story.Stop) { Work = [(WorkTimes.Quest, story.Quests)] };
    }

    public GoalRound CreateRound(PlanGoal goal) => new(_L("Quests"))
    {
        StartRun = () =>
        {
            SetAsideQuests.ReleaseFailed();
            questStarter.Start("Plan");
        },
    };
}
