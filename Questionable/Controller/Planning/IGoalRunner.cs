// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

internal interface IGoalRunner
{
    EGoal Kind { get; }
    // A plan starts, maybe on another character: forget what didn't work before.
    void Begin()
    {
    }

    GoalCheck Check(PlanGoal goal);
    // Whether its next round needs no trip to another zone.
    bool HasWorkHere(PlanGoal goal) => false;
    // Whether what it has to do now is gone soon, so goals further down make way.
    bool CannotWait(PlanGoal goal) => false;
    // Null: nothing could be found to do.
    GoalRound? CreateRound(PlanGoal goal);
}
