// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Lumina.Excel.Sheets;
using Questionable.Controller.Steps.Shared;

namespace Questionable.Data;

// What shops sell for gil, seals, tomestones, scrips and the like.
[RegisterSingleton]
internal sealed class ItemOffers(IDataManager dataManager)
{
    internal const uint Gil = 1;
    // The seals of all three companies are listed as those of the first.
    internal const uint Seals = 20;
    private const byte TomestoneCost = 2;
    private const byte ScripCost = 3;
    private const int TestShop = 5;

    // Knightshopper: its number for the kind of currency. Yield: how many one purchase gives.
    internal sealed record Offer(uint ItemId, uint CurrencyId, int Knightshopper, uint Price, uint Yield, uint Rank = 0)
    {
        // How many of the item this much of the currency buys.
        public int Affordable(long held) => Price == 0 ? 0 : (int)Math.Min(held / Price * Yield, 9999);
    }

    // Item ids, and Knightshopper's numbers for them.
    private static readonly Dictionary<uint, int> Kinds = new()
    {
        [26807] = 0,
        [27] = 3, [10307] = 3, [26533] = 3,
        [29] = 4,
        [25] = 5, [36656] = 5,
        [33913] = 6, [33914] = 6, [41784] = 6, [41785] = 6,
        [28063] = 8,
        [45690] = 9,
    };

    // The shops name scrips by these numbers.
    private static readonly Dictionary<uint, uint> Scrips = new() { [2] = 33913, [4] = 33914, [6] = 41784, [7] = 41785 };

    internal static IEnumerable<uint> AllScrips => Scrips.Values;

    internal static uint? ScripOf(uint number) => Scrips.TryGetValue(number, out uint item) ? item : null;

    private readonly Lazy<ILookup<uint, Offer>> _offers = new(() => Read(dataManager).Distinct().ToLookup(x => x.CurrencyId));

    public IEnumerable<uint> Currencies => _offers.Value.Select(x => x.Key).Order();

    public IEnumerable<Offer> For(uint currencyId) => _offers.Value[currencyId];

    // The cheapest shop for it. Currency 0: any.
    public Offer? Find(uint itemId, uint currencyId) => _offers.Value.Where(x => currencyId == 0 || x.Key == currencyId)
        .SelectMany(x => x).Where(x => x.ItemId == itemId).OrderBy(x => x.CurrencyId).ThenBy(x => (float)x.Price / x.Yield).FirstOrDefault();

    // How much of it a character can hold. 0: no limit that matters.
    public int LimitOf(uint currencyId) => currencyId == Gil ? 0 : (int)(dataManager.GetExcelSheet<Item>().GetRowOrDefault(currencyId)?.StackSize ?? 0);

    private static IEnumerable<Offer> Read(IDataManager dataManager)
    {
        var items = dataManager.GetExcelSheet<Item>();
        foreach (GilShopItem entry in dataManager.GetSubrowExcelSheet<GilShopItem>().Flatten())
            if (items.GetRowOrDefault(entry.Item.RowId) is { RowId: > 0, PriceMid: > 0 } item)
                yield return new(item.RowId, Gil, Purchase.Gil, item.PriceMid, 1);

        foreach (GCScripShopItem entry in dataManager.GetSubrowExcelSheet<GCScripShopItem>().Flatten())
            if (entry.Item.RowId != 0 && entry.CostGCSeals > 0)
                yield return new(entry.Item.RowId, Seals, Purchase.CompanySeals, entry.CostGCSeals, 1, entry.RequiredGrandCompanyRank.RowId);

        Dictionary<uint, uint> tomestones = dataManager.GetExcelSheet<TomestonesItem>().Where(x => x.Tomestones.RowId != 0)
            .ToDictionary(x => x.Tomestones.RowId, x => x.Item.RowId);
        foreach (SpecialShop shop in dataManager.GetExcelSheet<SpecialShop>().Where(x => x.UseCurrencyType != TestShop && x.RequiredFestival.RowId == 0))
            foreach (SpecialShop.ItemStruct entry in shop.Item)
                if (Read(entry, tomestones) is { } offer)
                    yield return offer;
    }

    // Only what costs one kind of currency and gives one kind of item.
    private static Offer? Read(SpecialShop.ItemStruct entry, Dictionary<uint, uint> tomestones)
    {
        if (entry.ReceiveItems.Where(x => x.Item.RowId != 0).ToList() is not [{ ReceiveCount: > 0 } gets] ||
            entry.ItemCosts.Where(x => x.ItemCost.RowId is > 0 and < int.MaxValue).ToList() is not [{ CurrencyCost: > 0 } costs] ||
            CurrencyOf(costs.CostType, costs.ItemCost.RowId, tomestones) is not { } currency)
            return null;

        int kind = costs.CostType == TomestoneCost ? Purchase.Tomestone : Kinds[currency];
        return new(gets.Item.RowId, currency, kind, costs.CurrencyCost, gets.ReceiveCount);
    }

    internal static uint? CurrencyOf(byte costType, uint costId, IReadOnlyDictionary<uint, uint> tomestones) => costType switch
    {
        TomestoneCost => tomestones.TryGetValue(costId, out uint item) ? item : null,
        ScripCost => ScripOf(costId),
        0 when Kinds.ContainsKey(costId) => costId,
        _ => null,
    };
}
