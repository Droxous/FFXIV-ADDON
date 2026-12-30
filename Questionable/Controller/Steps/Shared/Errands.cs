using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;
using Questionable.Controller.Planning;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;
using Quest = Questionable.Domain.Quest;

namespace Questionable.Controller.Steps.Shared;

// Buys what the next quests need while a vendor who sells it is right here. Otherwise it takes a trip there and back later.
internal static class Errands
{
    internal sealed record Need(uint ItemId, int Count);

    private const int StoryQuests = 5;
    private const float VendorRange = 60;
    private const int KeepFree = 5;
    private const float MostGil = 0.05f;
    private static readonly TimeSpan Rest = TimeSpan.FromMinutes(5);
    private static readonly BetweenQuests.Backoff Retry = new();

    // What is left to buy for this quest.
    internal static IEnumerable<Need> NeedsOf(IEnumerable<QuestSequence> sequences, byte from) => sequences.Where(x => x.Sequence >= from)
        .SelectMany(x => x.Steps)
        .Where(x => x is { InteractionType: EInteractionType.PurchaseItem, ItemId: not null, PurchaseMenu: null, SkipConditions: null, ItemQuality: not EItemQuality.HQ })
        .GroupBy(x => x.ItemId!.Value, (item, steps) => new Need(item, steps.Sum(x => Math.Max(1, x.ItemCount ?? 1))));

    internal sealed class Factory(
        StoryAhead story,
        QuestFunctions questFunctions,
        GameFunctions gameFunctions,
        IQuestGameState state,
        QuestRegistry questRegistry,
        ShopData shopData,
        KnightshopperIpc knightshopper,
        IObjectTable objectTable,
        IDataManager dataManager,
        ICondition condition,
        QuestPriorityManager priorityManager,
        ILogger<Factory> logger) : ITaskFactory
    {
        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            if (priorityManager.IsSingleRun || Retry.Waiting || Purchase.Trouble.Waiting || !knightshopper.IsReady() || knightshopper.GetBusy() != false ||
                !BetweenQuests.CanDetour(quest, step, questFunctions, condition, gameFunctions, priorityManager) || Inventory.FreeSlots() < KeepFree)
                return [];

            Dictionary<uint, uint> sold = SoldNearby();
            if (sold.Count == 0)
                return [];

            List<ITask> tasks = [.. Buys(quest, sold)];
            if (tasks.Count == 0)
                return [];

            logger.LogInformation("Buying for the next quests while here: {Tasks}", string.Join(", ", tasks));
            Retry.Rest(Rest);
            return [.. tasks, new SummonChocobo.Restocked()];
        }

        private IEnumerable<ITask> Buys(Quest quest, Dictionary<uint, uint> sold)
        {
            var items = dataManager.GetExcelSheet<Item>();
            foreach (IGrouping<uint, Need> needs in Coming(quest).SelectMany(NeedsOf).GroupBy(x => x.ItemId))
            {
                int count = needs.Sum(x => x.Count);
                if (sold.TryGetValue(needs.Key, out uint vendor) && Inventory.Count(needs.Key) < count &&
                    items.GetRowOrDefault(needs.Key) is { PriceMid: > 0 } item && (long)item.PriceMid * count <= state.Gil * MostGil)
                    yield return new Purchase.BuyTask(needs.Key, count, Optional: true, Vendor: vendor);
            }
        }

        private IEnumerable<Need> NeedsOf(ElementId id) => questRegistry.TryGetQuest(id, out Quest? quest) && !quest.Root.Disabled
            ? Errands.NeedsOf(quest.AllSequences(), questFunctions.IsQuestAccepted(id) ? questFunctions.GetQuestSequence(id) : (byte)0)
            : [];

        private IEnumerable<ElementId> Coming(Quest quest) => state.NormalQuests.Select(x => (ElementId)new QuestId(x.QuestId)).Prepend(quest.Id)
            .Concat(questFunctions.NextPriorityQuests.Where(x => x.IsAvailable).Select(x => x.QuestId))
            .Concat(story.Next().Take(StoryQuests).Select(x => x.QuestId))
            .Where(x => !questFunctions.IsQuestComplete(x)).Distinct();

        // Items by the vendor who has them.
        private Dictionary<uint, uint> SoldNearby()
        {
            Dictionary<uint, uint> sold = [];
            if (objectTable[0] is not { } player)
                return sold;

            var npcs = dataManager.GetExcelSheet<ENpcBase>();
            foreach (IGameObject npc in objectTable.Where(x => x.ObjectKind == ObjectKind.EventNpc && x.IsTargetable && Vector3.Distance(x.Position, player.Position) <= VendorRange)
                         .OrderBy(x => Vector3.Distance(x.Position, player.Position)))
                if (npcs.GetRowOrDefault(npc.BaseId) is { } data)
                    foreach (uint item in data.ENpcData.SelectMany(x => shopData.OpenGoods(x.RowId, y => questFunctions.IsQuestComplete(QuestId.FromRowId(y)))))
                        sold.TryAdd(item, npc.BaseId);
            return sold;
        }
    }
}
