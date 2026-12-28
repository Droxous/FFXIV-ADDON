// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Lumina.Excel.Sheets;

namespace Questionable.Data;

// Everything that gives back health at once.
[RegisterSingleton]
internal sealed class PotionData(IDataManager dataManager)
{
    // High quality items count as their own ids.
    internal const uint HighQuality = 1_000_000;
    private const uint RestoresHealth = 847;

    internal sealed record Potion(uint Item, float Share, uint Most);

    private readonly Lazy<List<Potion>> _all = new(() => Find(dataManager));

    public IReadOnlyList<Potion> All => _all.Value;

    // A share of all health, but never more than the potion's limit.
    internal static uint Restored(Potion potion, uint maxHealth) => Math.Min((uint)(maxHealth * potion.Share), potion.Most);

    internal static int CountOf(Potion potion) =>
        Inventory.Count(potion.Item % HighQuality, potion.Item > HighQuality ? EItemQuality.HQ : EItemQuality.NQ, armoury: false);

    private static List<Potion> Find(IDataManager dataManager)
    {
        List<Potion> found = [];
        foreach (Item item in dataManager.GetExcelSheet<Item>())
            if (item.ItemAction.ValueNullable is { } action && action.Action.RowId == RestoresHealth)
            {
                found.Add(new(item.RowId, action.Data[0] / 100f, action.Data[1]));
                if (item.CanBeHq)
                    found.Add(new(item.RowId + HighQuality, action.DataHQ[0] / 100f, action.DataHQ[1]));
            }

        return found;
    }
}
