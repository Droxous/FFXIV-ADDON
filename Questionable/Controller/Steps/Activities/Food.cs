using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using Lumina.Excel.Sheets;

namespace Questionable.Controller.Steps.Activities;

// Food gives a bit more EXP for every kill and craft.
internal static class Food
{
    private const uint Meal = 46;
    private const uint WellFed = 48;
    private const uint HighQuality = 1_000_000;
    private static readonly TimeSpan AlmostOver = TimeSpan.FromMinutes(5);

    internal sealed record Task(uint ItemId) : ITask
    {
        // Goes on hungry when it doesn't work.
        public bool Optional { get; init; }

        public override string ToString() => $"Eat({ItemId})";
    }

    internal static bool IsNeeded(uint itemId) => itemId != 0 && Inventory.Count(itemId, armoury: false) > 0 && TimeLeft() < AlmostOver;

    // The food in the bags, for picking one.
    internal static unsafe List<uint> InBags(IDataManager dataManager)
    {
        HashSet<uint> found = [];
        InventoryManager* inventory = InventoryManager.Instance();
        if (inventory == null)
            return [];

        foreach (InventoryType bag in (InventoryType[])[InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4])
        {
            InventoryContainer* container = inventory->GetInventoryContainer(bag);
            for (int i = 0; container != null && i < container->Size; i++)
                if (container->GetInventorySlot(i) is var slot && slot != null && slot->ItemId != 0)
                    found.Add(slot->ItemId);
        }

        return [.. found.Where(x => dataManager.GetExcelSheet<Item>().GetRowOrDefault(x)?.ItemUICategory.RowId == Meal)];
    }

    private static unsafe TimeSpan TimeLeft()
    {
        BattleChara* player = FFXIVClientStructs.FFXIV.Client.Game.Control.Control.GetLocalPlayer();
        if (player == null)
            return TimeSpan.MaxValue;

        StatusManager* statuses = player->GetStatusManager();
        int index = statuses->GetStatusIndex(WellFed);
        return index < 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Abs(statuses->GetRemainingTime(index)));
    }

    internal sealed class Executor(GameFunctions gameFunctions, MovementController movement, ICondition condition, ILogger<Executor> logger)
        : TaskExecutor<Task>
    {
        private static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(30);
        private DateTime _giveUpAt;
        private DateTime _nextTry;

        protected override bool Start()
        {
            if (!IsNeeded(Task.ItemId))
                return false;

            movement.Stop();
            _giveUpAt = DateTime.Now + GiveUpAfter;
            _nextTry = DateTime.MinValue;
            return true;
        }

        public override ETaskResult Update()
        {
            if (!IsNeeded(Task.ItemId))
                return ETaskResult.TaskComplete;
            if (DateTime.Now > _giveUpAt && Task.Optional)
                return ETaskResult.TaskComplete;
            if (DateTime.Now > _giveUpAt)
                throw new TaskException(_LE("Couldn't eat {0}", Svc.Data.ItemName(Task.ItemId)));
            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;

            _nextTry = DateTime.Now.AddSeconds(4);
            if (condition[ConditionFlag.Mounted])
                gameFunctions.Unmount();
            else
                Eat();
            return ETaskResult.StillRunning;
        }

        private unsafe void Eat()
        {
            uint item = Inventory.Count(Task.ItemId, EItemQuality.HQ, armoury: false) > 0 ? Task.ItemId + HighQuality : Task.ItemId;
            // The bag and slot aren't given, so the game looks for the item itself.
            bool used = ActionManager.Instance()->UseAction(ActionType.Item, item, extraParam: 65535);
            logger.LogInformation("Eating {ItemId}: {Used}", item, used);
        }

        public override bool ShouldInterruptOnDamage() => true;
    }
}
