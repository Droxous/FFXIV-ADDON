// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Objects.Types;
using Questionable.Controller.Planning;

namespace Questionable.Controller.Steps.Activities;

// Goes from spot to spot until the mark shows up, and kills as many as the bill wants.
internal static class HuntStep
{
    // Left: how many are still to kill, when it isn't for a mark bill.
    internal sealed record Task(HuntFunctions.Mark Mark, HuntRoute Route, Func<int>? Left = null) : ITask
    {
        public override string ToString() => $"Hunt({Mark.Name}, {Mark.Kills})";
    }

    internal sealed class Executor(
        HuntFunctions hunt,
        MobSightings sightings,
        IObjectTable objectTable,
        ICondition condition,
        MovementController movement,
        CombatController combat,
        GameFunctions gameFunctions,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable, ITaskExecutor.IDebugStateProvider, IWalkFailureAware
    {
        private const float FightRange = 25;
        private const float SpotRange = 15;
        private const int MaxChases = 5;
        private static readonly TimeSpan Limit = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan CheckAgain = TimeSpan.FromSeconds(3);

        private int _left;
        private bool _walkingToSpot;
        private int _failedChases;
        private ulong? _chasing;
        private DateTime _nextWalk;
        private DateTime? _arrivedAt;

        private int KillsLeft => Task.Left?.Invoke() ?? hunt.KillsLeft(Task.Mark);

        protected override bool Start()
        {
            _left = KillsLeft;
            _walkingToSpot = false;
            _failedChases = 0;
            _chasing = null;
            _arrivedAt = null;
            _nextWalk = DateTime.MinValue;
            return _left > 0;
        }

        public override ETaskResult Update()
        {
            int left = KillsLeft;
            if (left != _left)
            {
                logger.LogInformation("{Mark}: {Left} left", Task.Mark.Name, left);
                _left = left;
            }

            if (left == 0)
            {
                StopNow();
                return ETaskResult.TaskComplete;
            }

            if (objectTable[0] is not { } player)
                return ETaskResult.StillRunning;

            if (combat.IsRunning)
            {
                if (combat.Update() == CombatController.EStatus.Complete || !condition[ConditionFlag.InCombat] && Find(player) == null)
                    combat.Stop("Mark is dead");
                return ETaskResult.StillRunning;
            }

            if (combat.HasPendingCleanup)
            {
                combat.RetryCleanup();
                return ETaskResult.StillRunning;
            }

            bool tooLong = DateTime.Now - Task.Route.StartedAt > Limit || _failedChases >= MaxChases;
            if ((!tooLong || condition[ConditionFlag.InCombat]) && Find(player) is { } mark)
                return Attack(player, mark);

            if (tooLong || Task.Route.Current is not { } spot)
            {
                logger.LogWarning("Didn't find or reach {Mark} at {Count} spots", Task.Mark.Name, Task.Route.Next);
                sightings.NoteMissing(Task.Mark.TerritoryId, Task.Mark.NameId);
                StopNow();
                return ETaskResult.TaskComplete;
            }

            Search(player, spot);
            return ETaskResult.StillRunning;
        }

        private IBattleNpc? Find(IGameObject player) => objectTable.OfType<IBattleNpc>()
            .Where(x => x.NameId == Task.Mark.NameId && !x.IsDead && x.IsTargetable)
            .MinBy(x => Vector3.Distance(x.Position, player.Position));

        private ETaskResult Attack(IGameObject player, IBattleNpc mark)
        {
            _walkingToSpot = false;
            _arrivedAt = null;
            if (Vector3.Distance(player.Position, mark.Position) > FightRange)
            {
                if (_chasing != mark.GameObjectId && movement.Destination != null)
                    movement.Stop();
                _chasing = mark.GameObjectId;
                Walk(mark.Position, FightRange * 0.6f);
                return ETaskResult.StillRunning;
            }

            _chasing = null;
            if (condition[ConditionFlag.Mounted])
            {
                if (movement.Destination != null)
                    movement.Stop();
                if (EzThrottler.Throttle("Hunt.GetOff", 1000))
                    gameFunctions.Unmount();
                return ETaskResult.StillRunning;
            }

            combat.Start(new CombatController.CombatData
            {
                ElementId = null,
                Sequence = -1,
                CompletionQuestVariablesFlags = [],
                SpawnType = EEnemySpawnType.OverworldEnemies,
                KillEnemyDataIds = [],
                ComplexCombatDatas =
                [
                    new() { DataId = GameFunctions.GetBaseId(mark), NameId = mark.NameId, IgnoreQuestMarker = true },
                ],
                CombatItemUse = null,
            });
            return ETaskResult.StillRunning;
        }

        private void Search(IGameObject player, Vector3 spot)
        {
            if (HuntRoute.Flat(player.Position, spot) <= SpotRange + 5)
            {
                // Enemies take a moment to load.
                _arrivedAt ??= DateTime.Now;
                if (DateTime.Now - _arrivedAt < CheckAgain)
                    return;

                NextSpot();
                return;
            }

            if (_walkingToSpot && movement.Destination == null && DateTime.Now > _nextWalk)
            {
                // It ended somewhere else, which is as close as it gets.
                NextSpot();
                return;
            }

            if (!_walkingToSpot)
                _walkingToSpot = Walk(spot, SpotRange);
        }

        private void NextSpot()
        {
            _arrivedAt = null;
            _walkingToSpot = false;
            Task.Route.Next++;
        }

        private bool Walk(Vector3 target, float stopDistance)
        {
            if (movement.IsPathRunning || movement.Destination != null || DateTime.Now < _nextWalk)
                return false;

            _nextWalk = DateTime.Now.AddSeconds(3);
            movement.NavigateTo(EMovementType.Quest, dataId: null, target, new()
            {
                StopDistance = stopDistance,
                VerticalStopDistance = float.MaxValue,
            });
            return movement.Destination != null;
        }

        public void OnWalkFailed()
        {
            _nextWalk = DateTime.Now.AddSeconds(2);
            if (_chasing == null)
                NextSpot();
            else
                _failedChases++;
        }

        public void StopNow()
        {
            combat.Stop("Hunt step over");
            if (movement.Destination != null)
                movement.Stop();
        }

        public string GetDebugState() => combat.IsRunning
            ? _LF("Hunting {0}: {1} left", Task.Mark.Name, _left)
            : _LF("Looking for {0} ({1} of {2} places), {3} left", Task.Mark.Name, Math.Min(Task.Route.Next + 1, Task.Route.Count),
                Task.Route.Count, _left);

        // The mark itself is fought here.
        public override bool ShouldInterruptOnDamage() => !combat.IsRunning;
    }
}
