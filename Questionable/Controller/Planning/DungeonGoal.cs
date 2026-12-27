// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Interactions;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, DungeonGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class DungeonGoal(
    StoryCatchUp storyCatchUp,
    AutoDutyProvider autoDuty,
    TerritoryData territoryData,
    Configuration configuration) : IGoalRunner
{
    public EGoal Kind => EGoal.Dungeon;

    public GoalCheck Check(PlanGoal goal)
    {
        if (territoryData.GetCfc(goal.DutyId) is not { } duty)
            return GoalCheck.Blocked(_L("Pick a dungeon first."));
        if (CombatController.CantFight(JobLeveling.CurrentJob))
            return GoalCheck.Blocked(CombatController.CantFightMessage.Shown);
        if (!storyCatchUp.IsUnlocked(duty.Id))
            return GoalCheck.Blocked(_LF("'{0}' isn't unlocked yet.", duty.Name));
        if (!territoryData.HasDutySupport(duty.Id) && !configuration.Duties.RunUnsynced)
            return GoalCheck.Blocked(_LF("'{0}' has no Duty Support, so it can't be run alone.", duty.Name));
        if (!configuration.Duties.RunInstancedContentWithAutoDuty)
            return GoalCheck.Blocked(_L("Running duties with AutoDuty is turned off in the settings."));
        if (configuration.Duties.BlacklistedDutyCfcIds.Contains(duty.Id))
            return GoalCheck.Blocked(_LF("'{0}' is turned off in the duty settings.", duty.Name));
        if (!autoDuty.HasPath(duty.Id))
            return GoalCheck.Blocked(_LF("AutoDuty has no path for '{0}'.", duty.Name));
        if (duty.RequiredLevel > JobLeveling.LevelOf(JobLeveling.CurrentJob))
            return GoalCheck.Blocked(_LF("'{0}' needs level {1}.", duty.Name, duty.RequiredLevel));
        return storyCatchUp.ItemLevel() is { } itemLevel && itemLevel < duty.RequiredItemLevel
            ? GoalCheck.Blocked(_LF("'{0}' needs item level {1} (you have {2})", duty.Name, duty.RequiredItemLevel, itemLevel))
            : GoalCheck.Ready;
    }

    public GoalRound? CreateRound(PlanGoal goal) => territoryData.GetCfc(goal.DutyId) is not { } duty ? null : new(duty.Name)
    {
        Tasks =
        [
            new Duty.StartAutoDutyTask(duty.Id, Duty.Mode.Support),
            new EquipRecommended.EquipTask(),
        ],
        Count = () => 1,
    };
}
