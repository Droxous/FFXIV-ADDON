// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Application.Network.WorkDefinitions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel;

namespace Questionable.Functions;

// What the game knows about levequests.
[RegisterSingleton]
internal sealed unsafe class LeveFunctions(IDataManager dataManager)
{
    internal const int MaxAccepted = 16;
    // Allowances come twice a day, 3 at a time.
    internal const int MaxAllowances = 100;
    private const byte Failed = 3;
    private const byte Complete = byte.MaxValue;
    // Above the enemies of the player's leve, and on the map where something is to do for it.
    private const uint EnemyIcon = 71244;
    private const uint MapIcon = 60492;
    // Bigger ones show the whole area.
    private const float MaxMarker = 50;

    internal enum EMenu : uint
    {
        Battlecraft = 1,
        Fieldcraft = 2,
        Tradecraft = 3,
        Leave = 8,
        Reward = 13,
    }

    public static int Allowances => QuestManager.Instance()->NumLeveAllowances;

    public static DateTime NextAllowances => QuestManager.GetNextLeveAllowancesDateTime().ToLocalTime();

    public static IReadOnlyList<uint> Accepted
    {
        get
        {
            List<uint> ids = [];
            foreach (ref LeveWork leve in QuestManager.Instance()->LeveQuests)
                if (leve.LeveId != 0)
                    ids.Add(leve.LeveId);
            return ids;
        }
    }

    public static bool IsAccepted(uint id) => Accepted.Contains(id);

    public static bool IsDone(uint id) => SequenceOf(id) == Complete;

    public static bool HasFailed(uint id) => SequenceOf(id) == Failed;

    private static byte? SequenceOf(uint id)
    {
        foreach (ref LeveWork leve in QuestManager.Instance()->LeveQuests)
            if (leve.LeveId == id)
                return leve.Sequence;
        return null;
    }

    // What the levemete in front of the player offers. Null while the list loads.
    public static IReadOnlySet<uint>? Offered(IReadOnlyCollection<uint> known)
    {
        EventFramework* framework = EventFramework.Instance();
        if (framework == null)
            return null;

        foreach (var entry in framework->EventHandlerModule.EventHandlerMap)
        {
            FFXIVClientStructs.FFXIV.Client.Game.Event.EventHandler* handler = entry.Item2.Value;
            if (handler == null || handler->Info.EventId.ContentId != EventHandlerContent.GuildLeveAssignment)
                continue;

            GuildleveAssignmentEventHandler* levemete = (GuildleveAssignmentEventHandler*)handler;
            if (levemete->SheetWaiter != null)
                continue;

            HashSet<uint> offered = [];
            foreach (var list in levemete->AssignmentLists)
                foreach (var group in list.Groups)
                    foreach (var part in group.SubLists)
                        foreach (var leve in part.Leves)
                            offered.Add(leve.LeveId);
            // The list of another levemete in the zone can still be there.
            if (offered.Overlaps(known))
                return offered;
        }

        return null;
    }

    // Entry: of the leve that is running. Names above enemies only load from nearby.
    public static bool IsEnemy(IGameObject gameObject, ushort entry)
    {
        GameObject* enemy = (GameObject*)gameObject.Address;
        return enemy->NamePlateIconId == EnemyIcon ||
               enemy->EventId.ContentId == EventHandlerContent.BattleLeveDirector && enemy->EventId.EntryId == entry;
    }

    // Where the running leve wants the player. The height isn't reliable.
    public static List<Vector3> Markers(uint territoryId, IReadOnlyCollection<string> otherLeves)
    {
        List<Vector3> spots = [];
        AgentHUD* hud = AgentHUD.Instance();
        if (hud == null)
            return spots;

        foreach (var marker in hud->MapMarkers)
            if (marker.IconId == MapIcon && marker.Radius < MaxMarker && marker.TerritoryTypeId == territoryId &&
                (marker.TooltipString == null || !otherLeves.Contains(marker.TooltipString->ToString())))
                spots.Add(marker.Position);
        return spots;
    }

    public string TextOf(EMenu entry) =>
        dataManager.Excel.GetSheet<RawRow>(name: "leve/GuildleveAssignment").GetRow((uint)entry).ReadStringColumn(1).ExtractText();

    // Some entries show a number of allowances.
    internal static bool IsSame(string shown, string wanted) => Letters(shown).Equals(Letters(wanted), StringComparison.OrdinalIgnoreCase);

    private static string Letters(string text) => string.Concat(text.Where(x => !char.IsDigit(x))).Trim();
}
