// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace Questionable.Controller.Steps.Interactions;

// The game only recommends gear from the Armoury Chest. Moves better pieces from the bags there, so it can pick them.
[RegisterSingleton]
internal sealed class BagGear(IDataManager dataManager, ICondition condition, Configuration configuration, ILogger<BagGear> logger)
{
    private sealed record Piece(InventoryType Bag, ushort Slot, uint ItemId, InventoryType Section, int ItemLevel);

    private const int MaxTries = 2;
    // Pieces the game doesn't want after all, for example because of their race.
    private readonly Dictionary<(ulong Character, uint Job, uint ItemId), int> _tries = [];

    // Just bought to be worn.
    private readonly HashSet<uint> _expected = [];

    public void Expect(uint itemId) => _expected.Add(itemId);

    // Finished relics are purple, unfinished ones white. A quest may want one handed in, which doesn't work while it's worn.
    internal static bool MayBeRelic(int rarity) => rarity is 1 or >= 4;

    public bool HasBetter => Find().Count > 0;

    // What can still be sold is left alone, since wearing it binds it to the character.
    internal static bool IsBetter(bool isTradable, int rarity, bool isWeapon, int level, int playerLevel, int itemLevel, int wornLevel) =>
        !isTradable && !(isWeapon && MayBeRelic(rarity)) && level <= playerLevel && itemLevel > wornLevel;

    public unsafe bool Fetch()
    {
        bool moved = false;
        foreach (Piece piece in Find())
        {
            InventoryManager* inventory = InventoryManager.Instance();
            if (!EquipmentSlots.TryFindFirstEmptySlot(inventory->GetInventoryContainer(piece.Section), out ushort free))
                continue;

            int result = inventory->MoveItemSlot(piece.Bag, piece.Slot, piece.Section, free, a6: true);
            logger.LogInformation("Moving {Item} (item level {ItemLevel}) from the bags to {Section}: {Result}",
                dataManager.ItemName(piece.ItemId), piece.ItemLevel, piece.Section, result);
            var key = KeyOf(piece.ItemId);
            _tries[key] = _tries.GetValueOrDefault(key) + 1;
            moved |= result == 0;
        }

        return moved;
    }

    private static unsafe (ulong, uint, uint) KeyOf(uint itemId) =>
        (PlayerState.Instance()->ContentId, PlayerState.Instance()->CurrentClassJobId, itemId);

    // The best one for each section of the chest that has room.
    private unsafe List<Piece> Find()
    {
        PlayerState* player = PlayerState.Instance();
        InventoryManager* inventory = InventoryManager.Instance();
        if (!configuration.General.EquipNewGear || player == null || inventory == null || !player->IsLoaded ||
            // The game refuses to move gear while it's busy.
            condition.Any(ConditionFlag.InCombat, ConditionFlag.BoundByDuty, ConditionFlag.OccupiedInEvent, ConditionFlag.OccupiedInQuestEvent,
                ConditionFlag.OccupiedInCutSceneEvent, ConditionFlag.Casting, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51))
            return [];

        Job job = (Job)player->CurrentClassJobId;
        // Crafters and gatherers carry what they made for others.
        if (CombatController.CantFight(job))
            return [];

        InventoryContainer* worn = inventory->GetInventoryContainer(InventoryType.EquippedItems);
        if (worn == null || worn->Items == null)
            return [];

        var items = dataManager.GetExcelSheet<Item>();
        int LevelAt(ushort slot) => worn->Items[slot].ItemId is var id and not 0 ? (int)(items.GetRowOrDefault(id)?.LevelItem.RowId ?? 0) : 0;

        List<Piece> found = [];
        for (InventoryType bag = InventoryType.Inventory1; bag <= InventoryType.Inventory4; ++bag)
        {
            InventoryContainer* container = inventory->GetInventoryContainer(bag);
            for (ushort i = 0; container != null && i < container->Size; ++i)
            {
                InventoryItem* piece = container->GetInventorySlot(i);
                if (piece == null || piece->ItemId == 0 || piece->IsSymbolic || items.GetRowOrDefault(piece->ItemId) is not { } item ||
                    item.EquipSlotCategory.RowId is 0 or 17 || EquipmentSlots.ArmoryFor(item.EquipSlotCategory.RowId) is not { } section ||
                    EquipmentSlots.For(item) is not { } slots || item.ClassJobCategory.RowId == 0 || !item.ClassJobCategory.Value.IsJobInCategory(job) ||
                    !IsBetter(!item.IsUntradable && !_expected.Contains(item.RowId), item.Rarity,
                        section is InventoryType.ArmoryMainHand or InventoryType.ArmoryOffHand && !_expected.Contains(item.RowId),
                        item.LevelEquip, player->CurrentLevel, (int)item.LevelItem.RowId, slots.Min(LevelAt)) ||
                    _tries.GetValueOrDefault(KeyOf(item.RowId)) >= MaxTries)
                    continue;

                InventoryContainer* chest = inventory->GetInventoryContainer(section);
                if (chest != null && EquipmentSlots.TryFindFirstEmptySlot(chest, out _))
                    found.Add(new(bag, i, item.RowId, section, (int)item.LevelItem.RowId));
            }
        }

        return [.. found.GroupBy(x => x.Section).Select(x => x.MaxBy(y => y.ItemLevel)!)];
    }
}
