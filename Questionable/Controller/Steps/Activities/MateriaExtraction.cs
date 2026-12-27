// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using Lumina.Excel.Sheets;

namespace Questionable.Controller.Steps.Activities;

// Fully bonded gear gives a materia and starts bonding again.
internal static class MateriaExtraction
{
    // Forging the Spirit
    private static readonly QuestId UnlockQuest = new(638);
    private const ushort FullBond = 10_000;

    internal sealed record Task : ITask
    {
        public override string ToString() => "ExtractMateria";
    }

    internal static bool IsNeeded(QuestFunctions questFunctions, IDataManager dataManager) =>
        Inventory.FreeSlots() > 0 && BondedSlots(dataManager).Count > 0 && questFunctions.IsQuestComplete(UnlockQuest);

    internal static bool IsBonded(ushort spiritbond, byte materializeType) => spiritbond >= FullBond && materializeType != 0;

    private static unsafe List<int> BondedSlots(IDataManager dataManager)
    {
        InventoryContainer* worn = InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
        List<int> found = [];
        for (int i = 0; worn != null && i < worn->Size; i++)
        {
            InventoryItem* item = worn->GetInventorySlot(i);
            if (item != null && item->ItemId != 0 && !item->IsCollectable() &&
                IsBonded(item->SpiritbondOrCollectability, dataManager.GetExcelSheet<Item>().GetRowOrDefault(item->ItemId)?.MaterializeType ?? 0))
                found.Add(i);
        }

        return found;
    }

    internal sealed class Executor(GameFunctions gameFunctions, MovementController movement, ICondition condition,
        IDataManager dataManager, ILogger<Executor> logger) : TaskExecutor<Task>
    {
        private const int TriesPerItem = 2;
        private static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(90);
        private readonly Dictionary<int, int> _tries = [];
        private DateTime _giveUpAt;
        private DateTime _nextTry;

        protected override bool Start()
        {
            movement.Stop();
            _tries.Clear();
            _giveUpAt = DateTime.Now + GiveUpAfter;
            _nextTry = DateTime.MinValue;
            return true;
        }

        public override ETaskResult Update()
        {
            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;

            _nextTry = DateTime.Now.AddSeconds(1);
            List<int> left = [.. BondedSlots(dataManager).Where(x => _tries.GetValueOrDefault(x) < TriesPerItem)];
            if (left.Count == 0 && !gameFunctions.IsOccupied() || DateTime.Now > _giveUpAt || Inventory.FreeSlots() == 0)
                return ETaskResult.TaskComplete;
            if (left.Count == 0 || gameFunctions.IsOccupied())
                return ETaskResult.StillRunning;

            if (condition[ConditionFlag.Mounted])
            {
                gameFunctions.Unmount();
                return ETaskResult.StillRunning;
            }

            _tries[left[0]] = _tries.GetValueOrDefault(left[0]) + 1;
            Extract(left[0]);
            _nextTry = DateTime.Now.AddSeconds(4);
            return ETaskResult.StillRunning;
        }

        private unsafe void Extract(int slot)
        {
            InventoryItem* item = InventoryManager.Instance()->GetInventorySlot(InventoryType.EquippedItems, slot);
            EventFramework* events = EventFramework.Instance();
            if (item == null || events == null)
                return;

            logger.LogInformation("Extracting materia from {ItemId}", item->ItemId);
            // Retrieve is materia extraction. The entry next to it, Desynth, would destroy the gear.
            events->MaterializeItem(item, MaterializeEntryId.Retrieve);
        }

        public override bool ShouldInterruptOnDamage() => true;
    }
}
