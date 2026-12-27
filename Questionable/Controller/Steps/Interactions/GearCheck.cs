// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace Questionable.Controller.Steps.Interactions;

// Knows whether there may be better gear to put on: a new piece, a new level or another job.
[RegisterSingleton]
internal sealed class GearCheck
{
    internal sealed record State(ulong Character, byte Job, short Level, long Pieces);

    private static readonly InventoryType[] Places =
    [
        InventoryType.EquippedItems, InventoryType.ArmoryMainHand, InventoryType.ArmoryOffHand, InventoryType.ArmoryHead,
        InventoryType.ArmoryBody, InventoryType.ArmoryHands, InventoryType.ArmoryLegs, InventoryType.ArmoryFeets,
        InventoryType.ArmoryEar, InventoryType.ArmoryNeck, InventoryType.ArmoryWrist, InventoryType.ArmoryRings,
    ];

    private State? _checked;

    public bool IsDue => Now() is { } now && now != _checked;

    public void Done() => _checked = Now() ?? _checked;

    // Putting a piece on only moves it, so that must not count as a change.
    internal static long Sum(IEnumerable<uint> items)
    {
        long sum = 0;
        foreach (uint item in items)
            unchecked
            {
                sum += (item + 1L) * (item + 1L) * 31 + item;
            }

        return sum;
    }

    // High quality ones count as other items, like in the game's gear sets.
    internal static uint IdOf(in InventoryItem item) =>
        item.ItemId != 0 && (item.Flags & InventoryItem.ItemFlags.HighQuality) != 0 ? item.ItemId + 1_000_000 : item.ItemId;

    private static unsafe State? Now()
    {
        PlayerState* player = PlayerState.Instance();
        InventoryManager* inventory = InventoryManager.Instance();
        if (player == null || inventory == null || !player->IsLoaded)
            return null;

        List<uint> items = [];
        foreach (InventoryType place in Places)
        {
            InventoryContainer* container = inventory->GetInventoryContainer(place);
            if (container == null || container->Items == null)
                return null;
            foreach (ref readonly InventoryItem item in new ReadOnlySpan<InventoryItem>(container->Items, container->Size))
                if (item.ItemId != 0)
                    items.Add(IdOf(item));
        }

        return new(player->ContentId, player->CurrentClassJobId, player->CurrentLevel, Sum(items));
    }
}
