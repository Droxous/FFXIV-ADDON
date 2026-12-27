// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Notices within seconds that a route leads into something invisible, and has MappingTheRealm plan around it.
[RegisterTransient]
internal sealed class WallWatch(
    WallMemory memory,
    MappingTheRealmIpc mappingTheRealm,
    IClientState clientState,
    IObjectTable objectTable,
    ICondition condition,
    GameFunctions gameFunctions,
    RunLog runLog,
    Configuration configuration,
    ILogger<WallWatch> logger)
{
    internal enum EResult
    {
        None,
        // The way around it needs a new route.
        Avoided,
        // Going around it didn't help.
        Enough,
    }

    internal const int MaxHits = 3;
    // Even walking slowly gets farther than this. Sliding along a wall doesn't.
    internal const float PinnedRadius = 4;
    internal static readonly TimeSpan PinnedLimit = TimeSpan.FromSeconds(8);
    // Running back and forth in front of it.
    internal const float CirclingRadius = 20;
    internal static readonly TimeSpan CirclingLimit = TimeSpan.FromSeconds(45);

    // Planning the same route again stops the character for a moment.
    internal static readonly TimeSpan PlanningPause = TimeSpan.FromSeconds(5);
    // MappingTheRealm gives up by itself after a few tries at the same place.
    internal static readonly TimeSpan GivenUpAfter = TimeSpan.FromSeconds(3);

    private readonly IdleWatch _pinned = new(radius: PinnedRadius);
    private readonly IdleWatch _circling = new(radius: CirclingRadius);
    private readonly List<WallMemory.Wall> _found = [];
    private int _hits;
    private DateTime? _movedAt;
    private bool _jumpsNeeded;

    // What blocks the way is often a jump over a fence or onto planks that only works on MappingTheRealm's map.
    public bool SkipsJumps { get; private set; }

    // A new destination.
    public void Begin()
    {
        End(arrived: false);
        _hits = 0;
        _movedAt = null;
        SkipsJumps = false;
        _jumpsNeeded = false;
        Reset();
        if (configuration.Recovery.Enabled)
            memory.Tell();
    }

    // The same one, by a new route.
    public void Reset()
    {
        _pinned.Reset();
        _circling.Reset();
    }

    public EResult Update()
    {
        if (objectTable[0] is not { } player)
            return EResult.None;

        DateTime now = DateTime.Now;
        if (mappingTheRealm.GetMoving() == true)
            _movedAt = now;
        // Jumping at the same place over and over is being stuck, too.
        bool busy = !configuration.Recovery.Enabled || !IsUnderway(_movedAt, now) || mappingTheRealm.WaitsForOthers() ||
                    gameFunctions.IsOccupied() || condition.Any(ConditionFlag.InCombat, ConditionFlag.Unconscious, ConditionFlag.Casting,
                        ConditionFlag.Casting87, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51);
        bool pinned = _pinned.Update(this, player.Position, busy, PinnedLimit);
        bool circling = _circling.Update(this, player.Position, busy, CirclingLimit);
        if (!pinned && !circling)
            return EResult.None;

        return GoAround(player, pinned ? "pinned" : "circling");
    }

    internal static bool IsUnderway(DateTime? movedAt, DateTime now) => now - movedAt < PlanningPause;

    // MappingTheRealm couldn't finish the route. True: it was stuck, and a new route goes around that.
    public bool GaveUp(string? failure)
    {
        if (failure != MappingTheRealmIpc.RouteBroke || !configuration.Recovery.Enabled || _pinned.Idle < GivenUpAfter ||
            objectTable[0] is not { } player || condition[ConditionFlag.InCombat])
            return false;

        return GoAround(player, "given up") == EResult.Avoided;
    }

    // Some places can only be reached by a jump or a drop.
    public bool AllowJumps(string? failure)
    {
        if (!SkipsJumps || failure is MappingTheRealmIpc.TargetNotLoaded or MappingTheRealmIpc.UnknownLocation)
            return false;

        logger.LogInformation("No way without jumps ({Reason}), allowing them again", failure);
        SkipsJumps = false;
        _jumpsNeeded = true;
        Reset();
        return true;
    }

    private EResult GoAround(IGameObject player, string kind)
    {
        Reset();
        if (_hits >= MaxHits)
            return EResult.Enough;

        SkipsJumps = !_jumpsNeeded;
        WallMemory.Wall wall = WallMemory.Ahead(clientState.TerritoryType, player.Position, player.Rotation, condition[ConditionFlag.InFlight], _hits++);
        logger.LogWarning("Walking into something at {Position} ({Kind}), going around {Wall}", player.Position, kind, wall);
        // The old route first, or MappingTheRealm would still follow it.
        mappingTheRealm.Stop();
        memory.Avoid(wall);
        _found.Add(wall);
        return EResult.Avoided;
    }

    public void End(bool arrived)
    {
        if (_found.Count == 0)
            return;

        if (arrived)
        {
            memory.Keep(_found);
            runLog.Add(ERunEvent.Rerouted, _LF("Went around something invisible in {0}", TerritoryData.GetNameAndId(_found[0].TerritoryId)));
        }

        // Otherwise they still count until the plugin is reloaded, or the next try would walk into the same thing.
        _found.Clear();
    }
}
