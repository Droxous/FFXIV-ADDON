using System.Text.RegularExpressions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Questionable.Controller.Steps.Interactions;
using static Questionable.Controller.Steps.ITaskExecutor;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;
using Route = System.Threading.Tasks.Task;

namespace Questionable.Controller.Steps.Movement;

internal static class Travel
{
    // Territory 1 marks steps that must not travel.
    internal static bool CanTravel(QuestStep step) => step.TerritoryId != 1;

    internal static bool Follows(QuestStep step) =>
        step is { Mount: false, InteractionType: EInteractionType.WalkTo or EInteractionType.WaitForNpcAtPosition };

    // Mounting between the fights leaves the escorted NPC behind (1190).
    internal static bool Escorts(QuestSequence sequence) =>
        sequence.Steps.Any(x => x.InteractionType == EInteractionType.WaitForNpcAtPosition || KeepBehind(x) > 0);

    // The NPC notices a player within 50 yalms and gives up on one about 100 behind (4405, 4939).
    internal static float KeepBehind(QuestStep step) =>
        step is
        {
            InteractionType: EInteractionType.WalkTo, Mount: false, DataId: >= 1_000_000 and < 2_000_000,
            StopDistance: { } distance,
        }
            ? distance
            : 0;

    // A teleport leaves the NPC behind, which fails the quest objective (4257).
    internal static bool StaysWithNpc(QuestSequence sequence, QuestStep step) =>
        step.Mount == false && Escorts(sequence) || Follows(step) && sequence.Steps.Count(Follows) > 1;

    // The object marking the spot never turns targetable (787).
    private static bool IsGroundSpot(QuestStep step) =>
        step is { GroundTarget: true, Position: not null, DataId: >= 2_000_000 };

    // MappingTheRealm only arrives once the enemy itself is in reach, and that one walks around (1516).
    private static bool IsItemOnEnemy(QuestStep step) =>
        step is { DataId: < 1_000_000, Position: not null } &&
        (step.InteractionType == EInteractionType.UseItem || step.EnemySpawnType == EEnemySpawnType.AfterItemUse);

    internal static uint? InteractTarget(QuestStep step) => step.InteractionType switch
    {
        _ when IsGroundSpot(step) || IsItemOnEnemy(step) => null,
        EInteractionType.AttuneAetheryte or EInteractionType.RegisterFreeOrFavoredAetheryte => (uint?)step.Aetheryte,
        EInteractionType.AttuneAethernetShard => (uint?)step.AethernetShard,
        // The NPC walks off and turns untargetable (4885).
        EInteractionType.WalkTo or EInteractionType.Jump or EInteractionType.WaitForNpcAtPosition => null,
        // The fight only spawns inside its area (799).
        EInteractionType.Combat when step.EnemySpawnType == EEnemySpawnType.AutoOnEnterArea => null,
        // The id can be the quest's NPC, far from the hunting ground (1958).
        EInteractionType.Combat when step.EnemySpawnType is EEnemySpawnType.OverworldEnemies or EEnemySpawnType.FateEnemies
            or EEnemySpawnType.FinishCombatIfAny => null,
        _ => step.DataId,
    };

    // MappingTheRealm otherwise stops at interaction range (2001481).
    internal static float StopRange(QuestSequence sequence, QuestStep step) => step switch
    {
        // These reach 15 y, and some of their targets hang in the air (2173).
        { Action: EAction.BuffetSanuwa or EAction.Roar, DataId: not null } => step.StopDistance ?? 15f,
        { InteractionType: EInteractionType.Action, DataId: not null } => step.StopDistance ?? 3f,
        // Nobody can stand in the middle of an object, so an exact route to it never ends (939).
        _ when IsGroundSpot(step) => 2f,
        { EnemySpawnType: EEnemySpawnType.AutoOnEnterArea } when sequence.Steps.Any(x => x.DataId != null && x.Position == step.Position) => 2f,
        _ => 0,
    };

    // A fight can end out of reach, and no step moves closer on its own (4875, 952).
    internal static bool RedoAfterFight(QuestStep step) => InteractTarget(step) != null || IsGroundSpot(step) || IsItemOnEnemy(step) ||
        step.InteractionType is EInteractionType.UseItem or EInteractionType.Emote or EInteractionType.Say;

    // A mounted jump misses the landing and never ends (3360).
    internal static bool OnFoot(QuestStep step) =>
        step.Mount == false || step is { InteractionType: EInteractionType.Jump, Mount: null };

    internal static bool NeedsIcon(QuestStep step) =>
        step.InteractionType is EInteractionType.Interact or EInteractionType.CompleteQuest && !Interact.SkipsMarkerCheck(step);

    // MappingTheRealm drops from any height, and the fight then starts at 1 HP (939).
    internal static bool LeadsToFight(QuestStep step) => step.InteractionType == EInteractionType.Combat;

    // Walking onto the NPC's waypoint gets the player seen (4886).
    // There is no ground to walk to near a target that hangs high (68).
    internal static float HoldBack(QuestStep step) =>
        step is
        {
            InteractionType: EInteractionType.WalkTo or EInteractionType.WaitForNpcAtPosition or EInteractionType.Action,
            StopDistance: { } distance
        } && KeepBehind(step) == 0
            ? distance
            : 0;

    // Most quest items only reach 3 yalms, and no step moves closer on its own.
    internal static float StandRange(QuestStep step) =>
        step.InteractionType is EInteractionType.Interact or EInteractionType.AcceptQuest or EInteractionType.CompleteQuest
            or EInteractionType.SinglePlayerDuty or EInteractionType.PurchaseItem or EInteractionType.UnlockTaxiStand
            ? StandingSpot.Farthest
            : 2f;

    internal sealed record Task(uint TerritoryId, Vector3? Position, uint? DataId, float Range = 0, bool Walk = false,
        uint? Leader = null, bool OnFoot = false, uint[]? AnyOf = null, float StopWithin = 0, bool Redo = false,
        bool StayInZone = false, float StandWithin = StandingSpot.Farthest, float KeepBehind = 0,
        bool NeedsIcon = false, bool Fight = false) : ITask
    {
        public bool ShouldRedoOnInterrupt() => Redo;

        public override string ToString() => AnyOf != null
            ? $"Travel(nearest of {AnyOf.Length})"
            : $"Travel({TerritoryData.GetNameAndId(TerritoryId)})";
    }

    internal sealed class Executor(MappingTheRealmIpc mappingTheRealm, IClientState clientState,
        ICondition condition, IObjectTable objectTable, GameFunctions gameFunctions,
        TravelMemory memory, ShownBook shown, WallWatch walls, RunLog runLog, Configuration configuration, ILogger<Executor> logger)
        : TaskExecutor<Task>, IStoppable, IDebugStateProvider
    {
        private static readonly TimeSpan SpotWait = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan PauseLimit = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan StandStill = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan TargetWait = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan HangLimit = TimeSpan.FromSeconds(75);
        private static readonly TimeSpan PlanLimit = TimeSpan.FromSeconds(45);
        private static readonly TimeSpan StrayLimit = TimeSpan.FromMinutes(3);
        private static readonly TimeSpan ZoneLimit = TimeSpan.FromMinutes(12);
        private const float CloserBy = 5;
        // Another plugin's route goes first, but not for ever.
        private static readonly TimeSpan BlockLimit = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan CancelPause = TimeSpan.FromMinutes(1);
        private const int MaxCancels = 5;
        private const int MaxMissing = 5;
        private static readonly TimeSpan TeleportSettle = TimeSpan.FromSeconds(1.5);
        private static readonly TimeSpan TeleportLimit = TimeSpan.FromSeconds(25);
        private const float NearbyRadius = 4;
        private static readonly MappingTheRealmIpc.MovementOptions WalkOptions = new() { UseMount = false, UseSprint = false };
        // A teleport takes away a society's quest mount (2178); carrying blocks teleports (5204).
        internal static readonly MappingTheRealmIpc.MovementOptions QuestMountOptions = new()
        {
            UseMount = true,
            UseAetherytes = false,
            UseAethernet = false,
            UseWarps = false,
            UseChocoboPorter = false,
        };
        internal static readonly MappingTheRealmIpc.MovementOptions CarryOptions = new()
        {
            UseMount = false,
            UseSprint = false,
            UseAetherytes = false,
            UseAethernet = false,
            UseWarps = false,
            UseChocoboPorter = false,
        };
        // A teleport leaves the area where a quest's borrowed outfit lasts (4403).
        internal static readonly MappingTheRealmIpc.MovementOptions GuiseOptions = new()
        {
            UseAetherytes = false,
            UseAethernet = false,
            UseWarps = false,
            UseChocoboPorter = false,
            StayInZone = true,
        };
        private static readonly TimeSpan JumpStall = TimeSpan.FromMinutes(3);
        private static readonly TimeSpan JumpWait = TimeSpan.FromMinutes(20);
        private const uint VesperBayTicket = 30362;
        internal static readonly Vector3 VesperBay = new(-408.92343f, 23.167036f, -351.16223f);

        private Route? _route;
        private Route? _walk;
        private DateTime _walkSince;
        private int _walkFails;
        private Task<(uint TerritoryId, Vector3 Position)[]>? _spots;
        private Vector3? _stoodAt;
        private DateTime _stoodSince;
        private bool _started;
        private uint _zone;
        private bool _byPosition;
        private bool _escort;
        private bool _escortTried;
        private DateTime? _catchUpSince;
        private bool _pace;
        private (float Min, float Max) _range;
        private Vector3? _leaderAt;
        private DateTime _leaderMoved;
        private DateTime? _leaderGoneSince;
        private bool _waiting;
        private DateTime _readyAfter;
        private bool _following;
        private bool _ticketTried;
        private bool _onTicket;
        private bool _standTried;
        private bool _standing;
        private bool _retried;
        private bool _needsJumps;
        private bool _withoutJumps;
        private bool _mayJump;
        private Route? _jumps;
        private DateTime _jumpsStart;
        private DateTime _jumpsSince;
        private float _jumpsDone;
        private bool _awaitsJumps;
        private DateTime? _leftOpening;
        private DateTime? _missingSince;
        private TravelLadder _ladder = new(null);
        private string _spot = "";
        private ShownWay? _shownWay;
        private bool _usesShown;
        private bool _toShown;
        private int _nextJump;
        private bool _farTried;
        private DateTime? _teleportSince;
        private bool _teleportLoading;
        private bool _teleportCast;
        private Vector3 _hangAt;
        private DateTime? _hangSince;
        private DateTime? _planSince;
        private float _closest;
        private DateTime _closerAt;
        private DateTime _cancelledAt;
        private int _cancels;
        private int _missingTargets;
        private DateTime? _blockedSince;
        private bool _atTeleport;
        private DateTime _updatedAt;

        protected override bool Start()
        {
            _route = null;
            _started = false;
            _following = false;
            _walk = null;
            _walkFails = 0;
            _ticketTried = false;
            _standTried = false;
            _retried = false;
            _needsJumps = _awaitsJumps = false;
            _mayJump = !Task.Fight;
            _jumps = null;
            _leaderAt = null;
            _leaderGoneSince = null;
            _stoodAt = null;
            _spots = null;
            _cancelledAt = DateTime.MinValue;
            _cancels = 0;
            _missingTargets = 0;
            _blockedSince = null;
            _atTeleport = false;
            _missingSince = null;
            _farTried = false;
            _teleportSince = null;
            _hangSince = null;
            _planSince = null;
            _spot = TravelMemory.Key(Task.TerritoryId, Task.Position, Task.DataId);
            _shownWay = configuration.Recovery.Enabled && Task is { Walk: false, StayInZone: false, StopWithin: 0, AnyOf: null } ? shown.WayTo(_spot) : null;
            _usesShown = false;
            _toShown = false;
            _ladder = new(_shownWay != null ? ETravelTry.Shown : configuration.Recovery.Enabled ? memory.Get(_spot) : null);
            _zone = clientState.TerritoryType;
            if (Task.Position == null && _zone == Task.TerritoryId)
                return false;
            // No route leads back into an opening zone; the opening quest finishes a moment after leaving it (39).
            _leftOpening = LeftOpening(Task.TerritoryId, _zone) ? DateTime.Now : null;
            if (_leftOpening != null)
            {
                logger.LogInformation("{Zone} is an opening zone the player has left, waiting for the quest to move on", Task.TerritoryId);
                return true;
            }
            if (HeldBack())
                return false;

            _byPosition = false;
            _escort = Task.DataId is { } escorted && NearPlayer(escorted);
            _escortTried = _escort;
            _catchUpSince = null;
            if (_escort)
                logger.LogInformation("{DataId} walks with the player, travelling to the step's position", Task.DataId);
            // The leader waits ahead of the player (4798).
            _pace = Task.KeepBehind > 0 ||
                Task is { Walk: true, Leader: { } leader, Position: { } goal } && _zone == Task.TerritoryId &&
                gameFunctions.FindObjectByDataId(leader) is { } npc && Vector3.Distance(npc.Position, goal) > 8;
            if (_pace)
                logger.LogInformation("Walking behind {Leader}", Task.Leader);

            if (!mappingTheRealm.IsReady())
                throw NeedsPlayerException.PluginMissing(Brand.Navigation, _LE("travel between zones"));

            // A route from a stopped run can still be moving.
            mappingTheRealm.Stop();
            if (Task is { DataId: { } id, Position: not null })
                _spots = mappingTheRealm.GetLocations(id);
            walls.Begin(Task.TerritoryId, Task.Position);
            Restart(TimeSpan.Zero);
            return true;
        }

        private string Call => mappingTheRealm.LastCall;

        // By id MappingTheRealm goes to the first spot it knows, not where the NPC or object stands during the quest (4358).
        private bool UseId => Task.DataId != null && !_byPosition &&
            (Task.Position is not { } spot ||
             _spots is { IsCompletedSuccessfully: true } known && IsOnlySpot(known.Result, Task.TerritoryId, spot));

        private bool TravelsById => _ladder.Current == ETravelTry.OtherTarget && Task is { DataId: not null, Position: not null }
            ? !UseId
            : UseId;

        internal static bool IsOnlySpot((uint TerritoryId, Vector3 Position)[] known, uint zone, Vector3 at) =>
            known.Where(x => x.TerritoryId == zone).ToArray() is [var only] && Vector3.Distance(only.Position, at) <= 1;

        private bool OnQuestMount => gameFunctions.IsQuestMount(GameFunctions.GetMountId());

        private bool HeldBack() =>
            Task.Position is { } spot && objectTable[0] is { } player &&
            IsHeldBack(Task.StopWithin, _zone == Task.TerritoryId, Vector3.Distance(player.Position, spot));

        internal static bool WaitsInDuty(bool inDuty, bool inStepZone) => inDuty && !inStepZone;

        internal static bool IsHeldBack(float stopWithin, bool inStepZone, float gap) =>
            stopWithin > 0 && inStepZone && gap <= stopWithin;

        // A route to an escorted NPC ends where the player stands (4797).
        private bool NearPlayer(uint id) =>
            Task is { Position: { } spot } && _zone == Task.TerritoryId &&
            gameFunctions.FindObjectByDataId(id) is { } target && objectTable[0] is { } player &&
            WalksAlong(Vector3.Distance(target.Position, player.Position), Vector3.Distance(target.Position, spot),
                Task.NeedsIcon && target.ObjectKind == ObjectKind.EventNpc && !GameFunctions.HasIcon(target));

        // A guide only gets its quest icon at the goal, other NPCs can stand up to 9 off their spot (4358, 5199).
        internal static bool WalksAlong(float toPlayer, float toSpot, bool lacksIcon) =>
            toPlayer < 10 && toSpot > (lacksIcon ? 3 : 10);

        private bool Followed(uint id) =>
            gameFunctions.FindObjectByDataId(id) is not { } target || objectTable[0] is not { } player ||
            Vector3.Distance(target.Position, player.Position) < 10;

        private void Restart(TimeSpan settle)
        {
            _route = null;
            _started = false;
            _onTicket = false;
            _standing = false;
            _withoutJumps = false;
            _waiting = true;
            _hangSince = null;
            _planSince = null;
            _blockedSince = null;
            walls.Reset();
            StartMeasuring();
            _readyAfter = DateTime.Now + settle;
        }

        private TravelLadder.Limits GetLimits()
        {
            bool tied = OnQuestMount || Task.StayInZone || Task.Walk || Task.AnyOf != null || _escort ||
                gameFunctions.IsMountOrSprintBlocked() || gameFunctions.HasStatus(EStatus.Guise);
            return new(Task.DataId != null, Task.Position != null && !Task.Walk, clientState.TerritoryType == Task.TerritoryId,
                MayTeleport: !tied && !condition.Any(ConditionFlag.InCombat, ConditionFlag.BoundByDuty),
                MayFly: !tied && !configuration.Advanced.NeverFly && GameFunctions.IsFlyingUnlocked(Task.TerritoryId),
                AtTeleport: _atTeleport, Planning: PlansTooLong);
        }

        private bool TryOtherWay(string reason)
        {
            // Without MappingTheRealm every way fails at once.
            if (!configuration.Recovery.Enabled || !mappingTheRealm.IsReady())
                return false;

            if (memory.Get(_spot) == _ladder.Current)
                memory.Forget(_spot);
            if (_usesShown)
                shown.NoteWay(_spot, worked: false);
            _usesShown = _toShown = false;
            TravelLadder.Limits limits = GetLimits();
            while (_ladder.Next(limits))
            {
                if (_ladder.Current == ETravelTry.FromAetheryte && !TeleportInZone(Task.TerritoryId, cast: false))
                    continue;

                walls.TryAnew();
                logger.LogWarning("The route to {Spot} failed, trying it another way ({Way}): {Reason}", _spot, _ladder.Current, reason);
                mappingTheRealm.Stop();
                if (_ladder.Current == ETravelTry.FromAetheryte)
                {
                    _teleportSince = DateTime.Now;
                    _teleportCast = false;
                    _teleportLoading = false;
                    walls.ForgetWayBack();
                }

                Restart(TravelLadder.WaitBefore(_ladder.Current));
                return true;
            }

            return false;
        }

        // Starting over from an aetheryte also gets the player out of holes and off roofs.
        private unsafe bool TeleportInZone(uint territoryId, bool cast)
        {
            Telepo* telepo = Telepo.Instance();
            if (telepo == null || condition.Any(ConditionFlag.InCombat, ConditionFlag.Casting, ConditionFlag.BoundByDuty))
                return false;

            telepo->UpdateAetheryteList();
            foreach (TeleportInfo info in telepo->TeleportList)
                if (info.TerritoryId == territoryId && info.SubIndex == 0)
                    return !cast || telepo->Teleport(info.AetheryteId, info.SubIndex);
            return false;
        }

        private bool Teleporting()
        {
            if (_teleportSince is not { } since)
                return false;

            // Moving would break the cast, and the character glides on a little after a stop.
            if (!_teleportCast)
            {
                if (DateTime.Now - since < TeleportSettle || !EzThrottler.Throttle("Travel.Teleport", 1000))
                    return true;
                if (TeleportInZone(Task.TerritoryId, cast: true))
                {
                    _teleportCast = true;
                    _teleportSince = DateTime.Now;
                    return true;
                }

                if (DateTime.Now - since < TeleportLimit)
                    return true;
            }

            bool loading = condition.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51);
            _teleportLoading |= loading;
            if (loading || !_teleportLoading && DateTime.Now - since < TeleportLimit)
                return true;

            _teleportSince = null;
            Restart(TimeSpan.FromSeconds(2));
            return false;
        }

        // MappingTheRealm can keep a route open without moving the player any more.
        private bool Hangs()
        {
            // In a duty MappingTheRealm waits for the jumps of its map before it gives up.
            if (!configuration.Recovery.Enabled || objectTable[0]?.Position is not { } here ||
                condition[ConditionFlag.BoundByDuty] && mappingTheRealm.GetMeshBuild() != null || mappingTheRealm.IsMeshBuilding() || mappingTheRealm.WaitsForOthers() || mappingTheRealm.WaitsForSprint() || gameFunctions.IsOccupied() || condition.Any(ConditionFlag.InCombat,
                    ConditionFlag.Unconscious, ConditionFlag.Casting, ConditionFlag.Casting87, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51))
            {
                _hangSince = null;
                _planSince = null;
                return false;
            }

            if (_hangSince == null || Vector3.Distance(here, _hangAt) > 1)
            {
                _hangAt = here;
                _hangSince = DateTime.Now;
                _planSince = null;
            }

            // Planning to another zone can take longer.
            _planSince = clientState.TerritoryType == Task.TerritoryId && IsPlanning(mappingTheRealm.GetStatus()) ? _planSince ?? DateTime.Now : null;
            return DateTime.Now - _hangSince > HangLimit || PlansTooLong;
        }

        private bool PlansTooLong => DateTime.Now - _planSince > PlanLimit;

        internal static bool IsPlanning(string? status) => status is "Planning" or "Pathfinding";

        private void StartMeasuring() => (_closest, _closerAt) = (float.MaxValue, DateTime.Now);

        // Running in circles or back and forth never stands still long enough to count as hanging.
        private bool Strays()
        {
            if (!configuration.Recovery.Enabled || mappingTheRealm.WaitsForOthers() || mappingTheRealm.IsMeshBuilding() ||
                condition[ConditionFlag.BoundByDuty])
            {
                StartMeasuring();
                return false;
            }

            bool here = clientState.TerritoryType == Task.TerritoryId;
            if (here && Goal is { } goal && objectTable[0]?.Position is { } position && Vector3.Distance(position, goal) is var gap && gap < _closest - CloserBy)
                (_closest, _closerAt) = (gap, DateTime.Now);
            return IsStray(here && Goal != null, DateTime.Now - _closerAt);
        }

        private bool IsBlocked()
        {
            _blockedSince = mappingTheRealm.WaitsForOthers() ? _blockedSince ?? DateTime.Now : null;
            return configuration.Recovery.Enabled && DateTime.Now - _blockedSince > BlockLimit;
        }

        // Planning again after a failed teleport still belongs to it.
        internal static bool FailsAtTeleport(bool before, string? status) => status switch
        {
            MappingTheRealmIpc.AtTeleport => true,
            null or "Idle" or "Planning" or "Pathfinding" or "WaitingForMesh" => before,
            _ => false,
        };

        // A loading screen, a reload of MappingTheRealm or another part of this plugin can cancel a route, too.
        private bool CancelledByPlayer() =>
            mappingTheRealm.IsReady() && clientState.IsLoggedIn && !mappingTheRealm.StoppedWithin(TimeSpan.FromSeconds(3)) &&
            !condition.Any(ConditionFlag.Unconscious, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51);

        // Another plugin can't be told apart from the player, so only a second time in a row counts as the player's wish.
        internal static bool GoesOnAfterCancel(bool byPlayer, TimeSpan sinceLast, int cancels) =>
            byPlayer ? sinceLast > CancelPause : cancels < MaxCancels;

        // MappingTheRealm only names the target it chose in the text.
        internal static uint? MissingOf(uint[] targets, string message) =>
            Regex.Matches(message, @"\btarget (\d+)\b").Select(x => uint.TryParse(x.Groups[1].Value, CultureInfo.InvariantCulture, out uint id) ? id : 0)
                .Where(targets.Contains).Select(x => (uint?)x).FirstOrDefault();

        internal static bool IsStray(bool knowsGoal, TimeSpan noCloser) => noCloser > (knowsGoal ? StrayLimit : ZoneLimit);

        internal static bool IsFarOff(Task task, bool escort, float gap) =>
            task is { Position: not null, Walk: false, StopWithin: 0 } && !escort && gap > task.Range + 10;

        // The nearer of the target and the step's spot: an NPC may have walked off.
        private float Gap()
        {
            if (objectTable[0]?.Position is not { } here)
                return 0;

            float gap = float.MaxValue;
            if (Task.Position is { } spot)
                gap = Vector2.Distance(new(here.X, here.Z), new(spot.X, spot.Z));
            if (Task.DataId is { } id && gameFunctions.FindObjectByDataId(id)?.Position is { } target)
                gap = Math.Min(gap, Vector2.Distance(new(here.X, here.Z), new(target.X, target.Z)));
            return gap;
        }

        // A route on foot started while the ground mesh is still building can fail. A teleport away doesn't need it.
        internal static bool NeedsMapHere(uint target, uint here) => target == 0 || target == here;

        private void TryGo()
        {
            if (DateTime.Now < _readyAfter || NeedsMapHere(Task.TerritoryId, clientState.TerritoryType) && mappingTheRealm.IsMeshBuilding() ||
                _spots is { IsCompleted: false } && DateTime.Now - _readyAfter < SpotWait || (_awaitsJumps = _needsJumps && AwaitsJumps()))
                return;
            // There is no route out of a duty (261, 1640).
            if (WaitsInDuty(condition[ConditionFlag.BoundByDuty], clientState.TerritoryType == Task.TerritoryId))
                return;

            _waiting = false;
            if (Task.AnyOf is { } targets)
            {
                _route = mappingTheRealm.TravelToNearest(memory.Present(targets, DateTime.Now));
                return;
            }

            bool questMount = OnQuestMount;
            bool here = clientState.TerritoryType == Task.TerritoryId;
            if (!here)
                mappingTheRealm.BuildZone(Task.TerritoryId);

            if (!_ticketTried && !questMount && !gameFunctions.IsMountOrSprintBlocked() && HasTicket() &&
                UsesVesperTicket(Task.TerritoryId, Task.Position, clientState.TerritoryType))
            {
                if (condition[ConditionFlag.Mounted])
                {
                    gameFunctions.Unmount();
                    Restart(TimeSpan.FromSeconds(1));
                    return;
                }

                _ticketTried = true;
                _onTicket = true;
                logger.LogInformation("Using a Vesper Bay aetheryte ticket");
                _route = mappingTheRealm.TravelToVesperBay();
                return;
            }
            // A full route starts too slowly to follow a leader.
            if (_pace && here && !questMount)
            {
                if (condition[ConditionFlag.Mounted])
                {
                    gameFunctions.Unmount();
                    _waiting = true;
                    _readyAfter = DateTime.Now.AddSeconds(1);
                    return;
                }

                _following = true;
                _leaderMoved = DateTime.Now;
                return;
            }

            if (Task.Walk && !here && !questMount)
            {
                _route = mappingTheRealm.Travel(Task.TerritoryId, null, null);
                return;
            }

            if (_ladder.Current == ETravelTry.Shown && !_escort && !questMount && GoShown(here))
                return;

            MappingTheRealmIpc.MovementOptions? options = null;
            // MappingTheRealm plans flights on the Amalj'aa mount, which can't fly (1226).
            if (questMount)
                options = MappingTheRealmIpc.WithoutFlight(QuestMountOptions, !gameFunctions.CanFly(GameFunctions.GetMountId()));
            else if (WalksCarrying(here, gameFunctions.IsMountOrSprintBlocked()))
                options = CarryOptions;
            else if (KeepsGuise(here, gameFunctions.HasStatus(EStatus.Guise), Task.Walk))
                options = GuiseOptions;
            // Follow steps fail when you outrun the NPC.
            else if (Task.Walk && here)
                options = WalkOptions;
            if (HasCompany(Task, _escort) || !_mayJump)
                options = (options ?? new()) with { UseJumps = false };
            if (Task.StayInZone)
                options = (options ?? new()) with { UseAetherytes = false, UseWarps = false, UseChocoboPorter = false, StayInZone = here };
            options = MappingTheRealmIpc.WithoutJumps(TravelLadder.Apply(_ladder.Current, options), walls.SkipsJumps);
            _withoutJumps = options?.UseJumps == false;
            if (Snaps(Task))
                options = (options ?? new()) with { MaxGroundSnapDistance = 10 };
            if (!_standTried && !_escort && Stands(Task, _withoutJumps, questMount) &&
                _ladder.Current is not (ETravelTry.OtherTarget or ETravelTry.Nearby))
            {
                _standTried = true;
                _standing = true;
                if (here && StandsBeside())
                {
                    _route = Route.CompletedTask;
                    return;
                }

                logger.LogInformation("Going to a spot near {DataId}", Task.DataId);
                _route = mappingTheRealm.TravelBeside(Task.TerritoryId, Task.Position!.Value, Task.DataId!.Value, Spots, options, questMount);
                return;
            }

            if (_ladder.Current == ETravelTry.Nearby && !_escort && Task.Position is { } around)
            {
                _route = mappingTheRealm.TravelNear(Task.TerritoryId, around, Math.Max(Task.Range, NearbyRadius), withHeight: true,
                    options, questMount);
                return;
            }

            // With a position MappingTheRealm only looks for the id on the way.
            _route = _escort
                ? mappingTheRealm.Travel(Task.TerritoryId, Task.Position, null, options: options, keepMount: questMount)
                : Task is { DataId: null, Range: > 0, Position: { } spot }
                ? mappingTheRealm.TravelNear(Task.TerritoryId, spot, Task.Range, withHeight: true, options, questMount)
                : mappingTheRealm.Travel(Task.TerritoryId, TravelsById ? null : Task.Position, Task.DataId, Task.Range, options, questMount);
        }

        // To where the way starts, then along it. False: it isn't worth it from here.
        private bool GoShown(bool here)
        {
            if (_shownWay is not { } way || objectTable[0]?.Position is not { } position)
                return false;

            int next = here ? way.Join(position) : -1;
            if (next < 0 && here && way.EndsNear(position))
                return false;

            _usesShown = true;
            _toShown = next < 0;
            if (_toShown)
                _route = mappingTheRealm.Travel(Task.TerritoryId, way.Points[0].At, null);
            else if (next == way.Points.Count)
                _route = Route.CompletedTask;
            // A jump on a mount may take off.
            else if (condition[ConditionFlag.Mounted] && way.NextJump(next) >= 0)
            {
                gameFunctions.Unmount();
                _waiting = true;
                _readyAfter = DateTime.Now.AddSeconds(1);
            }
            else
            {
                logger.LogInformation("Going to {Spot} the way it was shown, from point {Next} of {Count}", _spot, next, way.Points.Count);
                _nextJump = next;
                _route = mappingTheRealm.Walk([.. way.Points.Skip(next).Select(x => x.At)], afloat: false);
            }

            return true;
        }

        private void JumpAsShown()
        {
            if (!_usesShown || _toShown || _shownWay is not { } way || way.NextJump(_nextJump) is not (>= 0 and var at) ||
                objectTable[0]?.Position is not { } position || Vector3.Distance(position, way.Points[at].At) > 1)
                return;

            _nextJump = at + 1;
            gameFunctions.Jump();
        }

        // MappingTheRealm walks a zone before its jumps are known, and then finds no route that needs one.
        private bool AwaitsJumps()
        {
            DateTime now = DateTime.Now;
            (bool GroundReady, float Progress)? build = mappingTheRealm.GetMeshBuild();
            if (build is { } running && running.Progress != _jumpsDone)
                (_jumpsDone, _jumpsSince) = (running.Progress, now);
            if (!mappingTheRealm.LacksJumps() || IsJumpWaitOver(now - _jumpsSince, now - _jumpsStart))
                return false;
            if (build != null)
                return true;

            _jumps ??= mappingTheRealm.BuildJumps(clientState.TerritoryType);
            return _jumps is { IsCompleted: false };
        }

        // Every try starts here again, so giving up while the map still grows would only repeat the wait.
        internal static bool IsJumpWaitOver(TimeSpan stalled, TimeSpan waited) => stalled > JumpStall || waited > JumpWait;

        // Standing still for this isn't being stuck.
        internal bool WaitsForMap => _awaitsJumps && _waiting;

        // A drop leaves the NPC behind.
        internal static bool HasCompany(Task task, bool escort) => escort || task.Walk && (task.Leader != null || task.StayInZone);

        // The game's own spots can hang above the ground or a cut-off ledge (3461, 98).
        internal static bool Snaps(Task task) => task is { DataId: null, Position: not null, Range: 0 };

        // MappingTheRealm measures the way to a spot with jumps, also when the trip can't use them.
        // The walk to a spot ends the ride, and items and actions still need a society's quest mount (3061).
        internal static bool Stands(Task task, bool withoutJumps = false, bool questMount = false) =>
            !withoutJumps && (!questMount || task.StandWithin >= StandingSpot.Farthest) &&
            task is { DataId: >= 1_000_000 and < 2_000_000, Position: not null, Range: 0, Walk: false };

        private bool StandsBeside() =>
            !condition[ConditionFlag.Mounted] && objectTable[0] is { } player &&
            gameFunctions.FindObjectByDataId(Task.DataId!.Value) is { } npc &&
            StandingSpot.InReach(npc.Position, player.Position, Task.StandWithin);

        private Vector3[] Spots()
        {
            if (clientState.TerritoryType != Task.TerritoryId || objectTable[0]?.Position is not { } here || Goal is not { } npc ||
                Vector3.Distance(here, npc) > StandingSpot.LookRange)
                return [];
            return StandingSpot.Around(npc, here, StandingSpot.Others(objectTable, here), mappingTheRealm.GetFloor,
                spot => StandingSpot.Sees(spot, npc), spot => StandingSpot.CanLand(spot, here), Task.StandWithin);
        }

        // Passing the NPC fails the step, and a resting one waits until the player is close (4798).
        // Farther behind than it ever stays on purpose.
        private const float LagDistance = 10;
        private static readonly TimeSpan LeaderGoneLimit = TimeSpan.FromSeconds(10);

        internal static (float Min, float Max) FollowRange(bool resting, float behind) =>
            behind > 5 ? (behind - 10, behind) : resting ? (1.8f, 2) : (3, 5);

        // An NPC that lost the player jumps back to its start, turns invisible or stays put.
        internal static bool LostLeader(bool loaded, float jump, TimeSpan still) =>
            jump > 20 || still > TimeSpan.FromSeconds(loaded ? 60 : 10);

        private ETaskResult Pace(Vector3 goal, IGameObject leader)
        {
            Vector3 npc = leader.Position;
            if (Vector3.Distance(npc, goal) <= 8)
            {
                walls.End(arrived: true);
                mappingTheRealm.Stop();
                return ETaskResult.TaskComplete;
            }

            if (walls.StepsBack())
                return ETaskResult.StillRunning;

            switch (walls.Follow(objectTable[0] is { } player && Vector3.Distance(player.Position, npc) > LagDistance + Task.KeepBehind))
            {
                case WallWatch.EResult.Avoided:
                    // Follows again once it has walked back.
                    _walk = null;
                    return ETaskResult.StillRunning;
                case WallWatch.EResult.Enough:
                    walls.End(arrived: false);
                    mappingTheRealm.Stop();
                    throw new TaskException(_LE("Got stuck while following the NPC"));
            }

            if (_leaderAt is not { } last || Vector3.Distance(last, npc) > 0.5f)
            {
                _leaderAt = npc;
                _leaderMoved = DateTime.Now;
            }

            bool resting = DateTime.Now - _leaderMoved > TimeSpan.FromSeconds(2);
            if (_walk is { IsFaulted: true } failed)
            {
                if (!EzThrottler.Throttle("Travel.WalkBehind", 1000))
                    return ETaskResult.StillRunning;

                string reason = failed.Exception!.GetBaseException().Message;
                if (DateTime.Now - _walkSince > TimeSpan.FromSeconds(10))
                    _walkFails = 0;
                if (++_walkFails >= 3)
                    throw new TaskException(_LE("MappingTheRealm couldn't walk behind the NPC: {0}", reason));
                logger.LogWarning("Tireless Navigation couldn't walk behind {Leader}, trying again: {Reason}", Task.Leader, reason);
            }

            (float Min, float Max) range = FollowRange(resting, Task.KeepBehind);
            if (_walk is not { IsCompleted: false } || range != _range)
            {
                _range = range;
                _walkSince = DateTime.Now;
                _walk = mappingTheRealm.Follow(leader.GameObjectId, range.Min, range.Max);
            }

            return ETaskResult.StillRunning;
        }

        private ETaskResult Tail(IGameObject? npc)
        {
            Vector3 goal = Task.Position!.Value;
            // In a cutscene the NPC is gone for a while.
            if (gameFunctions.IsOccupied())
                _leaderMoved = DateTime.Now;
            float jump = npc != null && _leaderAt is { } last ? Vector3.Distance(last, npc.Position) : 0;
            if ((npc == null || Vector3.Distance(npc.Position, goal) > 8) &&
                LostLeader(npc != null, jump, DateTime.Now - _leaderMoved))
            {
                logger.LogWarning("Lost {Leader} (at {Position}, jumped {Jump:F1} y), starting over", Task.Leader, npc?.Position, jump);
                walls.End(arrived: false);
                mappingTheRealm.Stop();
                return ETaskResult.RestartSequence;
            }

            return npc != null ? Pace(goal, npc) : ETaskResult.StillRunning;
        }

        private ETaskResult FollowLeader()
        {
            if (gameFunctions.FindObjectByDataId(Task.Leader!.Value) is var npc && Task.KeepBehind > 0)
                return Tail(npc);

            if (npc != null)
            {
                _leaderGoneSince = null;
                return Pace(Task.Position!.Value, npc);
            }

            // In a cutscene the NPC is gone for a while.
            if (gameFunctions.IsOccupied())
                _leaderGoneSince = null;
            _leaderGoneSince ??= DateTime.Now;
            if (DateTime.Now - _leaderGoneSince < LeaderGoneLimit)
                return ETaskResult.StillRunning;

            logger.LogWarning("{Leader} is out of sight, going on to where it leads", Task.Leader);
            _pace = _following = false;
            _walk = null;
            mappingTheRealm.Stop();
            Restart(TimeSpan.Zero);
            return ETaskResult.StillRunning;
        }

        internal static bool UsesVesperTicket(uint targetZone, Vector3? target, uint currentZone) =>
            currentZone is not (140 or 212) && // Western Thanalan, The Waking Sands
            (targetZone == 212 || targetZone == 140 && target is { } at && Vector3.Distance(at, VesperBay) < 200);

        private static unsafe bool HasTicket() =>
            InventoryManager.Instance()->GetInventoryItemCount(VesperBayTicket) > 0;

        internal static bool KeepsGuise(bool inStepZone, bool guised, bool walk) => inStepZone && guised && !walk;

        internal static bool WalksCarrying(bool inStepZone, bool mountBlocked) => inStepZone && mountBlocked;

        internal static bool KeepsRoute(bool routeOpen, bool pathing) => routeOpen && pathing;

        internal static bool LeftOpening(uint target, uint here) => target != here && QuestFunctions.IsOpeningZone(target);

        private Vector3? Goal => GoalOf(_escort,
            Task.DataId is { } id ? gameFunctions.FindObjectByDataId(id)?.Position : null, Task.Position);

        // A follower is always beside the player, so reaching them says nothing about the step's spot (4934).
        internal static Vector3? GoalOf(bool escort, Vector3? target, Vector3? spot) =>
            escort ? spot ?? target : target ?? spot;

        // Nothing was watched during a cutscene or a loading screen, so that time doesn't count as standing still.
        private void SkipPause()
        {
            DateTime now = DateTime.Now;
            TimeSpan pause = now - _updatedAt;
            if (_updatedAt != default && pause > PauseLimit)
            {
                walls.Reset();
                _closerAt += pause;
                _hangSince += pause;
                _planSince += pause;
                _blockedSince += pause;
                _leaderGoneSince += pause;
                _missingSince += pause;
                _leaderMoved += pause;
            }

            _updatedAt = now;
        }

        public override ETaskResult Update()
        {
            SkipPause();
            if (_leftOpening is { } leftAt)
                return DateTime.Now - leftAt < TimeSpan.FromSeconds(10)
                    ? ETaskResult.StillRunning
                    : throw new NeedsPlayerException(_LE("This step is in the opening area, which you can't go back to. Press Start once the next quest shows up."));

            if (Teleporting())
                return ETaskResult.StillRunning;

            if (clientState.TerritoryType != _zone)
            {
                _zone = clientState.TerritoryType;
                _atTeleport = false;
                StartMeasuring();
                // A restart here cancelled MappingTheRealm's next aethernet step.
                if (KeepsRoute(_route is { IsCompleted: false }, mappingTheRealm.IsOwnRouteRunning()))
                    return ETaskResult.StillRunning;

                mappingTheRealm.Stop();
                if (_zone == Task.TerritoryId && Task.Position == null && Task.DataId == null)
                    return ETaskResult.TaskComplete;

                if (_route is not { IsFaulted: true })
                {
                    // The old zone's mesh can still count as ready for a moment.
                    Restart(TimeSpan.FromSeconds(1));
                    return ETaskResult.StillRunning;
                }
            }

            if (HeldBack())
            {
                mappingTheRealm.Stop();
                return ETaskResult.TaskComplete;
            }

            if (_waiting)
            {
                if (walls.StepsBack())
                    return ETaskResult.StillRunning;
                TryGo();
                return ETaskResult.StillRunning;
            }

            if (_following)
                return FollowLeader();

            if (IsBlocked())
            {
                string blocker = mappingTheRealm.WaitingText();
                mappingTheRealm.Stop();
                throw new TaskException(_LE("Waited {0} minutes to travel: {1}", BlockLimit.TotalMinutes, blocker));
            }

            if (mappingTheRealm.IsOwnRouteRunning())
            {
                _started = true;
                JumpAsShown();
                _atTeleport = FailsAtTeleport(_atTeleport, mappingTheRealm.GetStatus());
                WallWatch.EResult wall = walls.Update();
                if (wall == WallWatch.EResult.Avoided)
                {
                    GoAround();
                    return ETaskResult.StillRunning;
                }

                bool hangs = wall == WallWatch.EResult.Enough || Hangs();
                if ((hangs || Strays()) && !TryOtherWay(PlansTooLong ? "still looking for a route" : hangs ? "no movement" : "getting no closer"))
                {
                    walls.End(arrived: false);
                    mappingTheRealm.Stop();
                    throw new TaskException(_LE("MappingTheRealm got no closer to {0}", TerritoryData.GetNameAndId(Task.TerritoryId)));
                }

                return ETaskResult.StillRunning;
            }

            if (_route is not { IsCompleted: true })
                return ETaskResult.StillRunning;

            if (_route.IsFaulted && !_onTicket && _zone == Task.TerritoryId && MappingTheRealmIpc.FailureCode(_route.Exception) is var code &&
                (walls.GaveUp(code) || walls.AllowJumps(code)))
            {
                GoAround();
                return ETaskResult.StillRunning;
            }

            if (_onTicket && !_route.IsCanceled)
            {
                if (_route.Exception?.GetBaseException() is { } refused)
                    logger.LogWarning("Couldn't use the Vesper Bay ticket, travelling normally: {Reason}", refused.Message);
                Restart(TimeSpan.Zero);
                return ETaskResult.StillRunning;
            }

            if (_standing && _route.IsCompletedSuccessfully && gameFunctions.FindObjectByDataId(Task.DataId!.Value) == null)
            {
                _missingSince ??= DateTime.Now;
                if (AwaitTarget(here: false, DateTime.Now - _missingSince.Value) == null)
                    Restart(TimeSpan.Zero);
                return ETaskResult.StillRunning;
            }

            if (_route is { IsFaulted: true } unreached && !_needsJumps && !_withoutJumps &&
                MappingTheRealmIpc.FailureCode(unreached.Exception) == MappingTheRealmIpc.NoRoute && mappingTheRealm.LacksJumps())
            {
                _needsJumps = true;
                _jumpsStart = _jumpsSince = DateTime.Now;
                _jumpsDone = -1;
                if (_standing)
                    _standTried = false;
                logger.LogInformation("No route without this zone's jumps, waiting for them: {Reason}", unreached.Exception!.GetBaseException().Message);
                Restart(TimeSpan.Zero);
                return ETaskResult.StillRunning;
            }

            if (_standing && _route.Exception is { } noSpot && !TriesAgain(MappingTheRealmIpc.FailureCode(noSpot), _zone == Task.TerritoryId))
            {
                logger.LogWarning("Couldn't stand beside {DataId}, travelling to it normally: {Reason}", Task.DataId, noSpot.GetBaseException().Message);
                Restart(TimeSpan.Zero);
                return ETaskResult.StillRunning;
            }

            // Some targets have no known location; only the step's position works for them (1516).
            if (_route is { IsFaulted: true } byId && UseId && Task.Position != null &&
                MappingTheRealmIpc.FailureCode(byId.Exception) == MappingTheRealmIpc.UnknownLocation)
            {
                logger.LogInformation("Tireless Navigation couldn't route to {DataId} ({Reason}), trying the step's position",
                    Task.DataId, byId.Exception!.GetBaseException().Message);
                _byPosition = true;
                Restart(TimeSpan.Zero);
                return ETaskResult.StillRunning;
            }

            if (_route is { IsFaulted: true } missing && Task.DataId is { } target && _zone == Task.TerritoryId &&
                MappingTheRealmIpc.FailureCode(missing.Exception) == MappingTheRealmIpc.TargetNotLoaded)
            {
                if (_missingSince == null)
                    logger.LogInformation("Arrived, but {DataId} isn't there yet, waiting for it", target);
                _missingSince ??= DateTime.Now;
                if (AwaitTarget(gameFunctions.FindObjectByDataId(target)?.IsTargetable == true, DateTime.Now - _missingSince.Value) is { } result)
                    return result;
            }

            if (_route is { IsFaulted: true } walled && !_mayJump &&
                MappingTheRealmIpc.FailureCode(walled.Exception) == MappingTheRealmIpc.NoRoute)
            {
                _mayJump = true;
                logger.LogInformation("No way to the fight without jumps, allowing them: {Reason}", walled.Exception!.GetBaseException().Message);
                Restart(TimeSpan.Zero);
                return ETaskResult.StillRunning;
            }

            if (_route is { IsFaulted: true } broken && !_retried &&
                TriesAgain(MappingTheRealmIpc.FailureCode(broken.Exception), _zone == Task.TerritoryId))
            {
                _retried = true;
                if (_standing)
                    _standTried = false;
                logger.LogWarning("The route broke on the way, trying once more: {Reason}", broken.Exception!.GetBaseException().Message);
                Restart(TimeSpan.Zero);
                return ETaskResult.StillRunning;
            }

            if (_route is { IsFaulted: true } absent && Task.AnyOf is { } anyOf && _missingTargets < MaxMissing &&
                MappingTheRealmIpc.FailureCode(absent.Exception) == MappingTheRealmIpc.TargetNotLoaded &&
                MissingOf(anyOf, absent.Exception!.GetBaseException().Message) is { } gone)
            {
                _missingTargets++;
                memory.NoteMissing(gone, DateTime.Now);
                logger.LogInformation("{DataId} isn't there, going to the next nearest", gone);
                Restart(TimeSpan.Zero);
                return ETaskResult.StillRunning;
            }

            if (_route is { IsFaulted: true } dead && TryOtherWay(dead.Exception!.GetBaseException().Message))
                return ETaskResult.StillRunning;

            if (_route is { IsFaulted: true } faulted)
                throw new TaskException(_LE("MappingTheRealm couldn't reach {0} ({1}): {2}", TerritoryData.GetNameAndId(Task.TerritoryId),
                    Call, faulted.Exception!.GetBaseException().Message), faulted.Exception.GetBaseException());

            if (_route is { IsCanceled: true } && configuration.Recovery.Enabled && CancelledByPlayer() is var byPlayer &&
                GoesOnAfterCancel(byPlayer, DateTime.Now - _cancelledAt, _cancels))
            {
                if (byPlayer)
                    _cancelledAt = DateTime.Now;
                else
                    _cancels++;
                logger.LogWarning("The route was cancelled{Cause}, starting it once more", byPlayer ? "" : " without the player");
                Restart(TimeSpan.FromSeconds(mappingTheRealm.IsReady() ? 3 : 10));
                return ETaskResult.StillRunning;
            }

            if (_route is { IsCanceled: true })
            {
                if (!CancelledByPlayer())
                    throw new TaskException(_LE("The route was cancelled in MappingTheRealm. Press Start to carry on."));
                throw new NeedsPlayerException(_LE("The route was cancelled in MappingTheRealm. Press Start to carry on.")) { ByPlayer = true };
            }

            if (_toShown)
            {
                _toShown = false;
                if (clientState.TerritoryType == Task.TerritoryId && objectTable[0]?.Position is { } start && _shownWay!.Join(start) >= 0)
                {
                    Restart(TimeSpan.Zero);
                    return ETaskResult.StillRunning;
                }

                if (TryOtherWay("didn't get to where the shown way starts"))
                    return ETaskResult.StillRunning;
            }

            // An escort away from the step only walks once the player reaches it (4797).
            if (!_escortTried && Task.DataId is { } escorted && NearPlayer(escorted))
            {
                _escort = _escortTried = true;
                logger.LogInformation("{DataId} walks with the player, travelling on to the step's position", escorted);
                Restart(TimeSpan.Zero);
                return ETaskResult.StillRunning;
            }

            if (_escort && Task.DataId is { } left && !Followed(left))
            {
                _catchUpSince ??= DateTime.Now;
                if (DateTime.Now - _catchUpSince < TimeSpan.FromSeconds(3))
                    return ETaskResult.StillRunning;

                _escort = false;
                logger.LogInformation("{DataId} didn't follow, going back to it", left);
                Restart(TimeSpan.Zero);
                return ETaskResult.StillRunning;
            }

            if (!_farTried && clientState.TerritoryType == Task.TerritoryId && IsFarOff(Task, _escort, Gap()))
            {
                _farTried = true;
                if (TryOtherWay("finished too far away"))
                    return ETaskResult.StillRunning;
            }

            // A society quest mount is lost on dismount.
            if (GetsOff(Task.OnFoot, condition[ConditionFlag.Mounted], clientState.TerritoryType == Task.TerritoryId, OnQuestMount))
            {
                if (EzThrottler.Throttle("Travel.GetOff", 1000))
                    gameFunctions.Unmount();
                return ETaskResult.StillRunning;
            }

            LogArrival();
            if (_usesShown)
            {
                shown.NoteWay(_spot, worked: true);
                runLog.Add(ERunEvent.Rerouted, _LF("Reached {0} the way you showed it", TerritoryData.GetNameAndId(Task.TerritoryId)));
            }
            else if (walls.SkipsJumps && _ladder.Tries == 1)
                memory.Learn(_spot, ETravelTry.NoJumps);
            walls.End(arrived: true);
            if (_ladder.Tries > 1)
            {
                memory.Learn(_spot, _ladder.Current);
                runLog.Add(ERunEvent.Rerouted, _LF("Reached {0} another way: {1}", TerritoryData.GetNameAndId(Task.TerritoryId), WayName(_ladder.Current)));
            }

            return ETaskResult.TaskComplete;
        }

        private void GoAround()
        {
            // A spot beside the NPC may be behind the wall, so it's looked for again.
            if (_standing)
                _standTried = false;
            Restart(TimeSpan.FromSeconds(0.5));
        }

        internal static string WayName(ETravelTry way) => way switch
        {
            ETravelTry.NoJumps => _L("without jumps"),
            ETravelTry.NoTeleport => _L("without a teleport"),
            ETravelTry.OnGround => _L("without flying"),
            ETravelTry.OtherTarget => _L("by its other known position"),
            ETravelTry.NoShortcuts => _L("without aethernet or shortcuts"),
            ETravelTry.Nearby => _L("by a spot next to it"),
            ETravelTry.FromAetheryte => _L("from the zone's aetheryte"),
            _ => _L("on another try"),
        };

        internal static bool TriesAgain(string? failure, bool inStepZone) =>
            inStepZone && failure == MappingTheRealmIpc.RouteBroke;

        internal static ETaskResult? AwaitTarget(bool here, TimeSpan waited) =>
            here ? ETaskResult.TaskComplete : waited < TargetWait ? ETaskResult.StillRunning : null;

        internal static bool GetsOff(bool onFoot, bool mounted, bool inStepZone, bool questMount) =>
            onFoot && mounted && inStepZone && !questMount;

        private void LogArrival()
        {
            if (Goal is not { } goal || objectTable[0]?.Position is not { } here || clientState.TerritoryType != Task.TerritoryId)
                return;

            float across = Vector2.Distance(new(here.X, here.Z), new(goal.X, goal.Z));
            float height = MathF.Abs(here.Y - goal.Y);
            if (height > 5 || across > 10)
                logger.LogWarning("Tireless Navigation finished {Across:F1} y across and {Height:F1} y above/below the target", across, height);
        }

        public string? GetDebugState() =>
            _teleportSince != null ? _L("Starting over from the aetheryte")
            : WaitsForMap ? _L("Waiting for the jumps on this zone's map")
            : (_route ?? _walk) is not { IsCompleted: false } ? null
            : _following && !mappingTheRealm.WaitsForOthers() ? _L("Following the NPC")
            : mappingTheRealm.RouteText();

        public void StopNow()
        {
            if (_route != null || _walk != null || walls.IsWalkingBack)
                mappingTheRealm.Stop();
        }

        internal static bool BeforeRoute(bool started, bool following) => !started && !following;

        // Fighting back takes away the quest mount the next step needs (3061).
        public override bool ShouldInterruptOnDamage() => BeforeRoute(_started, _following) && !OnQuestMount;

        // MappingTheRealm doesn't retry a route a fight broke; on a quest mount the fight's dismount loses the mount (3061).
        internal static bool FightBrokeRoute(bool faulted, bool inCombat, bool questMount) => faulted && inCombat && !questMount;

        public override bool WasInterrupted() =>
            (BeforeRoute(_started, _following) && !OnQuestMount && (condition[ConditionFlag.InCombat] || base.WasInterrupted())) ||
            FightBrokeRoute(_route is { IsFaulted: true }, condition[ConditionFlag.InCombat], OnQuestMount) ||
            StandsInFight();

        // MappingTheRealm waits for combat to end before it teleports, however long that takes.
        private bool StandsInFight()
        {
            if (objectTable[0]?.Position is not { } here || _stoodAt is not { } spot || Vector3.Distance(here, spot) > 0.5f ||
                !condition[ConditionFlag.InCombat] ||
                condition.Any(ConditionFlag.Casting, ConditionFlag.Casting87, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51))
            {
                _stoodAt = objectTable[0]?.Position;
                _stoodSince = DateTime.Now;
                return false;
            }

            return FightsBack(_started, _following, OnQuestMount, DateTime.Now - _stoodSince);
        }

        internal static bool FightsBack(bool started, bool following, bool questMount, TimeSpan stood) =>
            started && !following && !questMount && stood >= StandStill;
    }
}
