// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Component.GUI;
using Callback = ECommons.Automation.Callback;
using ECommons.Automation.UIInput;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace Questionable.Controller.Steps.Activities;

// Starts an accepted levequest where it takes place, one window at a time.
internal static unsafe class LeveStart
{
    internal static void Next(uint leveId, GameFunctions gameFunctions, ICondition condition)
    {
        if (condition[ConditionFlag.Mounted])
            gameFunctions.Unmount();
        else if (GenericHelpers.TryGetAddonByName("GuildLeveDifficulty", out AtkUnitBase* difficulty) && difficulty->IsVisible && difficulty->IsReady)
        {
            // The lowest one, as it stands.
            Callback.Fire(difficulty, true, 3, 0);
            AtkComponentButton* confirm = difficulty->GetComponentButtonById(7);
            if (confirm != null && confirm->IsEnabled)
                confirm->ClickAddonButton(difficulty);
        }
        else if (YesNoWindow.TryGet(out var yesno))
            yesno.Yes();
        else if (GenericHelpers.TryGetAddonMaster<AddonMaster.JournalDetail>(out var detail) && detail.IsAddonReady && detail.CanInitiate)
            detail.Initiate();
        else if (EzThrottler.Throttle("LeveStart.Journal", 5000))
            AgentQuestJournal.Instance()->OpenForQuest(leveId, 2, keepOpen: true);
    }
}
