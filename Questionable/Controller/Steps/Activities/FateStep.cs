// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Fates;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Questionable.Controller.Planning;
using FateState = Dalamud.Game.ClientState.Fates.FateState;

namespace Questionable.Controller.Steps.Activities;

internal static class FateStep
{
    internal sealed record Task(ushort FateId, string Name) : ITask
    {
        public override string ToString() => $"Fate({FateId}, {Name})";
    }

    internal sealed record Wait(TimeSpan Time) : ITask
    {
        public override string ToString() => "WaitForFate";
    }

    internal sealed class WaitExecutor : TaskExecutor<Wait>
    {
        private DateTime _until;

        protected override bool Start()
        {
            _until = DateTime.Now + Task.Time;
            return true;
        }

        public override ETaskResult Update() => DateTime.Now >= _until ? ETaskResult.TaskComplete : ETaskResult.StillRunning;
        public override bool ShouldInterruptOnDamage() => true;
    }

    internal sealed class Executor(
        IFateTable fateTable,
        IObjectTable objectTable,
        ICondition condition,
        MovementController movement,
        CombatController combat,
        GameFunctions gameFunctions,
        ChatFunctions chat,
        FateHunt hunt,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable, ITaskExecutor.IDebugStateProvider, IWalkFailureAware
    {
        private const int MaxWalkFailures = 4;
        private const float CloseToCentre = 10;
        private static readonly TimeSpan StallLimit = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan IdleLimit = TimeSpan.FromSeconds(8);

        private byte _progress;
        private bool _joined;
        private bool _syncTried;
        private int _walkFailures;
        private DateTime _progressAt;
        private DateTime _nextWalk;
        private DateTime? _idleSince;

        protected override bool Start()
        {
            _progress = 0;
            _joined = _syncTried = false;
            _walkFailures = 0;
            _progressAt = DateTime.Now;
            _nextWalk = DateTime.MinValue;
            _idleSince = null;
            return true;
        }

        public override ETaskResult Update()
        {
            IFate? fate = fateTable.FirstOrDefault(x => x.FateId == Task.FateId);
            if (fate is not { State: FateState.Running })
                return End();

            if (objectTable[0] is not { } player)
                return ETaskResult.StillRunning;

            if (fate.Progress != _progress)
                (_progress, _progressAt) = (fate.Progress, DateTime.Now);

            if (_walkFailures >= MaxWalkFailures || DateTime.Now - _progressAt > StallLimit)
            {
                logger.LogWarning("Leaving FATE {Id} at {Progress}% after {Failures} failed walks", Task.FateId, _progress, _walkFailures);
                hunt.Avoid(Task.FateId);
                StopNow();
                return ETaskResult.TaskComplete;
            }

            // Escorted ones move, so this is checked all the time.
            float distance = FlatDistance(player.Position, fate.Position);
            if (distance > fate.Radius * 0.9f && (!_joined || !condition[ConditionFlag.InCombat]))
            {
                if (combat.IsRunning)
                    combat.Stop("Outside the FATE");
                Walk(EMovementType.Quest, fate.Position, Math.Max(3, fate.Radius * 0.5f));
                return ETaskResult.StillRunning;
            }

            if (!combat.IsRunning)
            {
                if (movement.IsPathRunning && distance > fate.Radius * 0.6f)
                    return ETaskResult.StillRunning;
                if (condition[ConditionFlag.Mounted])
                {
                    if (movement.Destination != null)
                        movement.Stop();
                    if (EzThrottler.Throttle("Fate.GetOff", 1000))
                        gameFunctions.Unmount();
                    return ETaskResult.StillRunning;
                }

                if (combat.HasPendingCleanup)
                {
                    combat.RetryCleanup();
                    return ETaskResult.StillRunning;
                }

                _joined = true;
                combat.Start(new CombatController.CombatData
                {
                    ElementId = null,
                    Sequence = -1,
                    CompletionQuestVariablesFlags = [],
                    SpawnType = EEnemySpawnType.FateEnemies,
                    KillEnemyDataIds = [],
                    ComplexCombatDatas = [],
                    CombatItemUse = null,
                    FateId = Task.FateId,
                });
            }

            SyncLevel(fate);
            combat.Update();

            // The enemies come in waves, mostly near the middle.
            bool idle = !condition[ConditionFlag.InCombat] && !movement.IsPathRunning;
            _idleSince = idle ? _idleSince ?? DateTime.Now : null;
            if (DateTime.Now - _idleSince > IdleLimit && distance > CloseToCentre)
                Walk(EMovementType.Combat, fate.Position, CloseToCentre / 2);

            return ETaskResult.StillRunning;
        }

        private ETaskResult End()
        {
            // At the end the table keeps the last progress for a moment, or drops the FATE at once.
            FateState? state = fateTable.FirstOrDefault(x => x.FateId == Task.FateId)?.State;
            bool finished = _joined && state != FateState.Failed;
            logger.LogInformation("FATE {Id} is over at {Progress}% ({State}), took part: {Joined}", Task.FateId, _progress, state, _joined);
            if (finished)
                hunt.NoteFinished();
            else
                hunt.Avoid(Task.FateId);
            StopNow();
            return ETaskResult.TaskComplete;
        }

        private void Walk(EMovementType type, Vector3 target, float stopDistance)
        {
            if (movement.IsPathRunning || movement.Destination != null || DateTime.Now < _nextWalk)
                return;

            _nextWalk = DateTime.Now.AddSeconds(3);
            movement.NavigateTo(type, dataId: null, target, new()
            {
                StopDistance = stopDistance,
                VerticalStopDistance = float.MaxValue,
            });
        }

        private unsafe void SyncLevel(IFate fate)
        {
            PlayerState* player = PlayerState.Instance();
            FateManager* manager = FateManager.Instance();
            if (player == null || manager == null || manager->SyncedFateId == fate.FateId ||
                fate.MaxLevel == 0 || player->CurrentLevel <= fate.MaxLevel || manager->GetCurrentFateId() != fate.FateId ||
                !EzThrottler.Throttle("Fate.Sync", _syncTried ? 5000 : 1500))
                return;

            _syncTried = true;
            chat.ExecuteCommand("/lsync");
        }

        internal static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

        public void OnWalkFailed()
        {
            _walkFailures++;
            _nextWalk = DateTime.Now.AddSeconds(5);
        }

        public void StopNow()
        {
            combat.Stop("FATE step over");
            if (movement.Destination != null)
                movement.Stop();
        }

        public string GetDebugState() => _joined ? _LF("In a FATE: {0} ({1}%)", Task.Name, _progress) : _LF("Going to a FATE: {0}", Task.Name);

        // Once there it fights on its own.
        public override bool ShouldInterruptOnDamage() => !_joined;
    }
}
