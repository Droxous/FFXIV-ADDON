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

    private readonly IdleWatch _pinned = new(radius: PinnedRadius);
    private readonly IdleWatch _circling = new(radius: CirclingRadius);
    private readonly List<WallMemory.Wall> _found = [];
    private int _hits;

    // A new destination.
    public void Begin()
    {
        End(arrived: false);
        _hits = 0;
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

        bool busy = !configuration.Recovery.Enabled || mappingTheRealm.GetMoving() != true || mappingTheRealm.WaitsForOthers() ||
                    gameFunctions.IsOccupied() || condition.Any(ConditionFlag.InCombat, ConditionFlag.Unconscious, ConditionFlag.Casting,
                        ConditionFlag.Casting87, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.Jumping61);
        bool pinned = _pinned.Update(this, player.Position, busy, PinnedLimit);
        bool circling = _circling.Update(this, player.Position, busy, CirclingLimit);
        if (!pinned && !circling)
            return EResult.None;

        Reset();
        if (_hits >= MaxHits)
            return EResult.Enough;

        WallMemory.Wall wall = WallMemory.Ahead(clientState.TerritoryType, player.Position, player.Rotation, condition[ConditionFlag.InFlight], _hits++);
        logger.LogWarning("Walking into something at {Position} ({Kind}), going around {Wall}", player.Position, pinned ? "pinned" : "circling", wall);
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
        else
            _found.ForEach(memory.Release);
        _found.Clear();
    }
}
