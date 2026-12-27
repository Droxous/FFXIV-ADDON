// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace Questionable.Data;

// Treasure maps one player can do, and where the opened one leads.
[RegisterSingleton]
internal sealed class TreasureMaps(IDataManager dataManager)
{
    // Level: to gather it, and of the enemies that guard the coffer.
    internal sealed record Map(uint ItemId, string Name, int Level);

    internal sealed record Spot(uint TerritoryId, Vector3 Position, bool ForGroups, string Name, int Level);

    private readonly Lazy<List<Map>> _solo = new(() =>
    {
        Dictionary<uint, int> levels = LevelsOf(dataManager);
        return
        [
            .. dataManager.GetExcelSheet<TreasureHuntRank>().Where(x => x.MaxPartySize == 1 && levels.ContainsKey(x.ItemName.RowId))
                .DistinctBy(x => x.ItemName.RowId)
                .Select(x => new Map(x.ItemName.RowId, dataManager.ItemName(x.ItemName.RowId), levels[x.ItemName.RowId]))
                .OrderByDescending(x => x.Level).ThenByDescending(x => x.ItemId),
        ];
    });

    // Best first.
    public IReadOnlyList<Map> Solo => _solo.Value;

    // One can be gathered every 18 hours.
    public static unsafe DateTime NextGathering => UIState.Instance()->GetNextMapAllowanceDateTime().ToLocalTime();

    // Where the deciphered map leads. Null without one.
    public unsafe Spot? Open
    {
        get
        {
            EventItemManager* manager = EventItemManager.Instance();
            uint rank = manager == null ? 0 : manager->GetTreasureHuntRank();
            if (rank == 0 || dataManager.GetExcelSheet<TreasureHuntRank>().GetRowOrDefault(rank) is not { } map ||
                dataManager.GetSubrowExcelSheet<TreasureSpot>().GetSubrowOrDefault(rank, manager->GetTreasureSpotSubKey()) is not
                    { Location.ValueNullable: { Territory.RowId: > 0 } place })
                return null;

            int level = _solo.Value.FirstOrDefault(x => x.ItemId == map.ItemName.RowId)?.Level ?? OtherLevel;
            return new(place.Territory.RowId, new(place.X, place.Y, place.Z), map.MaxPartySize > 1, dataManager.ItemName(map.ItemName.RowId), level);
        }
    }

    // Maps that aren't gathered come from quests at level 50.
    private const int OtherLevel = 50;

    private static Dictionary<uint, int> LevelsOf(IDataManager dataManager)
    {
        HashSet<uint> maps = [.. dataManager.GetExcelSheet<TreasureHuntRank>().Select(x => x.ItemName.RowId).Where(x => x != 0)];
        return dataManager.GetExcelSheet<GatheringItem>().Where(x => maps.Contains(x.Item.RowId)).DistinctBy(x => x.Item.RowId)
            .ToDictionary(x => x.Item.RowId, x => (int)x.GatheringItemLevel.Value.GatheringItemLevel);
    }

    // The best map for both the fight and, if it still has to be found, the gatherer.
    internal static Map? Best(IEnumerable<Map> maps, uint wanted, int fighter, int gatherer) => maps
        .Where(x => (wanted == 0 || x.ItemId == wanted) && x.Level <= fighter && x.Level <= gatherer).MaxBy(x => (x.Level, x.ItemId));
}
