using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using Questionable.Controller.Planning;
using Questionable.Controller.Steps.Interactions;

namespace Questionable.Controller.Steps.Shared;

// Finds better gear that vendors sell for gil, company seals, tomestones or hunt currencies, for a job whose gear fell behind its level.
[RegisterSingleton]
internal sealed class GearShop(
    ShopData shopData,
    ItemOffers itemOffers,
    QuestFunctions questFunctions,
    AetheryteFunctions aetheryteFunctions,
    KnightshopperIpc knightshopper,
    BagGear bagGear,
    IDataManager dataManager,
    Configuration configuration,
    RunLog runLog,
    ILogger<GearShop> logger)
{
    private const int MainHand = 0;
    private const int RingSlot = 11;
    private const uint OneHanded = 1;
    private const uint Shield = 2;
    private const uint Waist = 6;
    private const uint TwoHanded = 13;
    // Clothes for everybody.
    private const byte NoRestriction = 1;
    private const int MaxPieces = 4;
    private const float Share = 0.1f;
    private const float UrgentShare = 0.5f;
    private static readonly TimeSpan TryAgain = TimeSpan.FromHours(6);
    private static readonly TimeSpan UrgentAgain = TimeSpan.FromHours(1);

    // Where the vendors with at least this item level are.
    private static readonly (int ItemLevel, EAetheryteLocation[] Towns)[] Regions =
    [
        (515, [EAetheryteLocation.OldSharlayan, EAetheryteLocation.RadzAtHan]),
        (645, [EAetheryteLocation.Tuliyollal, EAetheryteLocation.SolutionNine]),
        (385, [EAetheryteLocation.Crystarium, EAetheryteLocation.Eulmore]),
        (255, [EAetheryteLocation.Kugane, EAetheryteLocation.RhalgrsReach]),
        (115, [EAetheryteLocation.Ishgard]),
    ];

    // Where tomestones and hunt currencies buy gear for jobs of at least this level.
    private static readonly (int Level, EAetheryteLocation Town)[] ExchangeTowns =
    [
        (100, EAetheryteLocation.SolutionNine),
        (90, EAetheryteLocation.RadzAtHan),
        (80, EAetheryteLocation.Eulmore),
        (70, EAetheryteLocation.RhalgrsReach),
        (60, EAetheryteLocation.Idyllshire),
        (50, EAetheryteLocation.MorDhona),
    ];

    private readonly Dictionary<(ulong Character, uint ItemId), DateTime> _triedAt = [];

    internal sealed record Offer(uint ItemId, int Slot, int ItemLevel, uint Price);

    // Urgent: the item level keeps the story from going on, so every bit counts.
    // Saves: still spends no more gil than usual.
    public List<ITask> Buys(bool urgent, bool saves = false)
    {
        List<ITask> buys = Buys(urgent, urgent && !saves ? UrgentShare : Share, ItemOffers.Gil);
        foreach (uint currency in AfterGil(urgent, saves, configuration.General.BuyGearForTomestones, itemOffers.Currencies.Select(x => (x, KindOf(x)))))
        {
            if (buys.Count > 0)
                break;
            buys = Buys(urgent, share: 1, currency);
        }

        return buys;
    }

    // Poetics are for gear like this. The others are saved up for something, so only a story that can't go on gets them, the newest tomestones last.
    internal static List<uint> AfterGil(bool urgent, bool saves, bool allowed, IEnumerable<(uint Id, int Kind)> others) =>
    [
        .. urgent ? [ItemOffers.Seals] : (uint[])[],
        .. allowed ? [ItemOffers.Poetics] : (uint[])[],
        .. allowed && urgent && !saves ? others.Where(x => x.Id != ItemOffers.Poetics && x.Kind is Purchase.Hunt or Purchase.Tomestone)
            .OrderBy(x => x.Kind == Purchase.Tomestone).ThenBy(x => x.Id).Select(x => x.Id) : [],
    ];

    // Knightshopper's number for it.
    private int KindOf(uint currency) => itemOffers.For(currency).First().Knightshopper;

    // Pieces that also cost something else, such as most weapons, aren't among the offers.
    public List<ITask> TomestoneBuys()
    {
        foreach (uint currency in itemOffers.Currencies)
            if (Inventory.Count(currency, EItemQuality.NQ) > 0 && KindOf(currency) == Purchase.Tomestone &&
                Buys(urgent: true, share: 1, currency) is { Count: > 0 } buys)
                return buys;
        return [];
    }

    private List<ITask> Buys(bool urgent, float share, uint currency)
    {
        if (Purchase.Trouble.Waiting || !configuration.General.BuyGear || !knightshopper.IsReady())
            return [];

        (IEnumerable<(Item, uint)> from, long held) = currency switch
        {
            ItemOffers.Gil => (GilOffers(), Gil),
            ItemOffers.Seals => (SealOffers(Company, CompanyRanks.Rank), CompanyRanks.Seals),
            _ => (ExchangeOffers(currency), Inventory.Count(currency, EItemQuality.NQ)),
        };
        (List<Offer> offers, Dictionary<int, int> levels) = Compare(from, urgent ? UrgentAgain : TryAgain);
        List<Offer> picks = Pick(offers, x => levels[x], (long)(held * share), urgent, Math.Min(urgent ? int.MaxValue : MaxPieces, Inventory.FreeSlots() - 1));
        if (picks.Count == 0)
            return [];

        foreach (Offer pick in picks)
            Expect(pick.ItemId);

        string names = string.Join(", ", picks.Select(x => dataManager.ItemName(x.ItemId)));
        long price = picks.Sum(x => x.Price);
        logger.LogInformation("Buying better gear for {Price} of currency {Currency}: {Items}", price, currency, names);
        runLog.Add(ERunEvent.Done, currency switch
        {
            ItemOffers.Gil => _LF("Buying better gear for {0:N0} gil: {1}", price, names),
            ItemOffers.Seals => _LF("Buying better gear for {0:N0} company seals: {1}", price, names),
            _ => _LF("Buying better gear for {0:N0} {1}: {2}", price, BuyGoal.NameOf(currency), names),
        });
        int kind = KindOf(currency);
        // The first one asks for all of them, so that one trip does; the others then only buy what is still missing.
        List<(uint ItemId, int Count)> wanted = [.. picks.Select(x => (x.ItemId, Wanted(x.Slot, Inventory.Count(x.ItemId, equipped: true))))];
        List<(uint ItemId, int Count)> also = wanted[1..];
        return [.. wanted.Select((x, i) => new Purchase.BuyTask(x.ItemId, x.Count, Currency: kind, Optional: true) { Also = i == 0 ? also : [] }),
            new EquipRecommended.EquipTask()];
    }

    // Something will be in the bags soon that should be worn.
    public void Expect(uint itemId)
    {
        _triedAt[(CharacterRun.CurrentId ?? 0, itemId)] = DateTime.Now;
        bagGear.Expect(itemId);
    }

    // What of this is better than what the current job wears, the biggest gain first.
    public IEnumerable<Offer> Upgrades(IEnumerable<Item> from)
    {
        (List<Offer> offers, Dictionary<int, int> levels) = Compare(from.Select(x => (x, 0u)), TryAgain);
        return offers.Where(x => IsWorthIt(x.ItemLevel, levels[x.Slot], urgent: true)).OrderByDescending(x => x.ItemLevel - levels[x.Slot]);
    }

    // The pieces the current job can wear, and the item level it has for each of their slots.
    private unsafe (List<Offer> Offers, Dictionary<int, int> Levels) Compare(IEnumerable<(Item Item, uint Price)> from, TimeSpan again)
    {
        PlayerState* player = PlayerState.Instance();
        InventoryManager* inventory = InventoryManager.Instance();
        // Without the setting nothing would put it on.
        if (!configuration.General.EquipNewGear || player == null || inventory == null || !player->IsLoaded ||
            CombatController.CantFight((Job)player->CurrentClassJobId))
            return ([], []);

        InventoryContainer* worn = inventory->GetInventoryContainer(InventoryType.EquippedItems);
        if (worn == null || worn->Items == null)
            return ([], []);

        var items = dataManager.GetExcelSheet<Item>();
        Item? At(int slot) => worn->Items[slot].ItemId is var id and not 0 ? items.GetRowOrDefault(id) : null;
        // Without a weapon there is no telling what kind it has to be.
        if (At(MainHand) is not { } weapon)
            return ([], []);

        ulong character = CharacterRun.CurrentId ?? 0;
        DateTime now = DateTime.Now;
        Job job = (Job)player->CurrentClassJobId;
        int level = player->CurrentLevel;
        uint kind = weapon.EquipSlotCategory.RowId;
        List<Offer> offers = [.. from.Where(x => Suits(x.Item, job, level, kind))
            .Select(x => new Offer(x.Item.RowId, EquipmentSlots.For(x.Item)![0], (int)x.Item.LevelItem.RowId, x.Price))
            .Where(x => !(items.GetRowOrDefault(x.ItemId)?.IsUnique == true && Inventory.Count(x.ItemId, equipped: true) > 0))
            .Where(x => !_triedAt.TryGetValue((character, x.ItemId), out DateTime triedAt) || now - triedAt > again)];
        Dictionary<int, int> levels = offers.Select(x => x.Slot).Distinct().ToDictionary(x => x, x => BestLevel(x,
            [
                .. (x == RingSlot ? [x, x + 1] : (int[])[x]).Select(y => (int)(At(y)?.LevelItem.RowId ?? 0)),
                .. InChest(inventory, x, job, level, kind),
            ]));
        return (offers, levels);
    }

    private static unsafe long Gil => InventoryManager.Instance()->GetGil();

    private static unsafe byte Company => (byte)PlayerState.Instance()->GrandCompany;

    // The weapon comes first, then what gains the most.
    internal static List<Offer> Pick(IEnumerable<Offer> offers, Func<int, int> wornLevel, long gil, bool urgent, int most)
    {
        List<Offer> picks = [];
        foreach (IGrouping<int, Offer> slot in offers.Where(x => IsWorthIt(x.ItemLevel, wornLevel(x.Slot), urgent)).GroupBy(x => x.Slot)
                     .OrderByDescending(x => x.Key == MainHand).ThenByDescending(x => x.Max(y => y.ItemLevel) - wornLevel(x.Key)))
        {
            if (picks.Count >= most)
                break;
            if (slot.Where(x => x.Price <= gil).OrderByDescending(x => x.ItemLevel).ThenBy(x => x.Price).FirstOrDefault() is not { } pick)
                continue;

            picks.Add(pick);
            gil -= pick.Price;
        }

        return picks;
    }

    // Quests give new pieces all the time, so a little better isn't worth a trip.
    internal static bool IsWorthIt(int itemLevel, int wornLevel, bool urgent) =>
        itemLevel - wornLevel > (urgent ? 0 : Math.Max(4, wornLevel / 10));

    // Two rings are worn, so the second best one counts.
    internal static int BestLevel(int slot, IEnumerable<int> levels) =>
        levels.OrderDescending().Skip(slot == RingSlot ? 1 : 0).FirstOrDefault();

    // How many to have afterwards. The ring that is worn already can be the best one for the other hand, too.
    internal static int Wanted(int slot, int owned) => slot == RingSlot ? Math.Min(2, owned + 1) : 1;

    // What is already in the Armoury Chest doesn't have to be bought.
    private unsafe List<int> InChest(InventoryManager* inventory, int slot, Job job, int level, uint weapon)
    {
        List<int> found = [];
        if (EquipmentSlots.ArmoryFor((uint)slot + 1) is not { } section)
            return found;

        InventoryContainer* chest = inventory->GetInventoryContainer(section);
        for (int i = 0; chest != null && i < chest->Size; ++i)
        {
            InventoryItem* piece = chest->GetInventorySlot(i);
            if (piece != null && piece->ItemId != 0 && dataManager.GetExcelSheet<Item>().GetRowOrDefault(piece->ItemId) is { } item &&
                item.LevelEquip <= level && Fits(item.EquipSlotCategory.RowId, weapon) && item.ClassJobCategory.RowId != 0 &&
                item.ClassJobCategory.Value.IsJobInCategory(job))
                found.Add((int)item.LevelItem.RowId);
        }

        return found;
    }

    // Weapon: which kind the worn one is.
    internal static bool Fits(uint category, uint weapon) => category switch
    {
        OneHanded or TwoHanded => category == weapon,
        Shield => weapon == OneHanded,
        _ => category < TwoHanded && category != Waist,
    };

    private IEnumerable<(Item Item, uint Price)> GilOffers()
    {
        foreach (uint itemId in shopData.GilItems)
            if (dataManager.GetExcelSheet<Item>().GetRowOrDefault(itemId) is { PriceMid: > 0 } item && IsReachable((int)item.LevelItem.RowId) &&
                shopData.IsSoldForGil(itemId, x => questFunctions.IsQuestComplete(QuestId.FromRowId(x))))
                yield return (item, item.PriceMid);
    }

    private IEnumerable<(Item Item, uint Price)> SealOffers(byte company, byte rank)
    {
        foreach (ItemOffers.Offer offer in itemOffers.For(ItemOffers.Seals))
            if (dataManager.GetExcelSheet<Item>().GetRowOrDefault(offer.ItemId) is { } item && IsForRank(company, rank, item.GrandCompany.RowId, offer.Rank))
                yield return (item, offer.Price);
    }

    private IEnumerable<(Item Item, uint Price)> ExchangeOffers(uint currency)
    {
        foreach (ItemOffers.Offer offer in itemOffers.For(currency))
            if (offer.Yield == 1 && dataManager.GetExcelSheet<Item>().GetRowOrDefault(offer.ItemId) is { } item &&
                ExchangeTown(item.LevelEquip) is { } town && aetheryteFunctions.IsAetheryteUnlocked(town) &&
                itemOffers.IsOpen(offer, x => questFunctions.IsQuestComplete(QuestId.FromRowId(x))))
                yield return (item, offer.Price);
    }

    // Below that there is none.
    internal static EAetheryteLocation? ExchangeTown(int level) =>
        ExchangeTowns.Where(x => x.Level <= level).Select(x => (EAetheryteLocation?)x.Town).FirstOrDefault();

    // Each company only sells its own gear.
    internal static bool IsForRank(byte company, byte rank, uint itemCompany, uint neededRank) =>
        company != 0 && (itemCompany == 0 || itemCompany == company) && rank >= Math.Max(1, neededRank);

    private bool Suits(Item item, Job job, int level, uint weapon)
    {
        uint stat = dataManager.GetExcelSheet<ClassJob>().GetRow((uint)job).PrimaryStat;
        return item.LevelEquip <= level && Fits(item.EquipSlotCategory.RowId, weapon) && EquipmentSlots.For(item) is { Count: > 0 } &&
               item.EquipRestriction.RowId == NoRestriction && item.ClassJobCategory.RowId != 0 && item.ClassJobCategory.Value.IsJobInCategory(job) &&
               // Clothes for crafters can be worn by everybody.
               item.BaseParam.Any(x => x.RowId == stat);
    }

    private bool IsReachable(int itemLevel) =>
        Towns(itemLevel) is not { Length: > 0 } towns || towns.Any(aetheryteFunctions.IsAetheryteUnlocked);

    internal static EAetheryteLocation[] Towns(int itemLevel) =>
        Regions.Where(x => x.ItemLevel <= itemLevel).OrderByDescending(x => x.ItemLevel).Select(x => x.Towns).FirstOrDefault() ?? [];
}
