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
    QuestFunctions questFunctions,
    IQuestCatalog questCatalog,
    QuestPriorityManager priorityManager,
    RunLog runLog,
    FailedDuties failedDuties,
    Configuration configuration,
    IDataManager dataManager,
    IChatGui chatGui,
    ILogger<StoryCatchUp> logger)
{
    private const int MaxRunsWithoutGain = 5;
    private const int MaxQuestTries = 2;
    private static readonly TimeSpan SwitchWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan OpenAgain = TimeSpan.FromHours(1);
    // After that it looks again at what is possible.
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(5);
    // One gives up to five pieces.
    private const int RoomForCoffer = 5;
    private const int EarSlot = 8, NeckSlot = 9, WristSlot = 10, RingSlot = 11, OtherRingSlot = 12;
    private readonly Dictionary<(ulong Character, Job Job, uint Duty), int> _boughtAt = [];
    private readonly Dictionary<(ulong Character, ElementId Quest), int> _questTries = [];
    private readonly Dictionary<(ulong Character, uint Item), DateTime> _openedAt = [];
    private string? _toldWhy;
    private (uint Duty, DateTime At)? _toldRetry;
    private readonly Dictionary<(ulong Character, Job Job, uint Duty), (int Runs, int ItemLevel, int Tomestones)> _gearRuns = [];

    // Only for the dungeons and what costs a lot. Class quests and small buys don't need it.
    public bool Enabled => configuration.Duties.CatchUpForStory && configuration.Duties.RunInstancedContentWithAutoDuty;

    internal static TerritoryData.CfcData? PickDungeon(IEnumerable<TerritoryData.CfcData> duties, int playerLevel,
        Func<uint, bool> hasSupport, Func<uint, bool> hasPath, int? itemLevel = null) =>
        ForLevel(duties, playerLevel, itemLevel)
            .Where(x => hasSupport(x.Id))
            .OrderByDescending(x => x.RequiredLevel)
            .ThenByDescending(x => x.ClassJobLevelSync)
            // At the level cap this is the newest one.
            .ThenByDescending(x => x.RequiredItemLevel)
            .FirstOrDefault(x => hasPath(x.Id));

    // The one that failed longest ago.
    internal static TerritoryData.CfcData? PickRetry(IEnumerable<TerritoryData.CfcData> duties, int playerLevel,
        Func<uint, DateTime?> failedAt, Func<uint, bool> canRun, int? itemLevel = null) =>
        ForLevel(duties, playerLevel, itemLevel)
            .Where(x => failedAt(x.Id) != null)
            .OrderBy(x => failedAt(x.Id))
            .ThenByDescending(x => x.RequiredLevel)
            .FirstOrDefault(x => canRun(x.Id));

    private static IEnumerable<TerritoryData.CfcData> ForLevel(IEnumerable<TerritoryData.CfcData> duties, int playerLevel, int? itemLevel) =>
        duties.Where(x => x.ContentType == EContentType.Dungeons && x.RequiredLevel > 0 && x.RequiredLevel <= playerLevel &&
                          (itemLevel == null || x.RequiredItemLevel <= itemLevel));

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
            if (FindRetry(playerLevel) is not { } retry)
            {
                logger.LogInformation("No dungeon to level in at level {Level}", playerLevel);
                return null;
            }

            dungeon = retry.Duty;
            if (retry.At - DateTime.Now is var left && left > TimeSpan.Zero)
            {
                if (_toldRetry != (dungeon.Id, retry.At))
                {
                    _toldRetry = (dungeon.Id, retry.At);
                    string text = _LF("{0}: every dungeon to catch up in just failed. '{1}' gets another try at {2}.", reason, dungeon.Name,
                        retry.At.ToString("t", CultureInfo.CurrentCulture));
                    runLog.Add(ERunEvent.Waiting, text);
                    chatGui.Print(text, CommandHandler.MessageTag, CommandHandler.TagColor);
                }

                // Whoever asked for it asks again after the pause.
                return [new WaitAtEnd.WaitDelay(left < LongestPause ? left : LongestPause) { InterruptOnDamage = true }];
            }
        }

        chatGui.Print(_LF("{0}: running '{1}' with AutoDuty to catch up.", reason, dungeon.Name),
            CommandHandler.MessageTag, CommandHandler.TagColor);
        return [.. repair.BeforeDungeon(), .. supplies.CreateTasks(), new Duty.StartAutoDutyTask(dungeon.Id, Duty.Mode.Support), new EquipRecommended.EquipTask()];
    }

    internal TerritoryData.CfcData? FindDungeon(int playerLevel, Func<uint, bool>? avoid = null) =>
        PickDungeon(territoryData.AllCfcs, playerLevel,
            x => CanRun(x) && !failedDuties.Rests(x, DateTime.Now) && avoid?.Invoke(x) != true, autoDuty.HasPath, ItemLevel());

    // For when only dungeons are left that just failed: which one comes next, and when. FailedAt: failures that only the caller knows.
    internal (TerritoryData.CfcData Duty, DateTime At)? FindRetry(int playerLevel, Func<uint, DateTime?>? failedAt = null)
    {
        DateTime? At(uint x) => failedAt?.Invoke(x) is { } own && !(failedDuties.FailedAt(x) > own) ? own : failedDuties.FailedAt(x);
        return PickRetry(territoryData.AllCfcs, playerLevel, At, x => CanRun(x) && autoDuty.HasPath(x), ItemLevel()) is { } duty
            ? (duty, At(duty.Id)!.Value + FailedDuties.RetryWait)
            : null;
    }

    private bool CanRun(uint cfcId) =>
        territoryData.HasDutySupport(cfcId) && IsUnlocked(cfcId) && !configuration.Duties.BlacklistedDutyCfcIds.Contains(cfcId);

    // From the newest to the oldest.
    internal static IEnumerable<TerritoryData.CfcData> AtLevel(IEnumerable<TerritoryData.CfcData> duties, int level, int? itemLevel) =>
        duties.Where(x => x.ContentType == EContentType.Dungeons && x.RequiredLevel == level && (itemLevel == null || x.RequiredItemLevel <= itemLevel))
            .OrderByDescending(x => x.RequiredItemLevel).ThenByDescending(x => x.Id);

    internal TerritoryData.CfcData? FindNewest(int level, Func<uint, bool> avoid) =>
        AtLevel(territoryData.AllCfcs, level, ItemLevel())
            .FirstOrDefault(x => CanRun(x.Id) && !failedDuties.Rests(x.Id, DateTime.Now) && !avoid(x.Id) && autoDuty.HasPath(x.Id));

    // When the first of them may run again. Null: none of them rests.
    internal DateTime? NewestRestsUntil(int level, Func<uint, bool> avoid) =>
        AtLevel(territoryData.AllCfcs, level, ItemLevel())
            .Where(x => failedDuties.Rests(x.Id, DateTime.Now) && CanRun(x.Id) && !avoid(x.Id) && autoDuty.HasPath(x.Id))
            .Min(x => failedDuties.RestsUntil(x.Id));

    // AutoDuty keeps clicking forever on a duty that Duty Support doesn't list yet.
    internal bool IsUnlocked(uint cfcId) =>
        gameFunctions.CfcToContentId.TryGetValue(cfcId, out uint contentId) && UIState.IsInstanceContentUnlocked(contentId);

    // Class quests give experience and gear, and take less time than a dungeon.
    public List<ITask>? ClassQuestFirst(IQuestInfo story, string reason)
    {
        // The player asked for this one quest.
        if (!story.IsMainScenarioQuest || priorityManager.IsSingleRun)
            return null;

        questFunctions.StoryNeedsGear = story.QuestId;
        if (questFunctions.GetClassQuestFirst(story.QuestId) is not { } quest)
        {
            string? why = questFunctions.WhyNoClassQuest();
            if (why != null && why != _toldWhy)
                runLog.Add(ERunEvent.Skipped, why);
            _toldWhy = why;
            return null;
        }

        var key = (CharacterRun.CurrentId ?? 0, quest);
        int tries = _questTries.GetValueOrDefault(key);
        if (tries >= MaxQuestTries)
            return null;

        _questTries[key] = tries + 1;
        string text = _LF("{0}: doing '{1}' first.", reason, questCatalog.GetQuestInfo(quest).Name);
        runLog.Add(ERunEvent.Rerouted, text);
        chatGui.Print(text, CommandHandler.MessageTag, CommandHandler.TagColor);
        // The controller changes to it in the meantime.
        return [new WaitAtStart.WaitDelay(SwitchWait), new Replan()];
    }

    // The gear from class quests comes in coffers, which stay closed otherwise.
    internal List<ITask> Coffers()
    {
        ulong character = CharacterRun.CurrentId ?? 0;
        List<uint> coffers = [.. questCatalog.GetKnownClassJobQuests(CurrentJob).SelectMany(x => x.ItemRewards)
            .Where(x => x.Type == EItemRewardType.Coffer && Inventory.Count(x.ItemId) > 0 &&
                        !(_openedAt.TryGetValue((character, x.ItemId), out DateTime at) && DateTime.Now - at < OpenAgain))
            .Select(x => x.ItemId).Distinct()];
        if (coffers.Count == 0 || Inventory.FreeSlots() < RoomForCoffer)
            return [];

        foreach (uint coffer in coffers)
            _openedAt[(character, coffer)] = DateTime.Now;
        return [new MountStep.UnmountTask(), .. coffers.Select(x => new UseItem.UseOnSelf(null, x, [])),
            new WaitAtEnd.WaitDelay(), new EquipRecommended.EquipTask()];
    }

    // Runs: whether it may run dungeons for it.
    public List<ITask>? GearUp(IQuestInfo quest, TerritoryData.CfcData duty, int playerLevel, short itemLevel, bool runs)
    {
        string reason = _LF("'{0}' needs item level {1} (you have {2})", duty.Name, duty.RequiredItemLevel, itemLevel);
        if (Coffers() is { Count: > 0 } coffers)
            return [.. coffers, new Replan()];
        if (ClassQuestFirst(quest, reason) is { } classQuest)
            return classQuest;

        if (!runs)
            return Shop(reason);

        int tomestones = Tomestones();
        // Another character or job starts with its own gear.
        var key = (CharacterRun.CurrentId ?? 0, CurrentJob, duty.Id);
        List<ITask> buys = Enabled ? AccessoryBuys(playerLevel) : [];
        if (buys.Count > 0 && _boughtAt.GetValueOrDefault(key, -1) != tomestones)
        {
            _boughtAt[key] = tomestones;
            chatGui.Print(_LF("{0}: buying {1} accessories with tomestones.", reason, buys.Count),
                CommandHandler.MessageTag, CommandHandler.TagColor);
            return [.. buys, new EquipRecommended.EquipTask(), new Replan()];
        }

        // A shop takes minutes, a dungeon half an hour.
        if (Shop(reason) is { } shopping)
            return shopping;

        (int tries, int lastItemLevel, int lastTomestones) = _gearRuns.GetValueOrDefault(key, (0, itemLevel, tomestones));
        if (Gained(itemLevel, lastItemLevel, buys.Count > 0, tomestones, lastTomestones))
            tries = 0;
        if (tries >= MaxRunsWithoutGain)
            return null;

        if (LevelRun(reason, playerLevel) is not { } run)
            return null;

        // A pause before the next one is no run.
        if (run.OfType<Duty.StartAutoDutyTask>().Any())
            _gearRuns[key] = (tries + 1, itemLevel, tomestones);
        return [.. run, new Replan()];
    }

    private List<ITask>? Shop(string reason)
    {
        if (gearShop.Buys(urgent: true, saves: !Enabled) is not { Count: > 0 } shopping)
            return null;

        chatGui.Print(_LF("{0}: buying better gear.", reason), CommandHandler.MessageTag, CommandHandler.TagColor);
        return [.. shopping, new Replan()];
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
