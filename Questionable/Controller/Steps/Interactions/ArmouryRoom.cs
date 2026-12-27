// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;

namespace Questionable.Controller.Steps.Interactions;

// A full Armoury Chest section refuses every job switch and gear change. Moves a few old pieces into the bags.
internal static class ArmouryRoom
{
    // Valuable: the Grand Company takes it for seals.
    internal sealed record Piece(ushort Slot, uint ItemId, int ItemLevel, bool Valuable = false);

    // Ring swaps take two.
    private const int PerSection = 2;
    // Quests hand out rewards too.
    internal const int KeepFree = 5;

    // No soul crystals: they only belong in the chest.
    private static readonly InventoryType[] Sections =
    [
        InventoryType.ArmoryMainHand, InventoryType.ArmoryOffHand, InventoryType.ArmoryHead, InventoryType.ArmoryBody,
        InventoryType.ArmoryHands, InventoryType.ArmoryLegs, InventoryType.ArmoryFeets, InventoryType.ArmoryEar,
        InventoryType.ArmoryNeck, InventoryType.ArmoryWrist, InventoryType.ArmoryRings,
    ];

    // The oldest pieces that no gear set needs. In the bags, gear can be handed in, and that can't be undone.
    internal static List<Piece> Pick(IEnumerable<Piece> pieces, IReadOnlySet<uint> inGearsets, int freeSlots, bool handsIn = false) =>
    [
        .. pieces.Where(x => !inGearsets.Contains(x.ItemId) && !(handsIn && x.Valuable))
            .OrderBy(x => x.ItemLevel)
            .Take(Math.Clamp(freeSlots - KeepFree, 0, PerSection)),
    ];

    // True when something was moved, so what was refused is worth another try.
    internal static unsafe bool Make(IDataManager dataManager)
    {
        InventoryManager* inventory = InventoryManager.Instance();
        RaptureGearsetModule* gearsets = RaptureGearsetModule.Instance();
        if (inventory == null || gearsets == null || !Configuration.Instance().Recovery.Enabled)
            return false;

        var items = dataManager.GetExcelSheet<Item>();
        HashSet<uint> inGearsets = GearsetItems(gearsets);
        Queue<(InventoryType Bag, ushort Slot)> free = FreeBagSlots(inventory);
        List<string> moved = [];
        foreach (InventoryType section in Sections)
        {
            InventoryContainer* container = inventory->GetInventoryContainer(section);
            if (container == null || container->Size == 0 || EquipmentSlots.TryFindFirstEmptySlot(container, out _))
                continue;

            List<Piece> pieces = [];
            for (ushort i = 0; i < container->Size; ++i)
            {
                InventoryItem* item = container->GetInventorySlot(i);
                if (item != null && !item->IsSymbolic && items.GetRowOrDefault(item->ItemId) is { } data)
                    pieces.Add(new(i, item->ItemId, (int)data.LevelItem.RowId, data.Rarity > 1));
            }

            foreach (Piece piece in Pick(pieces, inGearsets, free.Count, Configuration.Instance().Plan.DeliverGearBelow > 0))
            {
                (InventoryType bag, ushort slot) = free.Dequeue();
                if (inventory->MoveItemSlot(section, piece.Slot, bag, slot, a6: true) == 0)
                    moved.Add(dataManager.ItemName(piece.ItemId));
            }
        }

        if (moved.Count == 0)
            return false;

        Svc.Chat.Print(_LF("The Armoury Chest was full, so these went into your bags: {0}", string.Join(", ", moved)),
            CommandHandler.MessageTag, CommandHandler.TagColor);
        return true;
    }

    internal static unsafe HashSet<uint> GearsetItems()
    {
        RaptureGearsetModule* gearsets = RaptureGearsetModule.Instance();
        return gearsets == null ? [] : GearsetItems(gearsets);
    }

    private static unsafe HashSet<uint> GearsetItems(RaptureGearsetModule* gearsets)
    {
        HashSet<uint> ids = [];
        for (int i = 0; i < gearsets->Entries.Length; ++i)
        {
            if (!gearsets->IsValidGearset(i))
                continue;

            foreach (ref RaptureGearsetModule.GearsetItem item in gearsets->Entries[i].Items)
                // High quality ones are saved with a million on top.
                ids.Add(item.ItemId % 1_000_000);
        }

        return ids;
    }

    private static unsafe Queue<(InventoryType, ushort)> FreeBagSlots(InventoryManager* inventory)
    {
        Queue<(InventoryType, ushort)> free = [];
        for (InventoryType bag = InventoryType.Inventory1; bag <= InventoryType.Inventory4; ++bag)
        {
            InventoryContainer* container = inventory->GetInventoryContainer(bag);
            for (ushort i = 0; container != null && i < container->Size; ++i)
            {
                InventoryItem* item = container->GetInventorySlot(i);
                if (item == null || item->ItemId == 0)
                    free.Enqueue((bag, i));
            }
        }

        return free;
    }
}
