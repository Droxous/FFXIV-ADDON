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

    // What is worn first, then the gear that is only kept.
    private static readonly InventoryType[] Places =
    [
        InventoryType.EquippedItems,
        InventoryType.ArmoryMainHand, InventoryType.ArmoryOffHand, InventoryType.ArmoryHead, InventoryType.ArmoryBody, InventoryType.ArmoryHands,
        InventoryType.ArmoryLegs, InventoryType.ArmoryFeets, InventoryType.ArmoryEar, InventoryType.ArmoryNeck, InventoryType.ArmoryWrist, InventoryType.ArmoryRings,
        InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4,
    ];

    internal sealed record Task : ITask
    {
        public override string ToString() => "ExtractMateria";
    }

    internal static bool IsNeeded(QuestFunctions questFunctions, IDataManager dataManager) =>
        Inventory.FreeSlots() > 0 && Bonded(dataManager).Count > 0 && questFunctions.IsQuestComplete(UnlockQuest);

    internal static int Count(IDataManager dataManager) => Bonded(dataManager).Count;

    // Each piece takes a few seconds.
    internal static TimeSpan LimitFor(int pieces) => TimeSpan.FromSeconds(Math.Clamp(pieces * 7, 90, 480));

    internal static bool IsBonded(ushort spiritbond, byte materializeType) => spiritbond >= FullBond && materializeType != 0;

    private static unsafe List<(InventoryType Place, int Slot)> Bonded(IDataManager dataManager)
    {
        List<(InventoryType, int)> found = [];
        foreach (InventoryType place in Places)
        {
            InventoryContainer* container = InventoryManager.Instance()->GetInventoryContainer(place);
            for (int i = 0; container != null && i < container->Size; i++)
            {
                InventoryItem* item = container->GetInventorySlot(i);
                if (item != null && item->ItemId != 0 && item->SpiritbondOrCollectability >= FullBond && !item->IsCollectable() &&
                    IsBonded(item->SpiritbondOrCollectability, dataManager.GetExcelSheet<Item>().GetRowOrDefault(item->ItemId)?.MaterializeType ?? 0))
                    found.Add((place, i));
            }
        }

        return found;
    }

    internal sealed class Executor(GameFunctions gameFunctions, MovementController movement, ICondition condition,
        IDataManager dataManager, ILogger<Executor> logger) : TaskExecutor<Task>
    {
        private const int TriesPerItem = 2;
        private readonly Dictionary<(InventoryType, int), int> _tries = [];
        private DateTime _giveUpAt;
        private DateTime _nextTry;

        protected override bool Start()
        {
            movement.Stop();
            _tries.Clear();
            _giveUpAt = DateTime.Now + LimitFor(Count(dataManager));
            _nextTry = DateTime.MinValue;
            return true;
        }

        public override ETaskResult Update()
        {
            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;

            _nextTry = DateTime.Now.AddSeconds(1);
            List<(InventoryType Place, int Slot)> left = [.. Bonded(dataManager).Where(x => _tries.GetValueOrDefault(x) < TriesPerItem)];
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

        private unsafe void Extract((InventoryType Place, int Slot) from)
        {
            InventoryItem* item = InventoryManager.Instance()->GetInventorySlot(from.Place, from.Slot);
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
