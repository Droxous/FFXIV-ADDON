// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using static Questionable.Data.LeveBook;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace Questionable.Controller.Steps.Activities;

// Starts a leve for fighters where it takes place, and does whatever it asks for until it is over.
internal static class LeveFight
{
    // Return: take the offered way back to the levemete.
    internal sealed record Task(Leve Leve, bool Return = true) : ITask
    {
        public override string ToString() => $"FightLeve({Leve.Name})";
    }

    internal enum ELead
    {
        // It is on its way.
        Wait,
        // Go back to whoever is led.
        Fetch,
        // Go ahead.
        Lead,
        Call,
    }

    // The game lets the led one hear a call from 20 yalms, and it stops 2 yalms from the player.
    internal static ELead NextLead(float gap, bool isMoving, bool atGoal, bool wasIgnored) =>
        gap > CallRange ? ELead.Fetch
        : isMoving ? ELead.Wait
        : gap > Beside ? wasIgnored ? ELead.Fetch : ELead.Call
        : atGoal ? ELead.Wait
        : ELead.Lead;

    // Health in percent below which to try calming. Falls when it had no effect.
    internal static int CalmBelow(int percent, int tries) => Math.Max(Math.Min(percent, 10), percent - tries / TriesEach * 10);

    private const float CallRange = 18;
    private const float Beside = 4;
    private const int TriesEach = 4;

    internal sealed class Executor(
        MovementController movement,
        CombatController combat,
        GameFunctions gameFunctions,
        ChatFunctions chat,
        LeveBook book,
        ICondition condition,
        IObjectTable objectTable,
        ITargetManager targetManager,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable, ITaskExecutor.IDebugStateProvider, IWalkFailureAware
    {
        private const float Reach = 3;
        private const float SpotRange = 5;
        // A patrol has to stay for 5 seconds.
        private static readonly TimeSpan PatrolWait = TimeSpan.FromSeconds(8);
        private static readonly TimeSpan LookAgain = TimeSpan.FromSeconds(45);
        private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(75);
        // Leves end by themselves after 20 minutes.
        private static readonly TimeSpan Limit = TimeSpan.FromMinutes(22);
        private static readonly TimeSpan HopelessAfter = TimeSpan.FromSeconds(40);

        private readonly HashSet<ulong> _leftOut = [];
        private readonly Dictionary<ulong, int> _calmTries = [];
        private readonly Dictionary<ulong, int> _uses = [];
        private readonly Dictionary<ulong, DateTime> _usedAt = [];
        private readonly Dictionary<Vector3, DateTime> _seenAt = [];
        private DateTime _giveUpAt;
        private DateTime _nextTry;
        private DateTime _nextWalk;
        private DateTime _nextEmote;
        private bool _started;
        private string _doing = "";
        private ulong _thing;
        private DateTime? _standsSince;
        private Vector3? _spot;
        private EnemySearch _search = new(default);
        private (ulong Id, uint Hp, float Distance) _enemy;
        private DateTime _enemySince;
        private Vector3? _goal;
        private Vector3 _friendAt;
        private DateTime _friendMovedAt;
        private int _calls;
        private bool _leads;
        private float _hop;

        private Fight Fight => Task.Leve.Fight!;

        protected override bool Start()
        {
            _leftOut.Clear();
            _calmTries.Clear();
            _uses.Clear();
            _usedAt.Clear();
            _seenAt.Clear();
            _started = condition[ConditionFlag.BoundByDuty];
            _giveUpAt = DateTime.Now + (_started ? Limit : StartLimit);
            _nextTry = _nextWalk = _nextEmote = DateTime.MinValue;
            _doing = "";
            _thing = 0;
            _standsSince = null;
            _spot = _goal = null;
            _search = new(Fight.Start);
            _enemy = default;
            _friendAt = default;
            _friendMovedAt = DateTime.MinValue;
            _calls = 0;
            _leads = false;
            _hop = 12;
            return LeveFunctions.IsAccepted(Task.Leve.Id) && !LeveFunctions.IsDone(Task.Leve.Id);
        }

        public override ETaskResult Update()
        {
            if (objectTable[0] is not IPlayerCharacter player ||
                condition.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.Unconscious))
                return ETaskResult.StillRunning;

            bool inLeve = condition[ConditionFlag.BoundByDuty];
            if (_started && (LeveFunctions.IsDone(Task.Leve.Id) || LeveFunctions.HasFailed(Task.Leve.Id) || !inLeve))
                return End(inLeve);

            if (DateTime.Now > _giveUpAt)
                throw new TaskException(_LF("The levequest '{0}' didn't start or end.", Task.Leve.Name));

            if (!_started)
                Begin(player, inLeve);
            else if (!gameFunctions.IsOccupied())
                Act(player);
            return ETaskResult.StillRunning;
        }

        private void Begin(IPlayerCharacter player, bool inLeve)
        {
            if (DateTime.Now < _nextTry)
                return;

            _nextTry = DateTime.Now.AddSeconds(1);
            if (inLeve)
            {
                logger.LogInformation("The leve '{Leve}' started", Task.Leve.Name);
                _started = true;
                _giveUpAt = DateTime.Now + Limit;
                return;
            }

            if (Task.Leve.IsTooWeakFor(player.Level))
                throw new NeedsPlayerException(_LE("The levequest '{0}' wants enemies weakened, not killed, and your job is too strong for that. Do it with a job around level {1}.",
                    Task.Leve.Name, Task.Leve.Level));

            LeveStart.Next(Task.Leve.Id, gameFunctions, condition);
        }

        private ETaskResult End(bool inLeve)
        {
            if (combat.IsRunning)
                combat.Stop("Leve is over");
            if (combat.HasPendingCleanup)
                combat.RetryCleanup();
            if (movement.Destination != null)
                movement.Stop();
            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;

            _nextTry = DateTime.Now.AddMilliseconds(500);
            if (YesNoWindow.TryGet(out var yesno))
            {
                if (Task.Return)
                    yesno.Yes();
                else
                    yesno.No();
                _nextTry = DateTime.Now.AddSeconds(3);
                return ETaskResult.StillRunning;
            }

            if (DateTime.Now > _giveUpAt)
                throw new TaskException(_LF("The levequest '{0}' didn't start or end.", Task.Leve.Name));
            if (inLeve || gameFunctions.IsOccupied())
                return ETaskResult.StillRunning;
            if (!LeveFunctions.IsDone(Task.Leve.Id))
                throw new TaskException(_LF("The levequest '{0}' failed.", Task.Leve.Name));
            return ETaskResult.TaskComplete;
        }

        // Whoever is there is fought first, so nobody is in the way of the rest.
        private void Act(IPlayerCharacter player)
        {
            if (Calm(player))
                return;

            IBattleNpc? enemy = FindEnemy(player);
            if (enemy != null || condition[ConditionFlag.InCombat])
            {
                Attack(player, enemy);
                return;
            }

            if (combat.IsRunning)
                combat.Stop("No enemies of the leve left");
            if (combat.HasPendingCleanup)
                combat.RetryCleanup();
            else if (!Use(player) && !Lead(player))
                Search(player);
        }

        private IBattleNpc? FindEnemy(IGameObject player) => objectTable.OfType<IBattleNpc>()
            .Where(x => !_leftOut.Contains(x.GameObjectId) && IsEnemy(x))
            .MinBy(x => Vector3.Distance(x.Position, player.Position));

        private unsafe bool IsEnemy(IBattleNpc npc) =>
            npc is { IsDead: false, IsTargetable: true } && GameFunctions.GetBaseId(npc) != Fight.Friend &&
            LeveFunctions.IsEnemy(npc, Fight.Entry) && CombatController.CanBeAttacked((GameObject*)npc.Address);

        private void Attack(IGameObject player, IBattleNpc? enemy)
        {
            _doing = _L("fighting");
            if (!combat.IsRunning)
            {
                if (movement.Destination != null)
                    movement.Stop();
                _spot = null;
                _thing = 0;
                if (combat.HasPendingCleanup)
                {
                    combat.RetryCleanup();
                    return;
                }

                if (condition[ConditionFlag.Mounted])
                {
                    if (EzThrottler.Throttle("LeveFight.GetOff", 1000))
                        gameFunctions.Unmount();
                    return;
                }

                combat.Start(new CombatController.CombatData
                {
                    ElementId = null,
                    Sequence = -1,
                    CompletionQuestVariablesFlags = [],
                    SpawnType = EEnemySpawnType.OverworldEnemies,
                    KillEnemyDataIds = [],
                    ComplexCombatDatas = [],
                    CombatItemUse = null,
                    Leve = new(Fight.Entry, _leftOut),
                });
            }

            combat.Update();
            Watch(player, targetManager.Target as IBattleNpc ?? enemy);
        }

        // One that nobody gets to mustn't use up the time of the leve.
        private void Watch(IGameObject player, IBattleNpc? enemy)
        {
            if (enemy == null)
                return;

            float distance = Vector3.Distance(player.Position, enemy.Position);
            if (enemy.GameObjectId != _enemy.Id || enemy.CurrentHp != _enemy.Hp || distance < _enemy.Distance - 3)
            {
                _enemy = (enemy.GameObjectId, enemy.CurrentHp, distance);
                _enemySince = DateTime.Now;
            }
            else if (DateTime.Now - _enemySince > HopelessAfter)
                LeaveOut(enemy);
        }

        private void LeaveOut(IBattleNpc enemy)
        {
            logger.LogWarning("Can't get at {Enemy} at {Position}, leaving it out", enemy.Name.ToString(), enemy.Position);
            _leftOut.Add(enemy.GameObjectId);
            _enemySince = DateTime.Now;
            combat.Stop("Can't get at the enemy");
            targetManager.Target = null;
        }

        private bool Calm(IGameObject player)
        {
            if (Fight.Calm.Count == 0)
                return false;

            IBattleNpc? weak = objectTable.OfType<IBattleNpc>()
                .Where(x => IsEnemy(x) && x.MaxHp > 0 && Fight.Calm.TryGetValue(GameFunctions.GetBaseId(x), out int percent) &&
                            x.CurrentHp * 100f / x.MaxHp <= CalmBelow(percent, _calmTries.GetValueOrDefault(x.GameObjectId)))
                .MinBy(x => Vector3.Distance(x.Position, player.Position));
            if (weak == null)
                return false;

            _doing = _L("calming an enemy down");
            if (combat.IsRunning)
                combat.Stop("Calming an enemy down");
            StopHitting();
            if (combat.HasPendingCleanup)
            {
                combat.RetryCleanup();
                return true;
            }

            if (DateTime.Now < _nextEmote || !Reaches(player, weak.Position, Beside, EMovementType.Combat))
                return true;

            _nextEmote = DateTime.Now.AddSeconds(2.5);
            _calmTries[weak.GameObjectId] = _calmTries.GetValueOrDefault(weak.GameObjectId) + 1;
            Emote(weak, EEmote.Soothe);
            return true;
        }

        // The weapon goes on by itself after the last skill.
        private static unsafe void StopHitting()
        {
            UIState* state = UIState.Instance();
            if (state != null && state->WeaponState.AutoAttackState.IsAutoAttacking)
                state->WeaponState.AutoAttackState.Set(false);
        }

        private void Emote(IGameObject target, EEmote emote)
        {
            targetManager.Target = target;
            chat.UseEmote(emote);
        }

        private bool Use(IGameObject player)
        {
            IGameObject? thing = objectTable
                .Where(x => x.ObjectKind == ObjectKind.EventObj && Fight.Things.Contains(GameFunctions.GetBaseId(x)) &&
                            (x.IsTargetable || GameFunctions.GetBaseId(x) == PatrolSpot) && !IsUsed(x))
                // The one it's walking to stays the one.
                .MinBy(x => x.GameObjectId == _thing ? 0 : 1 + Vector3.Distance(x.Position, player.Position));
            if (thing == null)
            {
                _thing = 0;
                return false;
            }

            if (thing.GameObjectId != _thing)
            {
                _thing = thing.GameObjectId;
                _standsSince = null;
                if (movement.Destination != null)
                    movement.Stop();
            }

            _doing = _L("going to a place of the leve");
            if (!Reaches(player, thing.Position, Reach, EMovementType.Quest) || condition[ConditionFlag.Casting] || DateTime.Now < _nextTry)
                return true;

            if (thing.IsTargetable)
            {
                _nextTry = DateTime.Now.AddSeconds(2);
                gameFunctions.InteractWith(thing);
                int uses = _uses[_thing] = _uses.GetValueOrDefault(_thing) + 1;
                if (uses % TriesEach == 0)
                    _usedAt[_thing] = DateTime.Now;
                return true;
            }

            _standsSince ??= DateTime.Now;
            if (DateTime.Now - _standsSince > PatrolWait)
                _usedAt[_thing] = DateTime.Now;
            return true;
        }

        private bool IsUsed(IGameObject thing) => DateTime.Now - _usedAt.GetValueOrDefault(thing.GameObjectId) < LookAgain;

        private bool Lead(IGameObject player)
        {
            if (Fight.Friend == 0 || objectTable.FirstOrDefault(x => GameFunctions.GetBaseId(x) == Fight.Friend &&
                    x.ObjectKind is ObjectKind.BattleNpc or ObjectKind.EventNpc) is not { } friend)
                return false;

            // The place it has to get to is the one farthest from where it starts.
            _goal ??= Spots().Cast<Vector3?>().MaxBy(x => FateStep.Executor.FlatDistance(x!.Value, friend.Position));
            if (_goal is not { } goal)
                return false;

            _doing = _L("leading someone to a place");
            DateTime now = DateTime.Now;
            if (Vector3.Distance(friend.Position, _friendAt) > 0.3f)
            {
                _friendAt = friend.Position;
                _friendMovedAt = now;
                _calls = 0;
            }

            float gap = Vector3.Distance(player.Position, friend.Position);
            if (movement.IsPathRunning || movement.Destination != null)
            {
                if (_leads ? gap >= _hop : gap <= Reach)
                    movement.Stop();
                return true;
            }

            bool atGoal = FateStep.Executor.FlatDistance(player.Position, goal) <= Reach;
            switch (NextLead(gap, now - _friendMovedAt < TimeSpan.FromSeconds(1.5), atGoal, _calls >= TriesEach))
            {
                case ELead.Fetch:
                    // It didn't hear the last calls, so the next steps are shorter.
                    if (_calls >= TriesEach)
                        (_hop, _calls) = (Math.Max(6, _hop - 3), 0);
                    _leads = false;
                    Walk(EMovementType.Combat, friend.Position, Reach - 1);
                    break;

                case ELead.Lead:
                    _leads = true;
                    Walk(EMovementType.Combat, goal, Reach - 1);
                    break;

                case ELead.Call when now >= _nextEmote:
                    _nextEmote = now.AddSeconds(3);
                    _calls++;
                    Emote(friend, EEmote.Beckon);
                    break;
            }

            return true;
        }

        private List<Vector3> Spots() => LeveFunctions.Markers(Fight.TerritoryId,
            [.. LeveFunctions.Accepted.Where(x => x != Task.Leve.Id).Select(x => book.Find(x)?.Name).OfType<string>()]);

        private void Search(IGameObject player)
        {
            _doing = _L("looking for what's left");
            DateTime now = DateTime.Now;
            if (_spot is { } spot)
            {
                if (FateStep.Executor.FlatDistance(player.Position, spot) <= SpotRange + 3)
                {
                    // What is here takes a moment to load.
                    _standsSince ??= now;
                    if (now - _standsSince < TimeSpan.FromSeconds(3))
                        return;

                    _seenAt[spot] = now;
                    _spot = null;
                }
                else if (movement.Destination == null)
                    Walk(EMovementType.Quest, spot, SpotRange);
                return;
            }

            _standsSince = null;
            _spot = Spots().Where(x => now - _seenAt.GetValueOrDefault(x) > LookAgain).Cast<Vector3?>()
                .MinBy(x => FateStep.Executor.FlatDistance(x!.Value, player.Position));
            _spot ??= _search.Next(isAlone: true, now);
        }

        // Walks up to it and gets off the mount.
        private bool Reaches(IGameObject player, Vector3 target, float range, EMovementType type)
        {
            if (Vector3.Distance(player.Position, target) > range)
            {
                Walk(type, target, range - 1);
                return false;
            }

            if (movement.Destination != null)
                movement.Stop();
            if (!condition[ConditionFlag.Mounted])
                return true;
            if (EzThrottler.Throttle("LeveFight.GetOff", 1000))
                gameFunctions.Unmount();
            return false;
        }

        private void Walk(EMovementType type, Vector3 target, float stopDistance)
        {
            if (movement.IsPathRunning || movement.Destination != null || DateTime.Now < _nextWalk)
                return;

            _nextWalk = DateTime.Now.AddSeconds(1.5);
            movement.NavigateTo(type, dataId: null, target, new()
            {
                StopDistance = stopDistance,
                VerticalStopDistance = float.MaxValue,
            });
        }

        public void OnWalkFailed()
        {
            _nextWalk = DateTime.Now.AddSeconds(2);
            if (combat.IsRunning)
            {
                if ((targetManager.Target as IBattleNpc ?? (objectTable[0] is { } player ? FindEnemy(player) : null)) is { } enemy)
                    LeaveOut(enemy);
            }
            else if (_thing != 0)
                _usedAt[_thing] = DateTime.Now;
            else if (_spot is { } spot)
            {
                _seenAt[spot] = DateTime.Now;
                _spot = null;
            }
        }

        public void StopNow()
        {
            combat.Stop("Leve step over");
            if (movement.Destination != null)
                movement.Stop();
        }

        public string GetDebugState() => _started ? _doing.Length > 0 ? $"{Task.Leve.Name}: {_doing}" : Task.Leve.Name : _LF("Starting {0}", Task.Leve.Name);

        // Everything that attacks is fought here.
        public override bool ShouldInterruptOnDamage() => !_started;
    }
}
