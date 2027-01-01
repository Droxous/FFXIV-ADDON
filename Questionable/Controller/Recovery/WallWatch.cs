namespace Questionable.Controller.Recovery;

// Notices within seconds that a route leads into something invisible, and has MappingTheRealm plan around it.
[RegisterTransient]
internal sealed class WallWatch(
    WallMemory memory,
    Trail trail,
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
    private const float SamePlace = 15;
    // Between two corners it could go back and forth all night.
    private const int MaxInAll = 12;
    // Even walking slowly gets farther than this. Sliding along a wall doesn't.
    internal const float PinnedRadius = 4;
    internal static readonly TimeSpan PinnedLimit = TimeSpan.FromSeconds(8);
    // Tireless Navigation first walks back three times by itself, which takes 14 to 21 seconds.
    internal static readonly TimeSpan PatientLimit = TimeSpan.FromSeconds(20);
    // Caught on a corner: running, but not moving at all.
    internal const float CaughtRadius = 0.75f;
    internal static readonly TimeSpan CaughtLimit = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan CaughtPause = TimeSpan.FromSeconds(1);
    // Running back and forth in front of it.
    internal const float CirclingRadius = 20;
    internal static readonly TimeSpan CirclingLimit = TimeSpan.FromSeconds(45);

    // Planning the same route again stops the character for a moment.
    internal static readonly TimeSpan PlanningPause = TimeSpan.FromSeconds(5);
    // MappingTheRealm gives up by itself after a few tries at the same place.
    internal static readonly TimeSpan GivenUpAfter = TimeSpan.FromSeconds(3);
    // Tireless Navigation has walked back just before, so it doesn't stand still as long.
    internal static readonly TimeSpan GivenUpBySelf = TimeSpan.FromSeconds(1.5);

    // Closer than this, what blocks the way is more often a ledge that only a hop gets over.
    internal const float GoalRadius = 8;

    // Walking a few yalms back.
    internal static readonly TimeSpan BackLimit = TimeSpan.FromSeconds(6);

    private readonly IdleWatch _caught = new(radius: CaughtRadius);
    private readonly IdleWatch _pinned = new(radius: PinnedRadius);
    private readonly IdleWatch _circling = new(radius: CirclingRadius);
    private readonly List<WallMemory.Wall> _found = [];
    private (uint TerritoryId, Vector3 Position)? _goal;
    private int _hits;
    private int _hitsInAll;
    private (uint TerritoryId, Vector3 Position) _hitAt;
    private DateTime? _movedAt;
    private bool _jumpsNeeded;
    private Vector3[] _wayBack = [];
    private bool _backAfloat;
    private Task? _back;
    private DateTime _backUntil;

    // What blocks the way is often a jump over a fence or onto planks that only works on MappingTheRealm's map.
    public bool SkipsJumps { get; private set; }

    // A new destination.
    public void Begin(uint territoryId, Vector3? goal)
    {
        End(arrived: false);
        _goal = goal is { } position ? (territoryId, position) : null;
        _hits = _hitsInAll = 0;
        _movedAt = null;
        SkipsJumps = false;
        _jumpsNeeded = false;
        ForgetWayBack();
        Reset();
        if (configuration.Recovery.Enabled)
            memory.Tell();
    }

    // The same one, in another way.
    public void TryAnew()
    {
        _hits = _hitsInAll = 0;
        Reset();
    }

    // The same one, by a new route.
    public void Reset()
    {
        _caught.Reset();
        _pinned.Reset();
        _circling.Reset();
    }

    // Walking behind an NPC. Close to it, standing still is only waiting for it.
    public EResult Follow(bool lags)
    {
        if (lags)
            return Update();

        if (objectTable[0] is { } player)
            NoteTrail(player);
        Reset();
        return EResult.None;
    }

    private void NoteTrail(IGameObject player)
    {
        if (!condition.Any(ConditionFlag.Jumping, ConditionFlag.Jumping61))
            trail.Add(clientState.TerritoryType, player.Position, IsAfloat());
    }

    public EResult Update()
    {
        if (objectTable[0] is not { } player)
            return EResult.None;

        NoteTrail(player);

        DateTime now = DateTime.Now;
        if (mappingTheRealm.GetMoving() == true)
            _movedAt = now;
        // Jumping at the same place over and over is being stuck, too.
        bool busy = !configuration.Recovery.Enabled || !IsUnderway(_movedAt, now) || mappingTheRealm.WaitsForOthers() || mappingTheRealm.WaitsForSprint() ||
                    gameFunctions.IsOccupied() || condition.Any(ConditionFlag.InCombat, ConditionFlag.Unconscious, ConditionFlag.Casting,
                        ConditionFlag.Casting87, ConditionFlag.Mounting, ConditionFlag.Mounting71, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51);
        bool caught = _caught.Update(this, player.Position, busy || now - _movedAt > CaughtPause, CaughtLimit);
        bool pinned = _pinned.Update(this, player.Position, busy, Limit(WalksBack()));
        bool circling = _circling.Update(this, player.Position, busy, CirclingLimit);
        if (!caught && !pinned && !circling)
            return EResult.None;

        return GoAround(player, caught ? "caught" : pinned ? "pinned" : "circling");
    }

    // It doesn't do that at the surface of the water.
    private bool WalksBack() => mappingTheRealm.WalksBack() && (!condition[ConditionFlag.Swimming] || IsAfloat());

    internal static TimeSpan Limit(bool walksBack) => walksBack ? PatientLimit : PinnedLimit;

    internal static bool StoodStill(TimeSpan idle, bool walksBack) => idle >= (walksBack ? GivenUpBySelf : GivenUpAfter);

    private bool IsAfloat() => condition.Any(ConditionFlag.InFlight, ConditionFlag.Diving);

    public bool IsWalkingBack => _back is { IsCompleted: false };

    // A new route from the same spot would only lead into the same corner again, so the character first walks back the way it came.
    // True until that's done, and the next route has to wait for it.
    public bool StepsBack()
    {
        if (_wayBack.Length == 0)
            return false;

        DateTime now = DateTime.Now;
        if (now > _backUntil || condition[ConditionFlag.InCombat] || _back is { IsCompleted: true })
        {
            if (_back?.Exception?.GetBaseException() is { } failure)
                logger.LogInformation("Couldn't walk all the way back: {Reason}", failure.Message);
            if (_back is { IsCompleted: false })
                mappingTheRealm.Stop();
            ForgetWayBack();
            return false;
        }

        // The old route takes a moment to end.
        if (_back == null && mappingTheRealm.GetPathing() != true)
            _back = mappingTheRealm.Walk(_wayBack, _backAfloat);
        return true;
    }

    public void ForgetWayBack()
    {
        _wayBack = [];
        _back = null;
    }

    // MappingTheRealm doesn't hop over a ledge either when it may not jump, so right before the goal every other try keeps the jumps.
    internal static bool LeavesOutJumps(int hits, bool nearGoal) => !nearGoal || hits % 2 == 0;

    internal static bool IsUnderway(DateTime? movedAt, DateTime now) => now - movedAt < PlanningPause;

    // MappingTheRealm couldn't finish the route. True: it was stuck, and a new route goes around that.
    public bool GaveUp(string? failure)
    {
        if (failure != MappingTheRealmIpc.RouteBroke || !configuration.Recovery.Enabled || !StoodStill(_pinned.Idle, WalksBack()) ||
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
        uint territoryId = clientState.TerritoryType;
        // On a long way there can be several.
        if (_hitAt.TerritoryId != territoryId || Vector3.Distance(_hitAt.Position, player.Position) > SamePlace)
            _hits = 0;
        _hitAt = (territoryId, player.Position);
        // Another try or destination starts over, but the corner is still the same one.
        int level = Math.Clamp(Math.Max(_hits, trail.Caught(territoryId, player.Position)), 0, MaxHits - 1);
        _backAfloat = IsAfloat();
        _wayBack = trail.Back(territoryId, player.Position, Trail.FirstWayBack * (level + 1));
        if (_wayBack.Length == 0 && !_backAfloat)
            _wayBack = Trail.Behind(player.Position, player.Rotation, mappingTheRealm.GetFloor, StandingSpot.Sees);
        _back = null;
        _backUntil = DateTime.Now + BackLimit;
        // The place is in the run log, and with it in the problem report.
        if (_hits is 0 or MaxHits)
            runLog.Add(ERunEvent.Rerouted, _hits == 0
                ? _L("Got caught on something, walking back and going around it")
                : _L("Still caught on something after several ways around it"));
        if (_hits >= MaxHits || _hitsInAll >= MaxInAll)
            return EResult.Enough;

        _hits++;
        _hitsInAll++;
        SkipsJumps = !_jumpsNeeded && LeavesOutJumps(_hits, _goal is { } goal && goal.TerritoryId == territoryId &&
            Vector3.Distance(goal.Position, player.Position) <= GoalRadius);
        WallMemory.Wall wall = WallMemory.Ahead(territoryId, player.Position, player.Rotation, condition[ConditionFlag.InFlight], level);
        logger.LogWarning("Walking into something at {Position} ({Kind}), walking back {Points} points and going around {Wall}", player.Position, kind, _wayBack.Length, wall);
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
