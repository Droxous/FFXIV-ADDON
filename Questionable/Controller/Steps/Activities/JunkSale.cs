using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Questionable.Controller.GameUi;
using Questionable.Controller.Steps.Common;
using Questionable.Controller.Steps.Movement;
using Questionable.Controller.Steps.Shared;
using Quest = Questionable.Domain.Quest;

namespace Questionable.Controller.Steps.Activities;

// Goes to a vendor when the bags fill up and lets JunkAway sell there, by the rules the player set in it.
internal static class JunkSale
{
    private static readonly TimeSpan TripEvery = TimeSpan.FromMinutes(40);
    private static readonly BetweenQuests.Backoff Retry = new();
    private static int _freeBefore;

    // JunkAway answers the windows meanwhile.
    internal static bool Active { get; private set; }

    internal static bool IsWanted(int below, int free) => below > 0 && free < below;

    // Only vendors that open their shop right away, for everybody.
    internal static uint[] FindVendors(IEnumerable<(uint Npc, IReadOnlyList<uint> Offers)> npcs, IReadOnlySet<uint> openShops) =>
        [.. npcs.Where(x => x.Offers is [var only] && openShops.Contains(only)).Select(x => x.Npc)];

    internal sealed class Factory(
        Configuration configuration,
        JunkAwayAccess junkAway,
        QuestFunctions questFunctions,
        GameFunctions gameFunctions,
        ICondition condition,
        IDataManager dataManager,
        QuestPriorityManager priorityManager) : ITaskFactory
    {
        private readonly Lazy<uint[]> _vendors = new(() => FindVendors(
            dataManager.GetExcelSheet<ENpcBase>().Select(x => (x.RowId, (IReadOnlyList<uint>)[.. x.ENpcData.Select(y => y.RowId).Where(y => y != 0)])),
            OpenShops(dataManager)));

        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            if (Retry.Waiting || !BetweenQuests.CanDetour(quest, step, questFunctions, condition, gameFunctions, priorityManager) ||
                CreateTasks() is not { Count: > 0 } tasks)
                return [];

            _freeBefore = Inventory.FreeSlots();
            return [.. tasks, new Done()];
        }

        public List<ITask> CreateTasks() =>
            IsWanted(configuration.Plan.SellJunkBelow, Inventory.FreeSlots()) && junkAway.SellsAlone && _vendors.Value.Length > 0
                ? [new Travel.Task(0, null, null, AnyOf: _vendors.Value), new MountStep.UnmountTask(), new Task(_vendors.Value)]
                : [];

        private static HashSet<uint> OpenShops(IDataManager dataManager)
        {
            HashSet<uint> stocked = [.. dataManager.GetSubrowExcelSheet<GilShopItem>().Flatten().Where(x => x.Item.RowId != 0).Select(x => x.RowId)];
            return [.. dataManager.GetExcelSheet<GilShop>().Where(x => x.Quest.RowId == 0 && stocked.Contains(x.RowId)).Select(x => x.RowId)];
        }
    }

    internal sealed record Task(uint[] Vendors) : ITask
    {
        public override string ToString() => "SellJunk";
    }

    internal sealed class Executor(GameFunctions gameFunctions, ICondition condition, IObjectTable objectTable, ICommandManager commands,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable
    {
        private const string Window = "Shop";
        private static readonly TimeSpan OpenLimit = TimeSpan.FromSeconds(45);
        private static readonly TimeSpan SellLimit = TimeSpan.FromMinutes(5);
        // JunkAway waits up to some seconds for an item it can't sell.
        private static readonly TimeSpan Settle = TimeSpan.FromSeconds(12);

        private DateTime _startedAt;
        private DateTime _nextTry;
        private DateTime? _soldSince;
        private DateTime? _askedAt;
        private int _before;
        private int _free;

        protected override bool Start()
        {
            _startedAt = DateTime.Now;
            _nextTry = DateTime.MinValue;
            _askedAt = _soldSince = null;
            _before = _free = Inventory.FreeSlots();
            Active = true;
            return true;
        }

        public override ETaskResult Update()
        {
            DateTime now = DateTime.Now;
            if (_askedAt is not { } askedAt)
            {
                if (IsOpen())
                {
                    logger.LogInformation("Selling with JunkAway, {Free} slots are free", _free);
                    commands.ProcessCommand(JunkAwayAccess.SellCommand);
                    _askedAt = _soldSince = now;
                    return ETaskResult.StillRunning;
                }

                if (now - _startedAt > OpenLimit)
                {
                    StopNow();
                    throw new TaskException(_LE("the vendor didn't open the shop"));
                }

                if (now >= _nextTry && objectTable[0] is { } player && objectTable.Where(x => Task.Vendors.Contains(GameFunctions.GetBaseId(x)))
                        .MinBy(x => Vector3.Distance(x.Position, player.Position)) is { } vendor)
                    NpcVisit.Talk(GameFunctions.GetBaseId(vendor), gameFunctions, condition, ref _nextTry);
                return ETaskResult.StillRunning;
            }

            int free = Inventory.FreeSlots();
            if (free != _free)
                (_free, _soldSince) = (free, now);
            if (IsOpen() && now - _soldSince < Settle && now - askedAt < SellLimit)
                return ETaskResult.StillRunning;

            StopNow();
            logger.LogInformation("Sold with JunkAway, {Before} to {After} free slots", _before, free);
            return ETaskResult.TaskComplete;
        }

        public void StopNow()
        {
            if (_askedAt != null)
                commands.ProcessCommand("/junkaway stop");
            Active = false;
            _askedAt = null;
            OpenMenus.CloseAll();
        }

        private static unsafe bool IsOpen() => GenericHelpers.TryGetAddonByName<AtkUnitBase>(Window, out var shop) && GenericHelpers.IsAddonReady(shop);

        public override bool ShouldInterruptOnDamage() => false;
    }

    internal sealed record Done : IOptionalGroupEnd
    {
        public bool RetryStep => true;

        public void OnFailed(Exception exception)
        {
            Active = false;
            Retry.Failed();
            Svc.Chat.Print(_LF("Couldn't sell with JunkAway: {0}. Carrying on; trying again later.",
                exception.Message.TrimEnd('.')), CommandHandler.MessageTag, CommandHandler.TagColor);
        }

        public override string ToString() => "SellJunkDone";
    }

    internal sealed class DoneExecutor : TaskExecutor<Done>
    {
        protected override bool Start()
        {
            // Its rules keep what is left, so going again soon wouldn't help either.
            if (Inventory.FreeSlots() <= _freeBefore)
                Retry.Failed();
            else
                Retry.Rest(TripEvery);
            return true;
        }

        public override ETaskResult Update() => ETaskResult.RetryStep;
        public override bool ShouldInterruptOnDamage() => false;
    }
}
