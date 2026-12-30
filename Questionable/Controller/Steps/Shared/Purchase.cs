using FFXIVClientStructs.FFXIV.Client.Game;
using static Questionable.Controller.Steps.ITaskExecutor;
using LuminaItem = Lumina.Excel.Sheets.Item;

namespace Questionable.Controller.Steps.Shared;

internal static class Purchase
{
    internal const int CompanySeals = 1;
    internal const int Gil = 2;
    internal const int Hunt = 3;
    internal const int Tomestone = 7;

    // Set when Knightshopper hung, so that shopping that can wait does.
    internal static readonly BetweenQuests.Backoff Trouble = new();

    // Items whose vendors the character couldn't get to.
    internal static readonly OutOfReach NoWay = new();

    public static int? GetCurrency(QuestStep step, ShopData shopData, TomestoneShopData tomestoneShopData)
    {
        if (step is not { InteractionType: EInteractionType.PurchaseItem, ItemId: { } itemId })
            return null;

        if (step.PurchaseMenu?.ExcelSheet == "SpecialShop")
            return step.PurchaseMenu.Key is { Type: ExcelRef.EType.RowId } shop &&
                   tomestoneShopData.IsSoldForTomestones(shop.AsRowId(), itemId)
                ? Tomestone
                : null;

        if (shopData.IsSoldForGil(itemId))
            return Gil;
        return shopData.IsSoldForSeals(itemId) ? CompanySeals : null;
    }

    public static bool IsHandledByKnightshopper(QuestStep step, ShopData shopData, TomestoneShopData tomestoneShopData) =>
        GetCurrency(step, shopData, tomestoneShopData) != null;

    internal sealed class Factory(ShopData shopData, TomestoneShopData tomestoneShopData) : ITaskFactory
    {
        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            if (GetCurrency(step, shopData, tomestoneShopData) is not { } currency)
                return [];

            return [new BuyTask(step.ItemId!.Value, Math.Max(1, step.ItemCount.GetValueOrDefault(1)), step.ItemQuality,
                currency, Vendor: currency == Tomestone ? null : step.DataId,
                Price: currency == Tomestone ? tomestoneShopData.GetPrice(step.PurchaseMenu!.Key.AsRowId(), step.ItemId.Value) : null)];
        }
    }

    internal sealed record BuyTask(uint ItemId, int ItemCount, EItemQuality Quality = EItemQuality.Any,
        int Currency = Gil, bool Optional = false, uint? Vendor = null, TomestonePrice? Price = null) : ITask
    {
        // Pays with nothing but this currency.
        public bool Exact { get; init; } = Optional;

        // These on the same trip, if the shop plugin can. Count: to have afterwards.
        public IReadOnlyList<(uint ItemId, int Count)> Also { get; init; } = [];

        public override string ToString() => $"Buy({ItemCount}x {ItemId})";
    }

    internal sealed class BuyExecutor : TaskExecutor<BuyTask>, IStoppable, IDebugStateProvider
    {
        private readonly KnightshopperIpc _knightshopperIpc;
        private readonly PluginAdvice? _advice;
        private readonly RunLog? _runLog;
        private readonly PurchaseState _state;
        private readonly MovementController _movementController;
        private readonly IChatGui? _chatGui;
        private readonly IDataManager? _dataManager;
        private readonly ILogger<BuyExecutor>? _logger;
        private readonly MappingTheRealmIpc? _mappingTheRealm;
        private readonly ICondition? _condition;
        private readonly IObjectTable? _objectTable;
        private readonly IdleWatch _idle = new();
        private readonly IdleWatch _attacked = new();
        private static readonly TimeSpan LoadWait = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan LoadRetry = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan VendorWait = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan BuyLimit = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan StandLimit = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan StopWait = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan AttackLimit = TimeSpan.FromSeconds(8);
        private static readonly TimeSpan BreaksFor = TimeSpan.FromMinutes(30);
        private const int MostBreaks = 5;

        // Kept over the fight, which starts the task again.
        private static (uint ItemId, long Since, int Count) _breaks;

        private Guid? _operationId;
        private long _buyingSince;
        private Task<uint?>? _vendor;
        private long _vendorAsked;
        private System.Threading.Tasks.Task? _stopped;
        private long _stopAsked;
        private long? _completedAt;
        private long? _loadingSince;
        private long _lastTry;
        private bool _fightFirst;
        private bool _stopsToFight;
        private int _owned;
        private bool _all;

        public BuyExecutor(KnightshopperIpc knightshopperIpc, PurchaseState state,
            MovementController movementController, IChatGui? chatGui = null, IDataManager? dataManager = null,
            ILogger<BuyExecutor>? logger = null, MappingTheRealmIpc? mappingTheRealm = null, ICondition? condition = null,
            PluginAdvice? advice = null, RunLog? runLog = null, IObjectTable? objectTable = null)
        {
            _runLog = runLog;
            _objectTable = objectTable;
            _condition = condition;
            _advice = advice;
            _mappingTheRealm = mappingTheRealm;
            _knightshopperIpc = knightshopperIpc;
            _state = state;
            _movementController = movementController;
            _chatGui = chatGui;
            _dataManager = dataManager;
            _logger = logger;
        }

        protected override bool Start()
        {
            _operationId = null;
            _completedAt = null;
            _loadingSince = null;
            _vendor = null;
            _stopped = null;
            _fightFirst = false;
            _stopsToFight = false;
            _attacked.Reset();
            // Knightshopper's own way through a list isn't known well enough.
            _all = Task.Also.Count > 0 && KnightshopperIpc.UsesTirelessShopper;
            _idle.Reset();
            try
            {
                return StartBuying();
            }
            catch (TaskException e) when (Task.Optional)
            {
                Skip(e);
                return false;
            }
        }

        public override ETaskResult Update()
        {
            try
            {
                return UpdateBuying();
            }
            catch (TaskException e) when (Task.Optional && !_state.NeedsConfirmation)
            {
                StopNow();
                Skip(e);
                return ETaskResult.TaskComplete;
            }
        }

        public string GetDebugState() => _LF("Buying {0}", ItemName());

        private string ItemName() => ItemName(Task.ItemId);

        private string ItemName(uint itemId) =>
            _dataManager?.ItemName(itemId) ?? itemId.ToString(CultureInfo.InvariantCulture);

        private void Skip(TaskException e)
        {
            string item = ItemName();
            _logger?.LogWarning("Skipped buying {Count}x {Item}: {Reason}", Task.ItemCount, item, e.Message);
            _runLog?.Add(ERunEvent.Skipped, _LF("Skipped buying {0}: {1}", item, e.Shown));
            _chatGui?.Print(_LF("Skipped buying {0}: {1}", item, e.Shown), CommandHandler.MessageTag,
                CommandHandler.TagColor);
        }

        private bool StartBuying()
        {
            if (_state.HasOperation)
                throw new TaskException(_state.Block!.Value);
            int owned = CountInInventory(Task);
            if (owned >= Task.ItemCount)
                return false;

            // After it hung once, the rest of a list would only hang as long.
            if (Task.Optional && Trouble.Waiting)
            {
                _logger?.LogInformation("Not buying {ItemId} now, the shop plugin just had trouble", Task.ItemId);
                return false;
            }

            if (Task.Quality == EItemQuality.HQ)
                throw new TaskException(_LE("A shop cannot supply the required HQ quest item"));

            LocalText? shortage = FindShortage(Task.ItemCount - owned);
            // Tireless Shopper may find another way to pay, but not for what nobody has to have.
            if (shortage is { } reason && (Task.Optional || !KnightshopperIpc.UsesTirelessShopper))
                throw new NeedsPlayerException(reason);

            if (!_knightshopperIpc.IsReady())
                throw NeedsPlayerException.PluginMissing("Knightshopper", _LE("buying quest items"));

            if (_knightshopperIpc.GetBusy() != false)
                throw new TaskException(_LE("Knightshopper is busy or unavailable; finish its current work before buying quest items"));

            // Knightshopper's teleport fails in combat (1162).
            _fightFirst = FightsFirst(_operationId.HasValue, InCombat);
            if (_fightFirst)
                return true;

            _movementController.Stop();
            long now = TimeProvider.System.GetTimestamp();
            // MappingTheRealm refuses Knightshopper's route until the stopped one ends (1509).
            if (_stopped == null)
            {
                _stopped = _mappingTheRealm?.StopAsync() ?? System.Threading.Tasks.Task.CompletedTask;
                _stopAsked = now;
            }

            if (WaitsForStop(_stopped.IsCompleted, TimeProvider.System.GetElapsedTime(_stopAsked)))
                return true;

            // Knightshopper's own pick teleported a new Limsa character away from Summerford's vendor (463).
            if (Task.Vendor == null && _vendor == null && !_all && !KnightshopperIpc.UsesTirelessShopper)
            {
                _vendor = _knightshopperIpc.FindVendor(Task.Currency, Task.ItemId);
                _vendorAsked = now;
            }

            if (_vendor != null && WaitsForVendor(_vendor.IsCompleted, TimeProvider.System.GetElapsedTime(_vendorAsked)))
                return true;

            // shortcut: an unanswered search isn't cancelled, upgrade if Knightshopper stays busy after the wait.
            uint? vendor = Task.Vendor ?? (_vendor is { IsCompletedSuccessfully: true } ? _vendor.Result : null);
            uint total = (uint)Task.ItemCount;
            KnightshopperIpc.EStartResult result;
            string message;
            if (_all)
            {
                result = _knightshopperIpc.BuyAll(Task.Currency, [(Task.ItemId, total), .. Task.Also.Select(x => (x.ItemId, (uint)x.Count))], Task.Exact, out message);
                // One piece that it can't get makes it refuse them all.
                if (result is not (KnightshopperIpc.EStartResult.Started or KnightshopperIpc.EStartResult.Uncertain or KnightshopperIpc.EStartResult.NotReady))
                {
                    _logger?.LogInformation("The shop plugin refused {Count} items at once ({Result}: {Message}), buying them one by one",
                        Task.Also.Count + 1, result, message);
                    _all = false;
                    return StartBuying();
                }
            }
            else
                result = _knightshopperIpc.Buy(Task.Currency, Task.ItemId, total, vendor, Task.Exact, out _, out message);
            if (result is KnightshopperIpc.EStartResult.Started or KnightshopperIpc.EStartResult.Uncertain)
                _operationId = _state.Id;
            if (result == KnightshopperIpc.EStartResult.NotReady)
                _vendor = null;
            _lastTry = _buyingSince = now;
            if (_advice != null)
                _advice.ShopperRefused = result == KnightshopperIpc.EStartResult.NotAllowed;
            return result switch
            {
                KnightshopperIpc.EStartResult.Started => true,
                _ when WaitsForLoad(result, TimeProvider.System.GetElapsedTime(_loadingSince ??= now)) => true,
                KnightshopperIpc.EStartResult.EmptyList when CountInInventory(Task) >= Task.ItemCount => false,
                KnightshopperIpc.EStartResult.NotAllowed => throw new NeedsPlayerException(PluginAdvice.ShopperText),
                KnightshopperIpc.EStartResult.BelowMinimum or KnightshopperIpc.EStartResult.ItemUnavailable when shortage is { } missing =>
                    throw new NeedsPlayerException(missing),
                KnightshopperIpc.EStartResult.BelowMinimum => throw new NeedsPlayerException(
                    _LE("Buying {0} would leave you with less than the minimum balance set in Knightshopper.", ItemName())),
                KnightshopperIpc.EStartResult.InvalidCurrency when Task.Currency == CompanySeals => throw new TaskException(
                    _LE("This Knightshopper version can't buy with company seals. Update Knightshopper, then restart Questionable.")),
                var _ => throw new TaskException(_LE("Knightshopper didn't buy {0}x {1} ({2}): {3}", Task.ItemCount, Task.ItemId, result, message))
            };
        }

        internal static bool WaitsForLoad(KnightshopperIpc.EStartResult result, TimeSpan waited) =>
            result == KnightshopperIpc.EStartResult.NotReady && waited < LoadWait;

        internal static bool WaitsForVendor(bool answered, TimeSpan waited) => !answered && waited < VendorWait;

        internal static bool WaitsForStop(bool stopped, TimeSpan waited) => !stopped && waited < StopWait;

        internal static bool MayBreak(int breaks, TimeSpan since) => breaks < MostBreaks || since >= BreaksFor;

        internal static bool FightsFirst(bool started, bool inCombat) => !started && inCombat;

        private bool InCombat => _condition?[ConditionFlag.InCombat] == true;

        private ETaskResult UpdateBuying()
        {
            if (_operationId == null && (_fightFirst || _loadingSince != null || _vendor != null || _stopped != null))
            {
                if (_vendor != null && WaitsForVendor(_vendor.IsCompleted, TimeProvider.System.GetElapsedTime(_vendorAsked)))
                    return ETaskResult.StillRunning;
                if (_loadingSince != null && TimeProvider.System.GetElapsedTime(_lastTry) < LoadRetry)
                    return ETaskResult.StillRunning;
                return StartBuying() ? ETaskResult.StillRunning : ETaskResult.TaskComplete;
            }

            if (!_operationId.HasValue || _state.Id != _operationId || _state.NeedsConfirmation)
                throw new TaskException(_state.Block ?? _LE("Knightshopper is no longer buying for Questionable"));

            ExternalOperationStatus status = _state.Status;
            if (status is not (ExternalOperationStatus.Succeeded or ExternalOperationStatus.Failed or ExternalOperationStatus.Cancelled) &&
                !_stopsToFight && IsHelpless() && _knightshopperIpc.InterruptWork())
            {
                _logger?.LogInformation("Attacked while the shop plugin waits, so the trip for {ItemId} goes on after the fight", Task.ItemId);
                _stopsToFight = true;
                return ETaskResult.StillRunning;
            }

            switch (status)
            {
                case ExternalOperationStatus.Succeeded:
                    if (CountInInventory(Task) >= Task.ItemCount)
                    {
                        _state.TryClearFinished(_operationId);
                        Trouble.Rest(TimeSpan.Zero);
                        return ETaskResult.TaskComplete;
                    }

                    // The last items can arrive after the provider's result.
                    _completedAt ??= TimeProvider.System.GetTimestamp();
                    if (TimeProvider.System.GetElapsedTime(_completedAt.Value) < TimeSpan.FromSeconds(2))
                        return ETaskResult.StillRunning;
                    _logger?.LogWarning("Knightshopper reported success for {ItemId} without the items: {Message}", Task.ItemId, _state.Message);
                    string result = _state.Message;
                    _state.TryClearFinished(_operationId);
                    if (OutOfGil(result, ItemName()) is { } outOfGil)
                        throw new NeedsPlayerException(outOfGil);
                    throw new TaskException(_LE("Knightshopper finished, but the inventory does not contain {0}x {1}", Task.ItemCount, Task.ItemId));

                case ExternalOperationStatus.Failed:
                case ExternalOperationStatus.Cancelled:
                    string message = _state.Message;
                    _state.TryClearFinished(_operationId);
                    if (_stopsToFight)
                    {
                        _stopsToFight = false;
                        _operationId = null;
                        _fightFirst = true;
                        return StartBuying() ? ETaskResult.StillRunning : ETaskResult.TaskComplete;
                    }

                    // Another trip for each piece that is left would most likely end the same way.
                    if (_all)
                        Trouble.Failed();
                    if (CountInInventory(Task) >= Task.ItemCount)
                    {
                        _logger?.LogInformation("Got {ItemId}, but not everything on the list: {Message}", Task.ItemId, message);
                        return ETaskResult.TaskComplete;
                    }

                    if (LacksRoute(message))
                        NoWay.Add(Task.ItemId, DateTime.Now);
                    if (message.Contains("MogVault is unavailable", StringComparison.Ordinal))
                        throw new NeedsPlayerException(_LE("Knightshopper needs the MogVault plugin to buy {0}. Install or update MogVault, then restart Questionable.", ItemName()));
                    throw new TaskException(_LE("Knightshopper didn't buy {0}x {1} ({2}): {3}", Task.ItemCount, Task.ItemId, status, message));

                default:
                    // No other check looks at a run while another plugin works, and Knightshopper waits forever for a vendor or a menu.
                    if (StandsStill())
                    {
                        Trouble.Failed();
                        _knightshopperIpc.CancelWork();
                        throw new TaskException(_LE("Knightshopper did nothing for {0} minutes while buying {1}", (int)StandLimit.TotalMinutes, ItemName()));
                    }

                    TimeSpan limit = _all ? BuyLimit * 2 : BuyLimit;
                    if (TimeProvider.System.GetElapsedTime(_buyingSince) < limit)
                        return ETaskResult.StillRunning;
                    Trouble.Failed();
                    _knightshopperIpc.CancelWork();
                    throw new TaskException(_LE("Knightshopper didn't finish buying {0} in {1} minutes", ItemName(), (int)limit.TotalMinutes));
            }
        }

        // The shop plugin only waits until a fight is over, and nothing else fights while it works.
        private bool IsHelpless()
        {
            if (_objectTable?[0] is not { } player || !_attacked.Update(this, player.Position, !InCombat, AttackLimit))
                return false;

            long now = TimeProvider.System.GetTimestamp();
            TimeSpan since = TimeProvider.System.GetElapsedTime(_breaks.Since);
            if (_breaks.ItemId != Task.ItemId || since >= BreaksFor)
                _breaks = (Task.ItemId, now, 0);
            if (!MayBreak(_breaks.Count, since))
                return false;
            _breaks.Count++;
            return true;
        }

        private bool StandsStill()
        {
            if (_objectTable?[0] is not { } player)
                return false;

            int owned = CountInInventory(Task) + (_all ? Task.Also.Sum(x => Inventory.Count(x.ItemId, equipped: true)) : 0);
            bool busy = owned != _owned || _mappingTheRealm?.IsMeshBuilding() == true || _condition?.Any(ConditionFlag.InCombat,
                ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.OccupiedInCutSceneEvent, ConditionFlag.WatchingCutscene) == true;
            _owned = owned;
            return _idle.Update(this, player.Position, busy, StandLimit);
        }

        // Knightshopper reports a purchase it couldn't afford as finished.
        private unsafe LocalText? FindShortage(int count)
        {
            if (Task.Currency != Gil)
                return Task.Price is { } cost
                    ? TomestoneShortage(cost.Amount, count, Inventory.Count(cost.ItemId), ItemName(), ItemName(cost.ItemId))
                    : null;

            uint price = _dataManager?.GetExcelSheet<LuminaItem>().GetRowOrDefault(Task.ItemId)?.PriceMid ?? 0;
            InventoryManager* inventoryManager = InventoryManager.Instance();
            return price == 0 || inventoryManager == null ? null : GilShortage(price, count, inventoryManager->GetGil(), ItemName());
        }

        public void StopNow()
        {
            if (_operationId.HasValue && _state.Id == _operationId)
                _knightshopperIpc.CancelWork();
        }

        public override bool ShouldInterruptOnDamage() => !_operationId.HasValue;

        public override bool WasInterrupted() => FightsFirst(_operationId.HasValue, InCombat) || base.WasInterrupted();

        private static unsafe int CountInInventory(BuyTask task)
        {
            if (InventoryManager.Instance() == null)
                throw new TaskException(_LE("Inventory is unavailable; cannot verify the purchase"));

            return Inventory.Count(task.ItemId, task.Quality, equipped: true);
        }
    }

    internal static bool LacksRoute(string? result) => result?.Contains("route was found", StringComparison.Ordinal) == true;

    // Teleporting to the vendor can spend the gil the price check counted on (3852).
    internal static LocalText? OutOfGil(string? result, string item) =>
        result?.Contains("Insufficient Gil", StringComparison.Ordinal) == true
            ? _LE("Not enough gil to buy {0}. Knightshopper said: {1}", item, result)
            : null;

    internal static LocalText? GilShortage(uint price, int count, uint gil, string item)
    {
        long need = (long)price * count;
        return need > gil ? _LE("Not enough gil to buy {0}x {1}: it costs {2} gil and you have {3}.", count, item, need, gil) : null;
    }

    internal static LocalText? TomestoneShortage(uint price, int count, int owned, string item, string tomestone)
    {
        long need = (long)price * count;
        return need > owned
            ? _LE("Not enough {0} to buy {1}x {2}: it costs {3} and you have {4}.", tomestone, count, item, need, owned)
            : null;
    }
}
