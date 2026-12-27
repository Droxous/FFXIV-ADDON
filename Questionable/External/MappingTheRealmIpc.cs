using Questionable.Windows.ConfigComponents;

namespace Questionable.External;

[RegisterSingleton]
internal sealed class MappingTheRealmIpc : Ipc, IDisposable
{
    private readonly ILogger<MappingTheRealmIpc> _logger;
    private readonly EzIPCDisposalToken[] _disposalTokens;

    [EzIPC("ApiVersion")] private readonly Func<int> _apiVersion = null!;
    [EzIPC("IsReady")] private readonly Func<bool> _isReady = null!;
    [EzIPC("GetMeshStatus")] private readonly Func<(uint TerritoryId, bool GroundReady, bool FlightReady, bool JumpsReady, bool IsBuilding, float Progress)> _getMeshStatus = null!;
    [EzIPC("GetJumpsEnabled")] private readonly Func<bool> _getJumpsEnabled = null!;
    [EzIPC("IsMoving")] private readonly Func<bool> _isMoving = null!;
    [EzIPC("IsPathfinding")] private readonly Func<bool> _isPathfinding = null!;
    [EzIPC("IsPathing")] private readonly Func<bool> _isPathing = null!;
    [EzIPC("IsPathingForCaller")] private readonly Func<bool> _isPathingForCaller = null!;
    [EzIPC("PathToTerritory")] private readonly Func<uint, MovementOptions?, Task> _pathToTerritory = null!;
    [EzIPC("PathTo")] private readonly Func<uint, Vector3, MovementOptions?, Task> _pathTo = null!;
    [EzIPC("PathToArea")] private readonly Func<uint, Vector3, float, bool, MovementOptions?, Task> _pathToArea = null!;
    [EzIPC("PathToInteractable")] private readonly Func<uint, Vector3, uint, float, MovementOptions?, Task> _pathToInteractable = null!;
    [EzIPC("PathToInteractableById")] private readonly Func<uint, uint, float, MovementOptions?, Task> _pathToInteractableById = null!;
    [EzIPC("MoveAlongPath")] private readonly Func<Vector3[], bool, Task> _moveAlongPath = null!;
    [EzIPC("PathToNearestInteractable")] private readonly Func<uint[], MovementOptions?, Task> _pathToNearestInteractable = null!;
    [EzIPC("CanReach")] private readonly Func<uint, Vector3, CancellationToken, MovementOptions?, Task<bool>> _canReach = null!;
    [EzIPC("GetFloor")] private readonly Func<Vector3, bool, float, Vector3?> _getFloor = null!;
    [EzIPC("TravelToVesperBay")] private readonly Func<MovementOptions?, Task> _travelToVesperBay = null!;
    [EzIPC("FollowObject")] private readonly Func<ulong, float, float, bool, MovementOptions?, Task> _followObject = null!;
    [EzIPC("GetObjectLocations")] private readonly Func<uint, CancellationToken, Task<(uint TerritoryId, Vector3 Position)[]>> _getObjectLocations = null!;
    [EzIPC("GetLastRouteFailure")] private readonly Func<(string Code, string Message, string Report)> _getLastRouteFailure = null!;
    // Only Tireless Navigation answers these two.
    [EzIPC("GetRouteOwner")] private readonly Func<string> _getRouteOwner = null!;
    [EzIPC("GetProblemReport")] private readonly Func<string> _getProblemReport = null!;
    [EzIPC("BuildZone")] private readonly Func<uint, Task<bool>> _buildZone = null!;
    [EzIPC("GetNavigationStatus")] private readonly Func<string> _getNavigationStatus = null!;
    [EzIPC("GetTravelSettings")] private readonly Func<string> _getTravelSettings = null!;
    [EzIPC("Stop")] private readonly Action _stop = null!;
    [EzIPC("StopAsync")] private readonly Func<Task> _stopAsync = null!;
    [EzIPC("GetUnlocks")] private readonly Func<uint, (byte Kind, uint DataId, uint UnlockId, Vector3 Position, bool Unlocked, bool Available)[]> _getUnlocks = null!;

    [EzIPC("AddAvoidanceArea")] private readonly Func<uint, Vector2[], float, byte, float, Task<string>> _addAvoidanceArea = null!;
    [EzIPC("RemoveAvoidanceArea")] private readonly Func<string, Task<bool>> _removeAvoidanceArea = null!;

    private const byte GroundRoutes = 1;
    private const byte FlightRoutes = 2;
    internal const uint OwnMount = 0;
    internal const uint RouletteMount = uint.MaxValue;
    internal const string UnknownLocation = "UnknownLocation";
    internal const string TargetNotLoaded = "TargetNotLoaded";
    internal const string RouteBroke = "Failed";

    internal const string AtTeleport = "Teleporting";
    private const string OwnWindow = "MappingTheRealm.UI";
    private static readonly TimeSpan PluginCheck = TimeSpan.FromSeconds(5);

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private CancellationTokenSource _beside = new();
    private DateTime _stoppedAt;
    private DateTime _pluginsSeen;
    private bool _walksBack;

    public MappingTheRealmIpc(IDalamudPluginInterface pluginInterface, ILogger<MappingTheRealmIpc> logger, Configuration configuration)
    {
        _pluginInterface = pluginInterface;
        _logger = logger;
        _configuration = configuration;
        _disposalTokens = EzIPC.Init(this, InternalName, SafeWrapper.None);
    }

    public override string InternalName => "MappingTheRealm";
    // MappingTheRealm's own answer is false in loading screens; only builds that replace vnavmesh answer at all.
    public override bool IsReady() => GetReady() != null;
    public bool IsOutdated() => IsTooOld(GetApiVersion(), GetReady());

    internal static bool IsTooOld(int? apiVersion, bool? ready) => apiVersion != null && ready == null;

    private int? GetApiVersion() => IpcInvoke.SafeFunc<int?>(() => _apiVersion(), null);
    private bool? GetReady() => IpcInvoke.SafeFunc<bool?>(() => _isReady(), null);

    public string LastCall { get; private set; } = "";

    public bool? GetPathing() => IpcInvoke.SafeFunc<bool?>(() => _isPathing(), null);
    public bool? GetMoving() => IpcInvoke.SafeFunc<bool?>(() => _isMoving(), null);
    public bool WaitsForOthers() => GetPathing() == true && !IsOwnRouteRunning();
    public string? GetStatus() => IpcInvoke.SafeFunc<string?>(() => _getNavigationStatus(), null);
    public string? RouteText() => WaitsForOthers() ? WaitingText() : StatusText(GetStatus());

    // The plugin's name as the player knows it from the installer.
    public string WaitingText()
    {
        string? blocker = IpcInvoke.SafeFunc<string?>(() => _getRouteOwner(), null);
        return WaitText(_pluginInterface.InstalledPlugins.FirstOrDefault(x => x.InternalName == blocker)?.Name ?? blocker);
    }

    internal static string WaitText(string? blocker) => blocker switch
    {
        null or "" => _L("Waiting for another MappingTheRealm route to finish"),
        OwnWindow => _L("Waiting for the route you started in MappingTheRealm to finish"),
        _ => _LF("Waiting for {0} to finish its MappingTheRealm route", blocker),
    };

    // Tireless Navigation walks back and around by itself when it gets stuck. The original doesn't.
    public bool WalksBack()
    {
        if (DateTime.Now - _pluginsSeen < PluginCheck)
            return _walksBack;

        _pluginsSeen = DateTime.Now;
        return _walksBack = IsFork(_pluginInterface.InstalledPlugins);
    }

    internal static bool IsFork(IEnumerable<IExposedPlugin> plugins)
    {
        string[] loaded = [.. plugins.Where(x => x.IsLoaded).Select(x => x.InternalName)];
        return loaded.Contains(PluginConfigComponent.NavigationFork) && !loaded.Contains("MappingTheRealm");
    }

    // A cancelled route right after this was cancelled from here, not by the player.
    public bool StoppedWithin(TimeSpan time) => DateTime.Now - _stoppedAt < time;

    internal static string? StatusText(string? status) => status switch
    {
        "Walking" or "Move" => _L("Walking"),
        "Flying" => _L("Flying"),
        "Pathfinding" or "Planning" => _L("Finding a route"),
        "WaitingForMesh" => _L("Waiting for the zone map"),
        AtTeleport => _L("Teleporting"),
        "WaitingForTerritory" => _L("Changing zones"),
        "UseAethernet" => _L("Using the aethernet"),
        "UseChocoboPorter" => _L("Taking a chocobo porter"),
        "UseWarp" or "UsePortal" or "UseMoonTravel" or "UseEventPathMove" => _L("Taking a shortcut"),
        _ => null,
    };

    public bool IsOwnRouteRunning() => IpcInvoke.SafeFunc(() => _isPathingForCaller(), false);
    public bool? GetPathfinding() => IpcInvoke.SafeFunc<bool?>(() => _isPathfinding(), null);

    public bool IsMeshBuilding() => GetMeshBuild() is { GroundReady: false };
    public bool IsBusy() => GetPathing() == true || GetPathfinding() == true || GetMoving() == true || IsMeshBuilding();

    // Progress is 0 to 1, or -1 while MappingTheRealm doesn't know it yet.
    public (bool GroundReady, float Progress)? GetMeshBuild() => IpcInvoke.SafeFunc<(bool, float)?>(
        () => _getMeshStatus() is { IsBuilding: true } status ? (status.GroundReady, status.Progress) : null, null);

    public bool AreJumpsOff() => IpcInvoke.SafeFunc(() => !_getJumpsEnabled(), false);

    public Task Follow(ulong objectId, float min, float max)
    {
        LastCall = "FollowObject";
        return Track(() => _followObject(objectId, min, max, false, Queued(null)));
    }

    public Task Approach(ulong objectId, float distance, MovementOptions? options = null)
    {
        LastCall = "FollowObject";
        return Track(() => _followObject(objectId, distance * 0.9f, distance, true, Queued(options)));
    }

    public Task TravelToVesperBay()
    {
        LastCall = "TravelToVesperBay";
        return Track(() => _travelToVesperBay(Queued(null)));
    }

    // Above 0 is yalms to the loaded object; 0 is the game's interaction range.
    // A society's quest mount must not be swapped for the travel mount.
    public Task Travel(uint territoryId, Vector3? position, uint? dataId, float range = 0, MovementOptions? options = null,
        bool keepMount = false)
    {
        options = Options(options, keepMount);
        (LastCall, Func<Task> start) = ((string, Func<Task>))((position, dataId) switch
        {
            ({ } at, { } id) => ("PathToInteractable", () => _pathToInteractable(territoryId, at, id, range, options)),
            ({ } at, _) => ("PathTo", () => _pathTo(territoryId, at, options)),
            (_, { } id) => ("PathToInteractableById", () => _pathToInteractableById(territoryId, id, range, options)),
            _ => ("PathToTerritory", () => _pathToTerritory(territoryId, options)),
        });
        _logger.LogDebug("Asking MappingTheRealm ({Call}) for a route to T{TerritoryId}, position {Position}, object {DataId}, range {Range}{Options}",
            LastCall, territoryId, position?.ToString("G5", CultureInfo.InvariantCulture) ?? "-", dataId?.ToString(CultureInfo.InvariantCulture) ?? "-", range,
            $", {options}");
        return Track(start);
    }

    public Task TravelNear(uint territoryId, Vector3 center, float radius, bool withHeight, MovementOptions? options = null,
        bool keepMount = false)
    {
        _logger.LogDebug("Asking MappingTheRealm for ground within {Radius} of {Center} in T{TerritoryId}", radius,
            center.ToString("G5", CultureInfo.InvariantCulture), territoryId);
        options = Options(options, keepMount);
        LastCall = "PathToArea";
        return Track(() => _pathToArea(territoryId, center, radius, withHeight, options));
    }

    public Task TravelBeside(uint territoryId, Vector3 npc, Func<IEnumerable<Vector3>> look, MovementOptions? options)
    {
        _beside = new();
        CancellationToken token = _beside.Token;
        _logger.LogDebug("Asking MappingTheRealm for a spot near {Npc} in T{TerritoryId}", npc.ToString("G5", CultureInfo.InvariantCulture), territoryId);
        MovementOptions route = Options(options);
        LastCall = "PathToArea";
        return Track(() => Svc.Framework.Run(() => StandingSpot.Walk(
            () => _pathToArea(territoryId, npc, StandingSpot.LookRange, true, route),
            look,
            spot => _canReach(territoryId, spot, token, route),
            spot => _pathToArea(territoryId, spot, StandingSpot.Reach, true, route with { StayInZone = true, LandAndDismount = true }),
            "There is no free spot near the NPC.", token), token));
    }

    // Exactly these points, without planning. Only works while no route is running.
    public Task Walk(Vector3[] points, bool afloat)
    {
        LastCall = "MoveAlongPath";
        return Track(() => _moveAlongPath(points, afloat));
    }

    public Vector3? GetFloor(Vector3 point) => IpcInvoke.SafeFunc<Vector3?>(() => _getFloor(point, false, StandingSpot.Reach), null);

    public Task TravelToNearest(uint[] dataIds)
    {
        _logger.LogDebug("Asking MappingTheRealm for a route to the nearest of {Count} targets", dataIds.Length);
        MovementOptions options = Options(null);
        LastCall = "PathToNearestInteractable";
        return Track(() => _pathToNearestInteractable(dataIds, options));
    }

    private MovementOptions Options(MovementOptions? options, bool keepMount = false) =>
        Queued(WithoutFlight(keepMount ? options : WithMount(options, _configuration.General.TravelMount), _configuration.Advanced.NeverFly));

    internal static MovementOptions Queued(MovementOptions? options) =>
        (options ?? new()) with { ReplaceOwnRoute = true, QueueIfBusy = true };

    internal static MovementOptions? WithoutFlight(MovementOptions? options, bool neverFly) =>
        neverFly ? (options ?? new()) with { UseFlight = false } : options;

    internal static MovementOptions? WithoutJumps(MovementOptions? options, bool skip) =>
        skip ? (options ?? new()) with { UseJumps = false } : options;

    internal static MovementOptions? WithMount(MovementOptions? options, uint mount) => mount switch
    {
        OwnMount => options,
        _ when options?.UseMount == false => options,
        RouletteMount => (options ?? new()) with { UseMountRoulette = true },
        _ => (options ?? new()) with { MountId = mount, UseMountRoulette = false },
    };

    private static Task Track(Func<Task> start)
    {
        Task route;
        try
        {
            route = start();
        }
        catch (Exception e)
        {
            return Task.FromException(e);
        }

        // Otherwise a replaced route logs "Unobserved exception in Task".
        route.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
        return route;
    }

    public Task<bool> CanReach(uint territoryId, Vector3 position, CancellationToken token) =>
        _canReach(territoryId, position, token, null);

    public (byte Kind, uint DataId, uint UnlockId, Vector3 Position, bool Unlocked, bool Available)[] GetUnlocks(uint territoryId) =>
        IpcInvoke.SafeFunc(() => _getUnlocks(territoryId), []);

    public Task<(uint TerritoryId, Vector3 Position)[]> GetLocations(uint dataId) =>
        IpcInvoke.SafeFunc(() => _getObjectLocations(dataId, CancellationToken.None), Task.FromResult<(uint, Vector3)[]>([]));

    public (string Code, string Message, string Report) GetLastFailure() => IpcInvoke.SafeFunc(() => _getLastRouteFailure(), ("", "", ""));

    // Where the character got stuck and what was tried there. Has no names in it.
    // In the background. False when it can't, null when nobody answers.
    public Task<bool>? BuildZone(uint territoryId) => IpcInvoke.SafeFunc<Task<bool>?>(() => _buildZone(territoryId), null);
    public string GetStuckPlaces() => IpcInvoke.SafeFunc(() => _getProblemReport(), "");

    public string? GetTravelSettings() => IpcInvoke.SafeFunc<string?>(() => _getTravelSettings(), null);

    internal static string? FailureCode(Exception? failure) => failure?.GetBaseException().Data["MappingTheRealm.Code"] as string;

    public Task StopAsync()
    {
        Stop();
        return Track(() => _stopAsync());
    }

    // Routes go around the circle if that costs less than the penalty, in yalms. Null: it doesn't know this. On the game's
    // thread the answer is there at once.
    public string? Avoid(uint territoryId, Vector2 center, float radius, bool inFlight, float penalty) => IpcInvoke.SafeFunc<string?>(
        () => _addAvoidanceArea(territoryId, [center], radius, inFlight ? FlightRoutes : GroundRoutes, penalty) is { IsCompletedSuccessfully: true } area
            ? area.Result
            : null, null);

    public void EndAvoid(string id) => IpcInvoke.SafeFunc<Task?>(() => _removeAvoidanceArea(id), null);

    public void Stop()
    {
        _stoppedAt = DateTime.Now;
        _beside.Cancel();
        IpcInvoke.SafeAction(() => _stop(), _logger, "Could not stop MappingTheRealm");
    }

    public void Dispose()
    {
        _beside.Cancel();
        _beside.Dispose();
        DisposeAll(_disposalTokens);
    }

    internal sealed record MovementOptions
    {
        public bool? ReplaceOwnRoute { get; init; }
        public bool? QueueIfBusy { get; init; }
        public bool? StayInZone { get; init; }
        public bool? LandAndDismount { get; init; }
        public bool? UseMount { get; init; }
        public bool? UseMountRoulette { get; init; }
        public uint? MountId { get; init; }
        public bool? UseFlight { get; init; }
        // Also drops from ledges.
        public bool? UseJumps { get; init; }
        public bool? UseSprint { get; init; }
        public uint? MinMountDistance { get; init; }
        public uint? MinRunDistance { get; init; }
        public bool? UseAetherytes { get; init; }
        public bool? UseAethernet { get; init; }
        public bool? UseWarps { get; init; }
        public bool? UseChocoboPorter { get; init; }
        public bool? UseConnectionCheck { get; init; }
        public int? MinimumGilReserve { get; init; }
        public uint[]? ExcludedAetheryteIds { get; init; }
    }
}
