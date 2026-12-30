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
    private static readonly TimeSpan SellLimit = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ReadyLimit = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan NothingWait = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan PlayerWait = TimeSpan.FromHours(1);
    private static readonly BetweenQuests.Backoff Retry = new();
    // Not worth a trip right now.
    private static readonly BetweenQuests.Backoff Useless = new();
    // JunkAway looks up prices when it is asked, and has most of them a minute later.
    private static readonly TimeSpan PriceWait = TimeSpan.FromMinutes(1);
    private const int MostAsks = 3;
    private const int NearlyFull = 3;
    private static int _freeBefore;
    private static int _asks;

    // What the last visit to a vendor brought. Small things don't always free a slot.
    internal static int Sold { get; private set; }

    internal static bool Helped(int sold, int before, int after) => sold > 0 || after > before;

    // JunkAway answers the windows meanwhile.
    internal static bool Active { get; private set; }

    internal static bool IsWanted(int below, int free) => below > 0 && free < below;

    internal enum ENext
    {
        AskAgain,
        Watch,
        UseCommand,
        Finish,
        GiveUp,
    }

    // What to do about JunkAway's answer, this long after the shop opened. It may be selling by itself already, or still loading prices.
    internal static ENext After(JunkAwayAccess.EAnswer answer, TimeSpan open) => answer switch
    {
        JunkAwayAccess.EAnswer.Missing => ENext.UseCommand,
        JunkAwayAccess.EAnswer.Started => ENext.Watch,
        JunkAwayAccess.EAnswer.NothingToSell => ENext.Finish,
        JunkAwayAccess.EAnswer.NeedsPlayer => ENext.GiveUp,
        JunkAwayAccess.EAnswer.Busy => open < SellLimit ? ENext.AskAgain : ENext.GiveUp,
        _ => open < ReadyLimit ? ENext.AskAgain : ENext.GiveUp,
    };

    // JunkAway's answer before the trip. Null: go; it may be too old to say.
    internal static TimeSpan? SkipFor(JunkAwayAccess.EAnswer answer, int asks = 0, int free = 0) => answer switch
    {
        JunkAwayAccess.EAnswer.NotReady when asks < MostAsks && free > NearlyFull => PriceWait,
        JunkAwayAccess.EAnswer.NothingToSell => NothingWait,
        JunkAwayAccess.EAnswer.NeedsPlayer => PlayerWait,
        _ => null,
    };

    // Only vendors that open their shop right away, for everybody.
    internal static uint[] FindVendors(IEnumerable<(uint Npc, IReadOnlyList<uint> Offers)> npcs, IReadOnlySet<uint> openShops) =>
        [.. npcs.Where(x => x.Offers is [var only] && openShops.Contains(only)).Select(x => x.Npc)];

    internal sealed class Factory(
        Configuration configuration,
        JunkAwayAccess junkAway,
        SaleKeeps keeps,
        QuestFunctions questFunctions,
        GameFunctions gameFunctions,
        ICondition condition,
        IDataManager dataManager,
        QuestPriorityManager priorityManager,
        ILogger<Factory> logger) : ITaskFactory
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
            IsWanted(configuration.Plan.SellJunkBelow, Inventory.FreeSlots()) && junkAway.SellsAlone && _vendors.Value.Length > 0 &&
            !Useless.Waiting && IsWorthIt()
                ? [new Travel.Task(0, null, null, AnyOf: _vendors.Value), new MountStep.UnmountTask(), new Task(_vendors.Value)]
                : [];

        private bool IsWorthIt()
        {
            if (!keeps.Protect())
            {
                logger.LogInformation("Not selling, because this JunkAway could sell what the plan still needs. Update it to 1.7");
                Useless.Rest(NothingWait);
                return false;
            }

            var (answer, message) = junkAway.Preview();
            if (SkipFor(answer, ++_asks, Inventory.FreeSlots()) is not { } wait)
            {
                _asks = 0;
                return true;
            }

            Useless.Rest(wait);
            if (answer == JunkAwayAccess.EAnswer.NotReady)
            {
                logger.LogInformation("JunkAway is still looking up prices, asking again later");
                return false;
            }

            _asks = 0;
            if (answer == JunkAwayAccess.EAnswer.NeedsPlayer)
                Report(message);
            else
                logger.LogInformation("JunkAway has nothing to sell, so there is no trip to a vendor: {Message}", message);
            return false;
        }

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
        JunkAwayAccess junkAway, SaleKeeps keeps, ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable
    {
        private const string Window = "Shop";
        private static readonly TimeSpan OpenLimit = TimeSpan.FromSeconds(45);
        private static readonly TimeSpan AskEvery = TimeSpan.FromSeconds(1);
        // Without its calls: JunkAway waits up to some seconds for an item it can't sell.
        private static readonly TimeSpan Settle = TimeSpan.FromSeconds(12);

        private DateTime _startedAt;
        private DateTime _nextTry;
        private DateTime? _soldSince;
        private DateTime? _askedAt;
        private DateTime? _openedAt;
        private bool _byCommand;
        private int _before;
        private int _free;

        protected override bool Start()
        {
            _startedAt = DateTime.Now;
            _nextTry = DateTime.MinValue;
            _askedAt = _soldSince = _openedAt = null;
            _byCommand = false;
            _before = _free = Inventory.FreeSlots();
            Sold = 0;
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
                    if (_openedAt == null)
                        _openedAt = _nextTry = now;
                    return now < _nextTry ? ETaskResult.StillRunning : Ask(now, now - _openedAt.Value);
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

            if (IsOpen() && now - askedAt < SellLimit && IsSelling(now))
                return ETaskResult.StillRunning;

            var (state, sold, message) = _byCommand ? default : junkAway.LastSale;
            Sold = sold;
            StopNow();
            if (state == JunkAwayAccess.ESale.Failed && sold == 0)
                throw new TaskException(message);
            logger.LogInformation("Sold with JunkAway, {Before} to {After} free slots", _before, Inventory.FreeSlots());
            return ETaskResult.TaskComplete;
        }

        private ETaskResult Ask(DateTime now, TimeSpan open)
        {
            _nextTry = now + AskEvery;
            // It only remembers them for a while.
            keeps.Protect();
            var (answer, message) = junkAway.Sell();
            switch (After(answer, open))
            {
                case ENext.AskAgain:
                    return ETaskResult.StillRunning;

                case ENext.Finish:
                    logger.LogInformation("JunkAway has nothing to sell");
                    StopNow();
                    return ETaskResult.TaskComplete;

                case ENext.GiveUp:
                    StopNow();
                    throw new TaskException(message);

                case ENext.UseCommand:
                    _byCommand = true;
                    commands.ProcessCommand(JunkAwayAccess.SellCommand);
                    break;
            }

            logger.LogInformation("Selling with JunkAway, {Free} slots are free", _free);
            _askedAt = _soldSince = now;
            return ETaskResult.StillRunning;
        }

        private bool IsSelling(DateTime now)
        {
            if (!_byCommand)
                return junkAway.LastSale.State == JunkAwayAccess.ESale.Running;

            int free = Inventory.FreeSlots();
            if (free != _free)
                (_free, _soldSince) = (free, now);
            return now - _soldSince < Settle;
        }

        public void StopNow()
        {
            if (_askedAt != null && _byCommand)
                commands.ProcessCommand(JunkAwayAccess.StopCommand);
            else if (_askedAt != null)
                junkAway.Stop();
            Active = false;
            _askedAt = null;
            OpenMenus.CloseAll();
        }

        private static unsafe bool IsOpen() => GenericHelpers.TryGetAddonByName<AtkUnitBase>(Window, out var shop) && GenericHelpers.IsAddonReady(shop);

        public override bool ShouldInterruptOnDamage() => false;
    }

    private static void Report(string reason) =>
        Svc.Chat.Print(_LF("Couldn't sell with JunkAway: {0}. Carrying on; trying again later.", reason.TrimEnd('.')),
            CommandHandler.MessageTag, CommandHandler.TagColor);

    internal sealed record Done : IOptionalGroupEnd
    {
        public bool RetryStep => true;

        public void OnFailed(Exception exception)
        {
            Active = false;
            Retry.Failed();
            Report(exception.Message);
        }

        public override string ToString() => "SellJunkDone";
    }

    internal sealed class DoneExecutor : TaskExecutor<Done>
    {
        protected override bool Start()
        {
            // Its rules keep what is left, so going again soon wouldn't help either.
            if (!Helped(Sold, _freeBefore, Inventory.FreeSlots()))
                Retry.Failed();
            else
                Retry.Rest(TripEvery);
            return true;
        }

        public override ETaskResult Update() => ETaskResult.RetryStep;
        public override bool ShouldInterruptOnDamage() => false;
    }
}
