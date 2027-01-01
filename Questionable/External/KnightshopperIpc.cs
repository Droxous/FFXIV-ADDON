using System.Text.Json;
using Dalamud.Plugin.Ipc.Exceptions;
using Questionable.Controller.Steps.Shared;

namespace Questionable.External;

[RegisterSingleton]
internal sealed class KnightshopperIpc : Ipc, IDisposable
{
    public enum EStartResult
    {
        Uncertain = -1,
        Started = 0,
        Busy = 1,
        InvalidCurrency = 2,
        EmptyList = 3,
        NotReady = 4,
        NotLoggedIn = 5,
        NotAllowed = 6,
        ItemUnavailable = 7,
        InvalidQuantity = 8,
        ListNotFound = 9,
        BelowMinimum = 10
    }

    private const int AnySubCurrency = -1;

    private readonly ILogger<KnightshopperIpc> _logger;
    private readonly PurchaseState _operation;
    private readonly EzIPCDisposalToken[] _disposalTokens;

    [EzIPC("IsBusy")] private readonly Func<bool> _isBusy = null!;
    [EzIPC("Purchase.StartItems")] private readonly Func<int, (uint ItemId, uint Quantity)[], (int, Guid, string)> _startItems = null!;
    [EzIPC("TirelessShopper.Purchase.StartItemsExactly", applyPrefix: false)] private readonly Func<int, (uint ItemId, uint Quantity)[], (int, Guid, string)> _startExactly = null!;
    [EzIPC("Purchase.StartItemFromVendor")] private readonly Func<int, uint, uint, uint, (int, Guid, string)> _startItemFromVendor = null!;
    [EzIPC("Vendor.FindClosestVendor")] private readonly Func<int, uint, int, CancellationToken, Task<(uint VendorId, uint ShopId, uint ActorId, uint TerritoryId, Vector3 Position, int SubCurrency)?>> _findClosestVendor = null!;
    [EzIPC("Purchase.GetStatus")] private readonly Func<Guid, (int, int, int, uint, string)> _getStatus = null!;
    [EzIPC("Purchase.Cancel")] private readonly Func<Guid, bool> _cancel = null!;
    [EzIPC("MogVault.GetItemCount", applyPrefix: false)] private readonly Func<uint, bool, long> _storedCount = null!;

    public KnightshopperIpc(ILogger<KnightshopperIpc> logger, PurchaseState operation)
    {
        _logger = logger;
        _operation = operation;
        _disposalTokens = EzIPC.Init(this, InternalName, SafeWrapper.None);
    }

    internal const string PluginName = "Knightshopper";

    // While neither is on, Knightshopper is the one to turn on if it is installed.
    internal static bool PrefersTirelessShopper(IEnumerable<IExposedPlugin> plugins)
    {
        IExposedPlugin[] all = [.. plugins];
        return IsTirelessShopper(all) || !all.Any(x => x.InternalName == PluginName);
    }

    // Tireless Shopper answers Knightshopper's IPC names while that one is off.
    internal static bool IsTirelessShopper(IEnumerable<IExposedPlugin> plugins)
    {
        IExposedPlugin[] all = [.. plugins];
        return !all.Any(x => x.InternalName == PluginName && x.IsLoaded) && all.Any(x => x.InternalName == Brand.ShopPlugin && x.IsLoaded);
    }

    public static bool UsesTirelessShopper => IsTirelessShopper(Svc.PluginInterface.InstalledPlugins);

    public override string InternalName => PluginName;
    public override bool IsReady() => GetBusy() != null;
    public override bool IsLoaded() => base.IsLoaded() || UsesTirelessShopper;

    public async Task<uint?> FindVendor(int currency, uint itemId)
    {
        try
        {
            return (await _findClosestVendor(currency, itemId, AnySubCurrency, CancellationToken.None).ConfigureAwait(false))?.VendorId;
        }
        catch (Exception e)
        {
            _logger.LogDebug(e, "Knightshopper named no closest vendor for {ItemId}", itemId);
            return null;
        }
    }

    // With this Knightshopper setting on, items on retainers and in other storage count toward the total it buys up to.
    private uint WithStored(uint itemId, uint quantity)
    {
        try
        {
            string settings = Path.Combine(Svc.PluginInterface.ConfigFile.DirectoryName ?? "", $"{InternalName}.json");
            return File.Exists(settings) && CountsStorage(File.ReadAllText(settings))
                ? quantity + (uint)Math.Max(0, _storedCount(itemId, true) - Inventory.Count(itemId, equipped: true))
                : quantity;
        }
        catch (Exception e)
        {
            _logger.LogDebug(e, "Unable to tell what Knightshopper counts for {ItemId}", itemId);
            return quantity;
        }
    }

    internal static bool CountsStorage(string settings)
    {
        using JsonDocument json = JsonDocument.Parse(settings);
        return json.RootElement.TryGetProperty("UseMogVaultForTotalAmounts", out JsonElement value) && value.ValueKind == JsonValueKind.True;
    }

    // quantity is the total to own afterwards, not the amount to buy.
    // exact: pays with nothing but this currency.
    public EStartResult Buy(int currency, uint itemId, uint quantity, uint? vendorId, bool exact, out Guid operationId, out string message)
    {
        operationId = Guid.Empty;
        message = "";
        if (itemId == 0 || quantity == 0)
            return EStartResult.InvalidQuantity;

        _logger.LogInformation("Asking Knightshopper to buy {ItemId} up to {Quantity} with currency {Currency} at vendor {Vendor}",
            itemId, quantity, currency, vendorId?.ToString(CultureInfo.InvariantCulture) ?? "of its choice");
        return Ask(() => vendorId is { } vendor
            ? _startItemFromVendor(currency, itemId, WithStored(itemId, quantity), vendor)
            : StartItems(currency, [(itemId, quantity)], exact), out operationId, out message);
    }

    // The same for several items at once. If one of them is a problem, they are all refused, or with exact it is left out.
    public EStartResult BuyAll(int currency, (uint ItemId, uint Quantity)[] items, bool exact, out string message)
    {
        _logger.LogInformation("Asking the shop plugin to buy {Items} with currency {Currency}",
            string.Join(", ", items.Select(x => x.ItemId)), currency);
        return Ask(() => StartItems(currency, items, exact), out _, out message);
    }

    // Tireless Shopper can do that since 0.4. Knightshopper never pays with anything else.
    private (int, Guid, string) StartItems(int currency, (uint ItemId, uint Quantity)[] items, bool exact)
    {
        try
        {
            // This one only counts what the character carries.
            if (exact && UsesTirelessShopper)
                return _startExactly(currency, items);
        }
        catch (IpcNotReadyError)
        {
            _logger.LogDebug("This Tireless Shopper can't buy for one currency only");
        }

        return _startItems(currency, [.. items.Select(x => (x.ItemId, WithStored(x.ItemId, x.Quantity)))]);
    }

    private EStartResult Ask(Func<(int, Guid, string)> start, out Guid operationId, out string message)
    {
        operationId = Guid.Empty;
        message = "";
        if (_operation.HasOperation)
            return EStartResult.Busy;
        if (!IsReady())
            return EStartResult.NotReady;
        bool? busy = GetBusy();
        if (busy != false)
            return busy == true ? EStartResult.Busy : EStartResult.NotReady;

        // An exception can occur after the request was accepted.
        Guid id = _operation.BeginRequest();
        try
        {
            (int result, operationId, message) = start();
            if (result == (int)EStartResult.Started)
            {
                _operation.AcceptRequest(id, operationId);
                return operationId != Guid.Empty ? EStartResult.Started : EStartResult.Uncertain;
            }

            // Without an id nothing was started, also for results added later.
            if (result >= (int)EStartResult.Busy && (Enum.IsDefined((EStartResult)result) || operationId == Guid.Empty))
            {
                _operation.RejectRequest(id);
                return (EStartResult)result;
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Unable to start Knightshopper purchase");
            message = e.Message;
        }

        _operation.MarkUncertain(id);
        return EStartResult.Uncertain;
    }

    private (ExternalOperationStatus State, string Message) GetStatus(Guid operationId)
    {
        try
        {
            (int state, int _, int _, uint _, string message) = _getStatus(operationId);
            return ((ExternalOperationStatus)state, message);
        }
        catch (Exception e)
        {
            _logger.LogDebug(e, "Unable to read Knightshopper purchase status");
            return (ExternalOperationStatus.Unknown, e.Message);
        }
    }

    public void PollOperation()
    {
        if (_operation.Id is not { } id)
            return;
        if (_operation.ProviderId is { } providerId)
        {
            var (state, message) = GetStatus(providerId);
            _operation.ObservePurchase(id, state, message);
        }
        if (_operation.IsAbandoned)
            CancelWork();
        if (_operation.NeedsConfirmation)
            ObserveIdle();
    }

    // Ends the trip, but the task goes on and starts another one.
    public bool InterruptWork()
    {
        try
        {
            return _operation.ProviderId is { } providerId && _cancel(providerId);
        }
        catch (Exception e)
        {
            _logger.LogDebug(e, "Unable to interrupt the purchase");
            return false;
        }
    }

    public void CancelWork()
    {
        _operation.Abandon();
        if (!_operation.TryBeginCancel(out Guid providerId))
            return;
        try
        {
            _logger.LogInformation("Requesting cancellation of Knightshopper purchase {Id}", providerId);
            _operation.ObserveCancel(providerId, _cancel(providerId));
        }
        catch (Exception e)
        {
            _logger.LogDebug(e, "Unable to cancel Knightshopper purchase {Id}", providerId);
        }
    }

    public void ObserveIdle()
        => _operation.ObserveIdle(BusyOrGone(GetBusy()));

    public bool? GetBusy()
    {
        try
        {
            return _isBusy();
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Dispose() => DisposeAll(_disposalTokens);
}

[RegisterSingleton<IOperationProvider, KnightshopperProvider>(Duplicate = DuplicateStrategy.Append)]
internal sealed class KnightshopperProvider(
    KnightshopperIpc knightshopperIpc,
    PurchaseState operation,
    ShopData shopData,
    TomestoneShopData tomestoneShopData) : PluginOperationProvider(operation)
{
    public override int Order => 200;
    public override string Name => "Knightshopper";
    protected override string CancelLabel => "Knightshopper purchase";

    protected override bool MatchesExecutor(ITaskExecutor? executor) => executor is Purchase.BuyExecutor;
    protected override void PollOperation() => knightshopperIpc.PollOperation();
    protected override void CancelWork() => knightshopperIpc.CancelWork();
    protected override void ObserveIdle() => knightshopperIpc.ObserveIdle();

    public override bool MayBeMovingCharacter()
    {
        bool? busy = knightshopperIpc.GetBusy();
        return busy == true || (busy == null && knightshopperIpc.IsReady());
    }

    public override bool HandlesTravel(QuestStep step) =>
        Purchase.IsHandledByKnightshopper(step, shopData, tomestoneShopData);

    public override OperationStatusView? GetStatusView() => StatusView(
        _L("Check Knightshopper before restarting."),
        _L("Buying quest items with Knightshopper"),
        _L("I stopped Knightshopper"),
        _L("Finish or stop the purchase in Knightshopper before confirming."),
        _L("Knightshopper must remain idle for at least 2 seconds. Confirmation only clears the block; start questing separately."));

    public override OperationPill? GetTitleBarPill() =>
        TitleBarPill(_L("Check Knightshopper"), _L("Purchasing"), _L("Stopping purchase"));

    // Manual Knightshopper work has no id here.
    public override string? GetStartBlockReason() =>
        knightshopperIpc.IsReady() && knightshopperIpc.GetBusy() != false
            ? _L("Knightshopper is busy or its status is unavailable. Finish its current work before starting questing.")
            : null;
}

[RegisterSingleton]
internal sealed class PurchaseState(TimeProvider? timeProvider = null)
    : PluginOperationState("Knightshopper", () => _LE("buying quest items"), timeProvider)
{
    public void ObservePurchase(Guid id, ExternalOperationStatus status, string message) =>
        ObserveStatus(id, status, message);
}
