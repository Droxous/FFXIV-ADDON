// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;

namespace Questionable.Controller.Steps.Interactions;

// Full bags end every quest event that gives something. Moves gear from there into the Armoury Chest.
internal static class BagRoom
{
    internal sealed record Piece(InventoryType Bag, ushort Slot, uint ItemId, InventoryType Section);

    private const int MaxPieces = 10;
    // The chest needs some room itself, for a change of gear.
    internal const int KeepFree = 3;

    // What can be sold stays: crafting quests only take their items from the bags.
    internal static bool MayMove(bool isTradable, int rarity, bool isWeapon) => !isTradable && !(isWeapon && BagGear.MayBeRelic(rarity));

    internal static List<Piece> Pick(IEnumerable<Piece> pieces, Func<InventoryType, int> freeIn) =>
    [
        .. pieces.GroupBy(x => x.Section).SelectMany(x => x.Take(Math.Max(0, freeIn(x.Key) - KeepFree))).Take(MaxPieces),
    ];

    // True when something was moved, so what was refused is worth another try.
    internal static unsafe bool Make(IDataManager dataManager)
    {
        InventoryManager* inventory = InventoryManager.Instance();
        if (inventory == null || !Configuration.Instance().Recovery.Enabled)
            return false;

        var items = dataManager.GetExcelSheet<Item>();
        List<Piece> pieces = [];
        for (InventoryType bag = InventoryType.Inventory1; bag <= InventoryType.Inventory4; ++bag)
        {
            InventoryContainer* container = inventory->GetInventoryContainer(bag);
            for (ushort i = 0; container != null && i < container->Size; ++i)
            {
                InventoryItem* item = container->GetInventorySlot(i);
                if (item != null && item->ItemId != 0 && !item->IsSymbolic && items.GetRowOrDefault(item->ItemId) is { } data &&
                    data.EquipSlotCategory.RowId is not (0 or 17) && EquipmentSlots.ArmoryFor(data.EquipSlotCategory.RowId) is { } section &&
                    MayMove(!data.IsUntradable, data.Rarity, section is InventoryType.ArmoryMainHand or InventoryType.ArmoryOffHand))
                    pieces.Add(new(bag, i, item->ItemId, section));
            }
        }

        List<string> moved = [];
        foreach (Piece piece in Pick(pieces, FreeIn))
        {
            if (EquipmentSlots.TryFindFirstEmptySlot(inventory->GetInventoryContainer(piece.Section), out ushort free) &&
                inventory->MoveItemSlot(piece.Bag, piece.Slot, piece.Section, free, a6: true) == 0)
                moved.Add(dataManager.ItemName(piece.ItemId));
        }

        if (moved.Count == 0)
            return false;

        Svc.Chat.Print(_LF("Your bags were full, so these went into the Armoury Chest: {0}", string.Join(", ", moved)),
            CommandHandler.MessageTag, CommandHandler.TagColor);
        return true;
    }

    private static unsafe int FreeIn(InventoryType section)
    {
        InventoryContainer* container = InventoryManager.Instance()->GetInventoryContainer(section);
        int free = 0;
        for (int i = 0; container != null && i < container->Size; ++i)
        {
            InventoryItem* item = container->GetInventorySlot(i);
            if (item == null || item->ItemId == 0)
                ++free;
        }

        return free;
    }
}
