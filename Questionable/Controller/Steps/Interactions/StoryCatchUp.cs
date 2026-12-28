using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using Questionable.Controller.Steps.Shared;

namespace Questionable.Controller.Steps.Interactions;

[RegisterSingleton]
internal sealed class StoryCatchUp(
    AutoDutyProvider autoDuty,
    TerritoryData territoryData,
    GameFunctions gameFunctions,
    TomestoneShopData tomestoneShopData,
    GearStatsCalculator gearStats,
    GearShop gearShop,
    Repair.Factory repair,
    Supplies.Factory supplies,
    Configuration configuration,
    IDataManager dataManager,
    IChatGui chatGui,
    ILogger<StoryCatchUp> logger)
{
    private const int MaxRunsWithoutGain = 5;
    private const int EarSlot = 8, NeckSlot = 9, WristSlot = 10, RingSlot = 11, OtherRingSlot = 12;
    private readonly Dictionary<(ulong Character, Job Job, uint Duty), int> _boughtAt = [];
    private readonly Dictionary<(ulong Character, Job Job, uint Duty), (int Runs, int ItemLevel, int Tomestones)> _gearRuns = [];

    public bool Enabled => configuration.Duties.CatchUpForStory && configuration.Duties.RunInstancedContentWithAutoDuty;

    internal static TerritoryData.CfcData? PickDungeon(IEnumerable<TerritoryData.CfcData> duties, int playerLevel,
        Func<uint, bool> hasSupport, Func<uint, bool> hasPath, int? itemLevel = null) =>
        duties
            .Where(x => x.ContentType == EContentType.Dungeons && x.RequiredLevel > 0 && x.RequiredLevel <= playerLevel &&
                        (itemLevel == null || x.RequiredItemLevel <= itemLevel) && hasSupport(x.Id))
            .OrderByDescending(x => x.RequiredLevel)
            .ThenByDescending(x => x.ClassJobLevelSync)
            // At the level cap this is the newest one.
            .ThenByDescending(x => x.RequiredItemLevel)
            .FirstOrDefault(x => hasPath(x.Id));

    internal sealed record Accessory(uint ItemId, int Slot, int ItemLevel);

    internal static List<uint> PickAccessories(IEnumerable<Accessory> offered, Func<int, int> wornLevel) =>
        offered.GroupBy(x => x.Slot)
            .Select(x => x.MaxBy(y => y.ItemLevel)!)
            .Where(x => x.ItemLevel > wornLevel(x.Slot))
            .Select(x => x.ItemId)
            .ToList();

    internal static bool Gained(int itemLevel, int lastItemLevel, bool upgradesLeft, int tomestones, int lastTomestones) =>
        itemLevel > lastItemLevel || upgradesLeft && tomestones > lastTomestones;

    public List<ITask>? LevelRun(string reason, int playerLevel)
    {
        if (FindDungeon(playerLevel) is not { } dungeon)
        {
            logger.LogInformation("No dungeon to level in at level {Level}", playerLevel);
            return null;
        }

        chatGui.Print(_LF("{0}: running '{1}' with AutoDuty to catch up.", reason, dungeon.Name),
            CommandHandler.MessageTag, CommandHandler.TagColor);
        return [.. repair.BeforeDungeon(), .. supplies.CreateTasks(), new Duty.StartAutoDutyTask(dungeon.Id, Duty.Mode.Support), new EquipRecommended.EquipTask()];
    }

    internal TerritoryData.CfcData? FindDungeon(int playerLevel, Func<uint, bool>? avoid = null) =>
        PickDungeon(territoryData.AllCfcs, playerLevel,
            x => territoryData.HasDutySupport(x) && IsUnlocked(x) && avoid?.Invoke(x) != true, autoDuty.HasPath, ItemLevel());

    // From the newest to the oldest.
    internal static IEnumerable<TerritoryData.CfcData> AtLevel(IEnumerable<TerritoryData.CfcData> duties, int level, int? itemLevel) =>
        duties.Where(x => x.ContentType == EContentType.Dungeons && x.RequiredLevel == level && (itemLevel == null || x.RequiredItemLevel <= itemLevel))
            .OrderByDescending(x => x.RequiredItemLevel).ThenByDescending(x => x.Id);

    internal TerritoryData.CfcData? FindNewest(int level, Func<uint, bool> avoid) =>
        AtLevel(territoryData.AllCfcs, level, ItemLevel())
            .FirstOrDefault(x => territoryData.HasDutySupport(x.Id) && !avoid(x.Id) && IsUnlocked(x.Id) && autoDuty.HasPath(x.Id));

    // AutoDuty keeps clicking forever on a duty that Duty Support doesn't list yet.
    internal bool IsUnlocked(uint cfcId) =>
        gameFunctions.CfcToContentId.TryGetValue(cfcId, out uint contentId) && UIState.IsInstanceContentUnlocked(contentId);

    public List<ITask>? GearUp(TerritoryData.CfcData duty, int playerLevel, short itemLevel)
    {
        string reason = _LF("'{0}' needs item level {1} (you have {2})", duty.Name, duty.RequiredItemLevel, itemLevel);
        int tomestones = Tomestones();
        // Another character or job starts with its own gear.
        var key = (CharacterRun.CurrentId ?? 0, CurrentJob, duty.Id);
        List<ITask> buys = AccessoryBuys(playerLevel);
        if (buys.Count > 0 && _boughtAt.GetValueOrDefault(key, -1) != tomestones)
        {
            _boughtAt[key] = tomestones;
            chatGui.Print(_LF("{0}: buying {1} accessories with tomestones.", reason, buys.Count),
                CommandHandler.MessageTag, CommandHandler.TagColor);
            return [.. buys, new EquipRecommended.EquipTask(), new Replan()];
        }

        // A shop takes minutes, a dungeon half an hour.
        if (gearShop.Buys(urgent: true) is { Count: > 0 } shopping)
        {
            chatGui.Print(_LF("{0}: buying better gear with gil.", reason), CommandHandler.MessageTag, CommandHandler.TagColor);
            return [.. shopping, new Replan()];
        }

        (int runs, int lastItemLevel, int lastTomestones) = _gearRuns.GetValueOrDefault(key, (0, itemLevel, tomestones));
        if (Gained(itemLevel, lastItemLevel, buys.Count > 0, tomestones, lastTomestones))
            runs = 0;
        if (runs >= MaxRunsWithoutGain)
            return null;

        if (LevelRun(reason, playerLevel) is not { } run)
            return null;

        _gearRuns[key] = (runs + 1, itemLevel, tomestones);
        return [.. run, new Replan()];
    }

    public short? ItemLevel() => Duty.StartAutoDutyExecutor.GetItemLevel(gearStats);

    private static unsafe Job CurrentJob => (Job)PlayerState.Instance()->CurrentClassJobId;

    private unsafe int Tomestones()
    {
        InventoryManager* inventory = InventoryManager.Instance();
        return inventory == null
            ? 0
            : dataManager.GetExcelSheet<TomestonesItem>()
                .Where(x => x.Item.RowId != 0)
                .Sum(x => inventory->GetInventoryItemCount(x.Item.RowId));
    }

    private unsafe List<ITask> AccessoryBuys(int playerLevel)
    {
        Job job = CurrentJob;
        InventoryContainer* equipped = InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
        if (equipped == null)
            return [];

        var items = dataManager.GetExcelSheet<Item>();
        List<Accessory> offered = [];
        foreach (uint itemId in tomestoneShopData.Items)
        {
            if (items.GetRowOrDefault(itemId) is not { } item || item.LevelEquip > playerLevel ||
                item.ClassJobCategory.RowId == 0 || !item.ClassJobCategory.Value.IsJobInCategory(job) ||
                AccessorySlot(item) is not { } slot)
                continue;
            offered.Add(new(itemId, slot, (int)item.LevelItem.RowId));
        }

        int WornLevel(int slot)
        {
            int Level(int i) => equipped->Items[i].ItemId is var id and not 0
                ? (int)(items.GetRowOrDefault(id)?.LevelItem.RowId ?? 0)
                : 0;
            return slot == RingSlot ? Math.Min(Level(RingSlot), Level(OtherRingSlot)) : Level(slot);
        }

        return [.. PickAccessories(offered, WornLevel)
            .Select(x => new Purchase.BuyTask(x, 1, EItemQuality.Any, Purchase.Tomestone, Optional: true))];
    }

    private static int? AccessorySlot(Item item) => item.EquipSlotCategory.ValueNullable switch
    {
        { Ears: > 0 } => EarSlot,
        { Neck: > 0 } => NeckSlot,
        { Wrists: > 0 } => WristSlot,
        { FingerL: > 0 } or { FingerR: > 0 } => RingSlot,
        _ => null,
    };

    internal sealed record Replan : ITask
    {
        public override string ToString() => "CatchUpReplan";
    }

    internal sealed class ReplanExecutor : TaskExecutor<Replan>
    {
        protected override bool Start() => true;
        public override ETaskResult Update() => ETaskResult.RetryStep;
        public override bool ShouldInterruptOnDamage() => false;
    }
}
