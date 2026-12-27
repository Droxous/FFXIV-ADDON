using ECommons.ExcelServices;
using Lumina.Excel.Sheets;

namespace Questionable.Data;

[RegisterSingleton]
internal sealed class GatheringData(IDataManager dataManager)
{
    private readonly Lazy<Dictionary<uint, List<(Job Job, int Level)>>> _nodes = new(() =>
    {
        Dictionary<uint, List<(Job, int)>> nodes = [];
        var gatheringItems = dataManager.GetExcelSheet<GatheringItem>();
        foreach (GatheringPointBase node in dataManager.GetExcelSheet<GatheringPointBase>())
        {
            Job? job = node.GatheringType.RowId switch
            {
                0 or 1 => Job.MIN,
                2 or 3 => Job.BTN,
                _ => null,
            };
            if (job == null || node.GatheringLevel == 0)
                continue;

            foreach (var item in node.Item)
            {
                if (gatheringItems.GetRowOrDefault(item.RowId) is not { } gatheringItem || gatheringItem.Item.RowId == 0)
                    continue;
                if (!nodes.TryGetValue(gatheringItem.Item.RowId, out var list))
                    nodes[gatheringItem.Item.RowId] = list = [];
                list.Add((job.Value, node.GatheringLevel));
            }
        }

        return nodes;
    });

    internal sealed record Spot(uint ItemId, Job Job, int Level, uint TerritoryId);

    // Items of nodes that are always there, best first.
    private readonly Lazy<List<Spot>> _spots = new(() =>
    {
        var gatheringItems = dataManager.GetExcelSheet<GatheringItem>();
        var items = dataManager.GetExcelSheet<Item>();
        var times = dataManager.GetExcelSheet<GatheringPointTransient>();
        HashSet<Spot> spots = [];
        foreach (GatheringPoint point in dataManager.GetExcelSheet<GatheringPoint>())
        {
            if (point.TerritoryType.RowId <= 1 || point.GatheringPointBase.ValueNullable is not { GatheringLevel: > 0 } node ||
                node.GatheringType.RowId > 3 || times.GetRowOrDefault(point.RowId) is { } time && IsTimed(time))
                continue;

            foreach (var entry in node.Item)
                if (gatheringItems.GetRowOrDefault(entry.RowId) is { IsHidden: false } gathered && gathered.Item.RowId >= FirstNonCrystal &&
                    items.GetRowOrDefault(gathered.Item.RowId) is { AlwaysCollectable: false, StackSize: > 1 })
                    spots.Add(new(gathered.Item.RowId, node.GatheringType.RowId < 2 ? Job.MIN : Job.BTN, node.GatheringLevel,
                        point.TerritoryType.RowId));
        }

        return [.. spots.OrderByDescending(x => x.Level).ThenBy(x => x.ItemId)];
    });

    // Shards, crystals and clusters.
    private const uint FirstNonCrystal = 20;

    private static bool IsTimed(GatheringPointTransient time) =>
        time.GatheringRarePopTimeTable.RowId != 0 || time.EphemeralStartTime != time.EphemeralEndTime;

    public IEnumerable<Spot> SpotsFor(Job job, int level) => _spots.Value.Where(x => x.Job == job && x.Level <= level);

    public bool CanReach(uint itemId, Func<Job, int> level) =>
        _nodes.Value.TryGetValue(itemId, out var nodes) && nodes.Any(x => level(x.Job) >= x.Level);
}
