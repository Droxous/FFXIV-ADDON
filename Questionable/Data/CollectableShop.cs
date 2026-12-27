// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Lumina.Excel.Sheets;

namespace Questionable.Data;

// What the collectable appraisers take, and for which scrips.
[RegisterSingleton]
internal sealed class CollectableShop(IDataManager dataManager, ItemOffers offers)
{
    private const uint ShopId = 3866626;

    // Minimum: below this collectability they don't take it.
    internal sealed record Entry(Job Job, uint ItemId, string Name, int Level, uint ScripId, int Reward, int Minimum, int Stars);

    // Quest: they only trade after it.
    internal sealed record Appraiser(uint TerritoryId, Vector3 Position, uint DataId, ushort Quest);

    internal static readonly IReadOnlyList<Appraiser> Appraisers =
    [
        new(478, new(-18.29f, 206.521f, 45.1241f), 1012300, 2098),
        new(156, new(50.3443f, 31.1418f, -737.427f), 1013396, 2095),
    ];

    private readonly Lazy<ILookup<Job, Entry>> _entries = new(() => Read(dataManager).ToLookup(x => x.Job));

    // Best first. Scrip 0: any.
    public IEnumerable<Entry> For(Job job, int level, uint scripId) =>
        Sort(_entries.Value[job].Where(x => x.Level <= level && (scripId == 0 || x.ScripId == scripId)));

    // A higher level gives more. Those with stars are hard to make.
    internal static IEnumerable<Entry> Sort(IEnumerable<Entry> entries) =>
        entries.OrderBy(x => x.Stars).ThenByDescending(x => x.Level).ThenByDescending(x => x.Reward);

    public int LimitOf(uint scripId) => offers.LimitOf(scripId);

    // Good enough ones in the bags.
    public static int Held(Entry entry) => Inventory.CountCollectables(entry.ItemId, entry.Minimum);

    private static IEnumerable<Entry> Read(IDataManager dataManager)
    {
        if (dataManager.GetExcelSheet<CollectablesShop>().GetRowOrDefault(ShopId) is not { } shop)
            yield break;

        var items = dataManager.GetSubrowExcelSheet<CollectablesShopItem>();
        for (int i = 0; i < shop.ShopItems.Count; i++)
        {
            if (!items.TryGetRow(shop.ShopItems[i].RowId, out var entries))
                continue;

            foreach (CollectablesShopItem entry in entries)
                if (entry is { Item.RowId: > 0, RequiredQuest.RowId: 0, CollectablesShopRefine.ValueNullable: { LowCollectability: > 0 } refine } &&
                    entry.CollectablesShopRewardScrip.ValueNullable is { } reward && ItemOffers.ScripOf(reward.Currency) is { } scrip)
                    yield return new((Job)((int)Job.CRP + i), entry.Item.RowId, dataManager.ItemName(entry.Item.RowId), entry.LevelMin, scrip,
                        reward.HighReward, refine.LowCollectability, entry.Stars);
        }
    }
}
