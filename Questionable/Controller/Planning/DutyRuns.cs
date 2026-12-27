// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Interactions;

namespace Questionable.Controller.Planning;

// Whether a duty can be run alone with AutoDuty now, and the tasks for it.
[RegisterSingleton]
internal sealed class DutyRuns(
    StoryCatchUp storyCatchUp,
    AutoDutyProvider autoDuty,
    TerritoryData territoryData,
    Configuration configuration)
{
    public GoalCheck Check(TerritoryData.CfcData duty)
    {
        int level = JobLeveling.LevelOf(JobLeveling.CurrentJob);
        if (CombatController.CantFight(JobLeveling.CurrentJob))
            return GoalCheck.Blocked(CombatController.CantFightMessage.Shown);
        if (!storyCatchUp.IsUnlocked(duty.Id))
            return GoalCheck.Blocked(_LF("'{0}' isn't unlocked yet.", duty.Name));
        if (!territoryData.HasDutySupport(duty.Id) && !configuration.Duties.RunUnsynced)
            return GoalCheck.Blocked(_LF("'{0}' has no Duty Support, so it can't be run alone.", duty.Name));
        if (!territoryData.HasDutySupport(duty.Id) && !CanUnsync(duty, level))
            return GoalCheck.Blocked(_LF("'{0}' has no Duty Support and is too hard to do alone at level {1}.", duty.Name, level));
        if (!configuration.Duties.RunInstancedContentWithAutoDuty)
            return GoalCheck.Blocked(_L("Running duties with AutoDuty is turned off in the settings."));
        if (configuration.Duties.BlacklistedDutyCfcIds.Contains(duty.Id))
            return GoalCheck.Blocked(_LF("'{0}' is turned off in the duty settings.", duty.Name));
        if (!autoDuty.HasPath(duty.Id))
            return GoalCheck.Blocked(_LF("AutoDuty has no path for '{0}'.", duty.Name));
        if (duty.RequiredLevel > level)
            return GoalCheck.Blocked(_LF("'{0}' needs level {1}.", duty.Name, duty.RequiredLevel));
        return storyCatchUp.ItemLevel() is { } itemLevel && itemLevel < duty.RequiredItemLevel
            ? GoalCheck.Blocked(_LF("'{0}' needs item level {1} (you have {2})", duty.Name, duty.RequiredItemLevel, itemLevel))
            : GoalCheck.Ready;
    }

    public bool CanRun(TerritoryData.CfcData duty) => Check(duty).State == GoalCheck.EState.Ready;

    // What a plan can offer to run at all.
    public bool IsOffered(TerritoryData.CfcData duty) => duty.Name.Length > 0 && autoDuty.HasPath(duty.Id) &&
        (territoryData.HasDutySupport(duty.Id) ||
         configuration.Duties.RunUnsynced && duty.ContentType is EContentType.Dungeons or EContentType.Trials or EContentType.Raids);

    public List<ITask> Tasks(TerritoryData.CfcData duty) =>
    [
        new Duty.StartAutoDutyTask(duty.Id, territoryData.HasDutySupport(duty.Id) ? Duty.Mode.Support : Duty.Mode.Regular),
        new EquipRecommended.EquipTask(),
    ];

    private bool CanUnsync(TerritoryData.CfcData duty, int level) => Duty.CanSoloUnsynced(duty.ContentType, duty.ClassJobLevelSync) &&
        Duty.MeetsLevelGap(level, duty.ClassJobLevelSync, configuration.Duties.UnsyncLevelGap);
}
