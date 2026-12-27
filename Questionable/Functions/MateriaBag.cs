// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;

namespace Questionable.Functions;

// Materia in the bags, and the gear that has it.
[RegisterSingleton]
internal sealed unsafe class MateriaBag(IDataManager dataManager)
{
    internal readonly record struct Stack(uint ItemId, int Level, int Count);

    private static readonly InventoryType[] Bags =
        [InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4];

    // Not what the player wears.
    private static readonly InventoryType[] GearPlaces =
    [
        .. Bags,
        InventoryType.ArmoryMainHand, InventoryType.ArmoryOffHand, InventoryType.ArmoryHead, InventoryType.ArmoryBody, InventoryType.ArmoryHands,
        InventoryType.ArmoryLegs, InventoryType.ArmoryFeets, InventoryType.ArmoryEar, InventoryType.ArmoryNeck, InventoryType.ArmoryWrist,
        InventoryType.ArmoryRings,
    ];

    private Dictionary<uint, (ushort Id, byte Grade)>? _materia;

    // Every materia: which stat and which grade, as gear remembers it.
    private Dictionary<uint, (ushort Id, byte Grade)> Materia => _materia ??= dataManager.GetExcelSheet<Materia>()
        .SelectMany(x => x.Item.Select((item, grade) => (item.RowId, Id: (ushort)x.RowId, Grade: (byte)grade)))
        .Where(x => x.RowId != 0)
        .DistinctBy(x => x.RowId)
        .ToDictionary(x => x.RowId, x => (x.Id, x.Grade));

    // The one to use for this gear, or null when nothing in the bags fits.
    internal uint? Pick(uint gear, uint wanted) => Pick(Stacks(), LevelOf(gear), wanted);

    // The game takes no materia that is above the gear. The lowest is worth the least, and a big stack is missed the least.
    internal static uint? Pick(IEnumerable<Stack> stacks, int gearLevel, uint wanted) => stacks
        .Where(x => x.Count > 0 && x.Level <= gearLevel && (wanted == MeldQuests.AnyMateria || x.ItemId == wanted))
        .OrderBy(x => x.Level).ThenByDescending(x => x.Count).ThenBy(x => x.ItemId)
        .Select(x => (uint?)x.ItemId).FirstOrDefault();

    internal bool HasMelded(uint gear, EItemQuality quality, uint wanted)
    {
        foreach (nint item in Find(gear, quality))
            if (HasMateria((InventoryItem*)item, wanted))
                return true;
        return false;
    }

    // A piece without any materia, so the first slot is free and melding can't fail.
    internal InventoryItem* FindEmpty(uint gear, EItemQuality quality)
    {
        foreach (nint item in Find(gear, quality))
            if (((InventoryItem*)item)->GetMateriaCount() == 0)
                return (InventoryItem*)item;
        return null;
    }

    private bool HasMateria(InventoryItem* item, uint wanted)
    {
        int count = item->GetMateriaCount();
        if (wanted == MeldQuests.AnyMateria || count == 0)
            return count > 0;

        (ushort id, byte grade) = Materia.GetValueOrDefault(wanted);
        for (byte i = 0; i < count; i++)
            if (item->GetMateriaId(i) == id && item->GetMateriaGrade(i) == grade)
                return true;
        return false;
    }

    private static List<nint> Find(uint gear, EItemQuality quality) =>
        Items(GearPlaces, x => ((InventoryItem*)x)->ItemId == gear && (quality != EItemQuality.HQ || ((InventoryItem*)x)->IsHighQuality()));

    private IEnumerable<Stack> Stacks() => Items(Bags, x => Materia.ContainsKey(((InventoryItem*)x)->ItemId))
        .Select(x => (ItemId: ((InventoryItem*)x)->ItemId, Count: (int)((InventoryItem*)x)->Quantity))
        .GroupBy(x => x.ItemId)
        .Select(x => new Stack(x.Key, LevelOf(x.Key), x.Sum(y => y.Count)));

    private int LevelOf(uint itemId) => (int)(dataManager.GetExcelSheet<Item>().GetRowOrDefault(itemId)?.LevelItem.RowId ?? 0);

    private static List<nint> Items(InventoryType[] places, Func<nint, bool> filter)
    {
        List<nint> found = [];
        InventoryManager* inventory = InventoryManager.Instance();
        if (inventory == null)
            return found;

        foreach (InventoryType place in places)
        {
            InventoryContainer* container = inventory->GetInventoryContainer(place);
            for (int i = 0; container != null && i < container->Size; i++)
            {
                InventoryItem* item = container->GetInventorySlot(i);
                if (item != null && item->ItemId != 0 && filter((nint)item))
                    found.Add((nint)item);
            }
        }

        return found;
    }
}
