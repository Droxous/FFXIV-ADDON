// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Objects.SubKinds;
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;
using Questionable.Controller.Steps.Common;
using Quest = Questionable.Domain.Quest;

namespace Questionable.Controller.Steps.Shared;

// Buys what is needed to survive: healing potions, and gear when the worn one is far behind.
internal static class Supplies
{
    internal const int RefillBelow = 3;
    private const int RefillTo = 15;
    private const int FromLevel = 10;
    // Potions from vendors hardly help at high levels.
    private const float Useful = 0.08f;
    private const float MostGil = 0.1f;
    private static readonly TimeSpan Rest = TimeSpan.FromMinutes(45);
    private static readonly BetweenQuests.Backoff Retry = new();

    internal sealed record Sold(PotionData.Potion Potion, uint Price);

    internal sealed class Factory(
        Configuration configuration,
        QuestFunctions questFunctions,
        GameFunctions gameFunctions,
        PotionData potions,
        ShopData shopData,
        GearShop gearShop,
        KnightshopperIpc knightshopper,
        IObjectTable objectTable,
        IDataManager dataManager,
        ICondition condition,
        QuestPriorityManager priorityManager,
        ILogger<Factory> logger) : ITaskFactory
    {
        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            if (priorityManager.IsSingleRun || Retry.Waiting ||
                !BetweenQuests.CanDetour(quest, step, questFunctions, condition, gameFunctions, priorityManager))
                return [];

            List<ITask> tasks = CreateTasks();
            return tasks.Count == 0 ? [] : [.. tasks, new SummonChocobo.Restocked()];
        }

        public List<ITask> CreateTasks()
        {
            if (Retry.Waiting || Purchase.Trouble.Waiting || objectTable[0] is not IPlayerCharacter { MaxHp: > 0 } player || player.Level < FromLevel ||
                CombatController.CantFight((Job)player.ClassJob.RowId) || !knightshopper.IsReady() || knightshopper.GetBusy() != false)
                return [];

            List<ITask> tasks = [.. Potions(player.MaxHp), .. gearShop.Buys(urgent: false)];
            // Also when nothing is needed, since looking through all shops takes a moment.
            Retry.Rest(tasks.Count > 0 ? Rest : TimeSpan.FromMinutes(5));
            return tasks;
        }

        private unsafe List<ITask> Potions(uint maxHealth)
        {
            InventoryManager* inventory = InventoryManager.Instance();
            if (!configuration.General.UsePotions || !configuration.General.BuyPotions || inventory == null)
                return [];

            var items = dataManager.GetExcelSheet<Item>();
            IEnumerable<Sold> sold = potions.All
                .Where(x => x.Item < PotionData.HighQuality && !Purchase.NoWay.Contains(x.Item, DateTime.Now) && shopData.IsSoldForGil(x.Item, y => questFunctions.IsQuestComplete(QuestId.FromRowId(y))))
                .Select(x => new Sold(x, items.GetRowOrDefault(x.Item)?.PriceMid ?? 0));
            if (Choose(sold, maxHealth, inventory->GetGil()) is not { } potion ||
                !IsLow(potions.All.Select(x => (PotionData.Restored(x, maxHealth), PotionData.CountOf(x))), PotionData.Restored(potion, maxHealth)))
                return [];

            logger.LogInformation("Buying {Count} of {Potion}", RefillTo, potion.Item);
            return [new Purchase.BuyTask(potion.Item, RefillTo, Optional: true)];
        }
    }

    // The best one that isn't a waste of gil.
    internal static PotionData.Potion? Choose(IEnumerable<Sold> sold, uint maxHealth, long gil) =>
        sold.Where(x => x.Price > 0 && x.Price * RefillTo <= gil * MostGil && PotionData.Restored(x.Potion, maxHealth) >= maxHealth * Useful)
            .OrderByDescending(x => PotionData.Restored(x.Potion, maxHealth)).ThenBy(x => x.Price)
            .FirstOrDefault()?.Potion;

    // Those that restore much less than the one from the shop don't count.
    internal static bool IsLow(IEnumerable<(uint Restored, int Count)> owned, uint best) =>
        owned.Where(x => x.Restored * 2 >= best).Sum(x => x.Count) < RefillBelow;
}
