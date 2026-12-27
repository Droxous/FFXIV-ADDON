// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace Questionable.Controller.Steps.Activities;

// Digs where the map leads, opens the coffer, beats what jumps out of it and opens it again.
internal static class TreasureDig
{
    internal sealed record Task(TreasureMaps.Spot Spot) : ITask
    {
        public override string ToString() => $"Dig({Spot.Name})";
    }

    internal sealed unsafe class Executor(
        TreasureMaps maps,
        MovementController movement,
        CombatController combat,
        GameFunctions gameFunctions,
        ICondition condition,
        IObjectTable objectTable,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable, ITaskExecutor.IDebugStateProvider, IWalkFailureAware
    {
        private const uint Dig = 20;
        private const float Near = 35;
        private const float Reach = 3;
        private static readonly TimeSpan Limit = TimeSpan.FromMinutes(8);
        // The coffer stays a moment before it can be opened again.
        private static readonly TimeSpan Settle = TimeSpan.FromSeconds(8);
        private DateTime _giveUpAt;
        private DateTime _nextTry;
        private DateTime? _quietSince;

        protected override bool Start()
        {
            _giveUpAt = DateTime.Now + Limit;
            _nextTry = DateTime.MinValue;
            _quietSince = null;
            return true;
        }

        public override ETaskResult Update()
        {
            if (objectTable[0] is not { } player)
                return ETaskResult.StillRunning;

            if (Fight())
            {
                _quietSince = null;
                return ETaskResult.StillRunning;
            }

            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;
            _nextTry = DateTime.Now.AddSeconds(1);

            if (DateTime.Now > _giveUpAt)
                throw new TaskException(_LF("The treasure of the {0} couldn't be reached or opened.", Task.Spot.Name));

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectYesno>(out var yesno) && yesno.IsAddonReady)
            {
                _quietSince = null;
                yesno.Yes();
                return ETaskResult.StillRunning;
            }

            if (gameFunctions.IsOccupied() || condition[ConditionFlag.Casting])
                return ETaskResult.StillRunning;

            if (Coffer(player) is { } coffer)
            {
                _quietSince = null;
                Open(player, coffer);
                return ETaskResult.StillRunning;
            }

            if (maps.Open == null)
            {
                _quietSince ??= DateTime.Now;
                return DateTime.Now - _quietSince > Settle ? ETaskResult.TaskComplete : ETaskResult.StillRunning;
            }

            if (condition[ConditionFlag.Mounted])
                gameFunctions.Unmount();
            else
            {
                ActionManager.Instance()->UseAction(ActionType.GeneralAction, Dig);
                _nextTry = DateTime.Now.AddSeconds(4);
            }

            return ETaskResult.StillRunning;
        }

        private bool Fight()
        {
            if (combat.IsRunning)
            {
                if (combat.Update() == CombatController.EStatus.Complete || !condition[ConditionFlag.InCombat])
                    combat.Stop("Coffer guards are dead");
                return true;
            }

            if (combat.HasPendingCleanup)
            {
                combat.RetryCleanup();
                return true;
            }

            if (!condition[ConditionFlag.InCombat])
                return false;

            if (movement.Destination != null)
                movement.Stop();
            if (condition[ConditionFlag.Mounted])
            {
                if (EzThrottler.Throttle("TreasureDig.GetOff", 1000))
                    gameFunctions.Unmount();
                return true;
            }

            combat.Start(new CombatController.CombatData
            {
                ElementId = null,
                Sequence = -1,
                CompletionQuestVariablesFlags = [],
                SpawnType = EEnemySpawnType.QuestInterruption,
                KillEnemyDataIds = [],
                ComplexCombatDatas = [],
                CombatItemUse = null,
            });
            return true;
        }

        private IGameObject? Coffer(IGameObject player) => objectTable
            .Where(x => x is { ObjectKind: ObjectKind.Treasure, IsTargetable: true } && Vector3.Distance(x.Position, Task.Spot.Position) < Near)
            .MinBy(x => Vector3.Distance(x.Position, player.Position));

        private void Open(IGameObject player, IGameObject coffer)
        {
            if (Vector3.Distance(player.Position, coffer.Position) > Reach)
            {
                if (!movement.IsPathRunning && movement.Destination == null)
                    movement.NavigateTo(EMovementType.Quest, dataId: null, coffer.Position, new() { StopDistance = Reach - 0.5f, VerticalStopDistance = Reach });
                return;
            }

            if (movement.Destination != null)
                movement.Stop();
            if (condition[ConditionFlag.Mounted])
                gameFunctions.Unmount();
            else
            {
                logger.LogInformation("Opening the coffer at {Position}", coffer.Position);
                gameFunctions.InteractWith(coffer);
                _nextTry = DateTime.Now.AddSeconds(2);
            }
        }

        public void OnWalkFailed() => _nextTry = DateTime.Now.AddSeconds(3);

        public void StopNow()
        {
            combat.Stop("Digging is over");
            if (movement.Destination != null)
                movement.Stop();
        }

        public string GetDebugState() => combat.IsRunning ? _L("Fighting the guards of the coffer") : _LF("Digging with {0}", Task.Spot.Name);

        // The guards are fought here.
        public override bool ShouldInterruptOnDamage() => false;
    }
}
