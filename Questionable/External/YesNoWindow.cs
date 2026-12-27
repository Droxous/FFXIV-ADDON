// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Kagekazu

using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.External;

internal static unsafe class YesNoWindow
{
    public static AtkUnitBase* From(AgentId agent) =>
        Find(asker => asker.AgentInterface == AgentModule.Instance()->GetAgentByInternalId(agent));

    // A party invite is the same window; only what an NPC asks is opened by no agent (IDA 0x1417A63E0).
    public static AtkUnitBase* FromNpc() => Find(asker => !AgentModule.Instance()->Agents.Contains(asker.AgentInterface));

    // What the step itself led to. Saying yes to a stranger would take the player out of a run.
    public static bool TryGet(out AddonMaster.SelectYesno question)
    {
        AtkUnitBase* window = Find(asker => !IsInvite(asker.AgentInterface));
        question = window == null ? null! : new((nint)window);
        return window != null;
    }

    private static bool IsInvite(AgentInterface* asker)
    {
        foreach (AgentId id in Invites)
            if (asker == AgentModule.Instance()->GetAgentByInternalId(id))
                return true;
        return false;
    }

    private static readonly AgentId[] Invites =
    [
        AgentId.PartyInvite, AgentId.FreeCompanyInvite, AgentId.BeginnerChatInvite, AgentId.CircleInvite, AgentId.Trade,
        AgentId.RepairRequest, AgentId.Teleport,
    ];

    // The game stores who asked after the window has opened, so this finds nothing during PostSetup.
    private static AtkUnitBase* Find(Predicate<AtkModule.AddonCallbackEntry> isAsker)
    {
        AtkUnitBase* window;
        for (var index = 1; (window = RaptureAtkUnitManager.Instance()->GetAddonByName("SelectYesno", index)) != null; index++)
        {
            if (GenericHelpers.IsAddonReady(window)
                && RaptureAtkModule.Instance()->AddonCallbackMapping.TryGetValue(window->Id, out var asker, false)
                && isAsker(asker))
            {
                return window;
            }
        }

        return null;
    }
}
