// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using Map = Lumina.Excel.Sheets.Map;

namespace Questionable.Functions;

// Reads the mark bills the character carries.
[RegisterSingleton]
internal sealed class HuntFunctions
{
    // Kills: the bill wants this many.
    internal sealed record Mark(byte Bill, byte Slot, uint NameId, string Name, uint TerritoryId, uint MapId, uint PlaceNameId,
        int Kills, bool IsFate);

    private readonly SubrowExcelSheet<MobHuntOrder> _orders;
    private readonly ExcelSheet<MobHuntOrderType> _types;
    private readonly ExcelSheet<Map> _maps;
    private readonly SubrowExcelSheet<MapMarker> _markers;
    private readonly Lazy<HashSet<uint>> _names;

    public HuntFunctions(IDataManager dataManager)
    {
        _orders = dataManager.GetSubrowExcelSheet<MobHuntOrder>();
        _types = dataManager.GetExcelSheet<MobHuntOrderType>();
        _maps = dataManager.GetExcelSheet<Map>();
        _markers = dataManager.GetSubrowExcelSheet<MapMarker>();
        _names = new(() => [.. dataManager.GetExcelSheet<MobHuntTarget>().Where(x => x.FATE.RowId == 0).Select(x => x.Name.RowId).Where(x => x != 0)]);
    }

    public bool IsHunted(uint nameId) => _names.Value.Contains(nameId);

    public unsafe List<byte> Bills =>
        [.. Enumerable.Range(0, MobHunt.MaxMarkIndex).Where(x => MobHunt.Instance()->IsMarkBillObtained(x)).Select(x => (byte)x)];

    // Bills on a board that the character may take and hasn't done yet.
    public unsafe List<byte> NewBills
    {
        get
        {
            MobHunt* hunt = MobHunt.Instance();
            return
            [
                .. Enumerable.Range(0, MobHunt.MaxMarkIndex).Select(x => (byte)x)
                    .Where(x => hunt->IsMarkBillUnlocked(x) && !hunt->IsMarkBillObtained(x) &&
                                hunt->GetAvailableHuntOrderRowId(x) is > 0 and var order && order != hunt->GetObtainedHuntOrderRowId(x)),
            ];
        }
    }

    public unsafe int KillsLeft(Mark mark) => !MobHunt.Instance()->IsMarkBillObtained(mark.Bill)
        ? 0
        : Math.Max(0, mark.Kills - MobHunt.Instance()->GetKillCount(mark.Bill, mark.Slot));

    // Which game expansion the bill is about, from where its first mark lives.
    public uint? ExpansionOf(byte bill) =>
        _types.GetRowOrDefault(bill) is { } type && _orders.TryGetSubrow(type.OrderStart.RowId, 0, out MobHuntOrder order)
            ? order.Target.ValueNullable?.Map.ValueNullable?.TerritoryType.ValueNullable?.ExVersion.RowId
            : null;

    public unsafe List<Mark> OpenMarks()
    {
        List<Mark> marks = [];
        foreach (byte bill in Bills)
        {
            int row = MobHunt.Instance()->GetObtainedHuntOrderRowId(bill);
            if (row <= 0 || !_orders.TryGetRow((uint)row, out SubrowCollection<MobHuntOrder> order))
                continue;

            foreach (MobHuntOrder entry in order)
            {
                if (entry.NeededKills == 0 || entry.Target.ValueNullable is not { } target || target.Name.RowId == 0 ||
                    target.Map.ValueNullable is not { } map)
                    continue;

                Mark mark = new(bill, (byte)entry.SubrowId, target.Name.RowId, target.Name.ValueNullable?.Singular.ExtractText() ?? "?",
                    map.TerritoryType.RowId, map.RowId, target.PlaceName.RowId, entry.NeededKills, target.FATE.RowId != 0);
                if (KillsLeft(mark) > 0)
                    marks.Add(mark);
            }
        }

        return marks;
    }

    // Where the map shows the name of the area the bill names.
    public Vector2? FindArea(Mark mark)
    {
        if (mark.PlaceNameId == 0 || _maps.GetRowOrDefault(mark.MapId) is not { } map ||
            !_markers.TryGetRow(map.MapMarkerRange, out SubrowCollection<MapMarker> markers))
            return null;

        foreach (MapMarker marker in markers)
            if (marker.PlaceNameSubtext.RowId == mark.PlaceNameId)
                return ToWorld(marker.X, marker.Y, map.SizeFactor, map.OffsetX, map.OffsetY);
        return null;
    }

    internal static Vector2 ToWorld(int x, int y, ushort sizeFactor, short offsetX, short offsetY)
    {
        float scale = sizeFactor / 100f;
        return new((x - 1024) / scale - offsetX, (y - 1024) / scale - offsetY);
    }
}
