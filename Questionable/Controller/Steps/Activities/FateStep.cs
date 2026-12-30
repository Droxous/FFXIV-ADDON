using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Enums;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Questionable.Controller.Planning;
using FateState = Dalamud.Game.ClientState.Fates.FateState;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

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
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable, ITaskExecutor.IWindowWorker, ITaskExecutor.IDebugStateProvider, IWalkFailureAware
    {
        private const int MaxWalkFailures = 4;
        private const int MaxTalks = 12;
        private const int MaxPickups = 4;
        private const float CloseToCentre = 10;
        private const float Reach = 3.5f;
        private static readonly TimeSpan StallLimit = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan IdleLimit = TimeSpan.FromSeconds(8);
        // New enemies can keep the fight going forever.
        private static readonly TimeSpan FightBackLimit = TimeSpan.FromSeconds(40);

        private byte _progress;
        private bool _joined;
        private bool _syncTried;
        private int _walkFailures;
        private DateTime _progressAt;
        private DateTime _nextWalk;
        private DateTime? _idleSince;
        private CombatController.CombatData? _fight;
        private EFateWork _work;
        private DateTime _workSince;
        private DateTime _nextTalk;
        private uint _item;
        private int _carried;
        private bool _handedIn;
        private int _talks;
        private ulong _pickup;
        private int _pickupTries;
        private readonly HashSet<ulong> _badPickups = [];

        protected override bool Start()
        {
            _progress = 0;
            _joined = _syncTried = false;
            _walkFailures = 0;
            _progressAt = DateTime.Now;
            _nextWalk = DateTime.MinValue;
            _idleSince = null;
            _fight = null;
            _work = EFateWork.Fight;
            _workSince = _nextTalk = DateTime.MinValue;
            _item = 0;
            _carried = _talks = _pickupTries = 0;
            _pickup = 0;
            _handedIn = false;
            _badPickups.Clear();
            return true;
        }

        // Somebody who takes items talks first, and that has to be clicked away.
        public bool WorksInWindow => _work == EFateWork.HandIn && condition.Any(ConditionFlag.OccupiedInEvent, ConditionFlag.OccupiedInQuestEvent);

        public override ETaskResult Update()
        {
            IFate? fate = fateTable.FirstOrDefault(x => x.FateId == Task.FateId);
            if (fate != null)
                _item = FateDelivery.ItemOf(fate);
            CountItems();
            // The last items are still taken for a moment after the end.
            if (fate == null || fate.State != FateState.Running && (fate.State != FateState.Ending || _carried == 0 || _talks >= MaxTalks))
                return End();

            if (objectTable[0] is not { } player)
                return ETaskResult.StillRunning;

            if (fate.Progress != _progress)
                (_progress, _progressAt) = (fate.Progress, DateTime.Now);

            if (_walkFailures >= MaxWalkFailures || _talks >= MaxTalks || DateTime.Now - _progressAt > StallLimit)
            {
                logger.LogWarning("Leaving FATE {Id} at {Progress}% after {Failures} failed walks", Task.FateId, _progress, _walkFailures);
                hunt.Avoid(Task.FateId);
                StopNow();
                return ETaskResult.TaskComplete;
            }

            // Escorted ones move, so this is checked all the time.
            float distance = FlatDistance(player.Position, fate.Position);
            if (_item != 0 && _joined && Collect(fate, player))
                return ETaskResult.StillRunning;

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

                if (_item != 0 && !_joined)
                {
                    // Something may lie around here already.
                    _joined = true;
                    return ETaskResult.StillRunning;
                }

                _joined = true;
                StartFight();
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

        private void StartFight() => combat.Start(_fight = new CombatController.CombatData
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

        private void CountItems()
        {
            if (_item == 0)
                return;

            int carried = Inventory.Count(_item);
            if (carried == _carried)
                return;

            if (carried < _carried && _work == EFateWork.HandIn)
            {
                _handedIn = true;
                logger.LogInformation("Handed in {Count} items for FATE {Id}", _carried - carried, Task.FateId);
            }

            _carried = carried;
            _progressAt = DateTime.Now;
            _talks = _pickupTries = 0;
        }

        // False: it goes on with the fight.
        private bool Collect(IFate fate, IGameObject player)
        {
            bool inCombat = condition[ConditionFlag.InCombat];
            IGameObject? item = inCombat ? null : NextPickup(fate, player);
            EFateWork work = FateDelivery.Next(_carried, fate.Progress, fate.TimeRemaining, _handedIn, inCombat, item != null);
            if (work != _work)
            {
                (_work, _workSince) = (work, DateTime.Now);
                if (movement.Destination != null)
                    movement.Stop();
            }

            if (_fight != null)
                _fight.AttackersOnly = work != EFateWork.Fight;
            if (work == EFateWork.Fight)
                return false;

            bool talking = work == EFateWork.HandIn && condition.Any(ConditionFlag.OccupiedInEvent, ConditionFlag.OccupiedInQuestEvent);
            bool fightsBack = inCombat && !talking && (work != EFateWork.HandIn || DateTime.Now - _workSince < FightBackLimit);
            if (combat.IsRunning && !fightsBack)
                combat.Stop("Collecting for the FATE");
            if (combat.HasPendingCleanup)
            {
                combat.RetryCleanup();
                return true;
            }

            if (fightsBack)
            {
                if (!combat.IsRunning)
                {
                    StartFight();
                    _fight!.AttackersOnly = true;
                }

                combat.Update();
                return true;
            }

            SyncLevel(fate);
            if (work == EFateWork.HandIn)
                HandIn(fate, player);
            else if (item != null)
                PickUp(player, item);
            return true;
        }

        private unsafe IGameObject? NextPickup(IFate fate, IGameObject player) => objectTable
            .Where(x => x.ObjectKind == ObjectKind.EventObj && x.IsTargetable && !_badPickups.Contains(x.GameObjectId) &&
                        ((GameObject*)x.Address)->FateId == fate.FateId && FlatDistance(x.Position, fate.Position) < fate.Radius * 0.85f)
            // The one it's walking to stays the one.
            .MinBy(x => x.GameObjectId == _pickup ? 0 : 1 + Vector3.Distance(x.Position, player.Position));

        private void PickUp(IGameObject player, IGameObject item)
        {
            if (item.GameObjectId != _pickup)
            {
                (_pickup, _pickupTries) = (item.GameObjectId, 0);
                if (movement.Destination != null)
                    movement.Stop();
            }

            if (!Reaches(player, item.Position) || DateTime.Now < _nextTalk || condition[ConditionFlag.Casting] || gameFunctions.IsOccupied())
                return;

            if (_pickupTries++ >= MaxPickups)
            {
                _badPickups.Add(item.GameObjectId);
                return;
            }

            _nextTalk = DateTime.Now.AddSeconds(1.5);
            gameFunctions.InteractWith(item);
        }

        private unsafe void HandIn(IFate fate, IGameObject player)
        {
            // TextAdvance fills in the request and hands it over.
            if (GenericHelpers.TryGetAddonMaster<AddonMaster.Talk>(out var talk) && talk.IsAddonReady)
            {
                if (EzThrottler.Throttle("Fate.Talk", 500))
                    talk.Click();
                return;
            }

            if (gameFunctions.IsOccupied())
                return;

            IGameObject? npc = FindNpc(fate);
            if (!Reaches(player, npc?.Position ?? fate.Position) || npc == null || DateTime.Now < _nextTalk)
                return;

            _talks++;
            _nextTalk = DateTime.Now.AddSeconds(2.5);
            gameFunctions.InteractWith(npc);
        }

        private unsafe IGameObject? FindNpc(IFate fate)
        {
            const uint starterIcon = 60093, helperIcon = 60732;
            uint id = ((FateContext*)fate.Address)->ObjectiveNpc;
            return (id is 0 or 0xE0000000 ? null : objectTable.FirstOrDefault(x => x.EntityId == id)) ??
                   objectTable.FirstOrDefault(x => x is IBattleNpc && ((GameObject*)x.Address)->FateId == fate.FateId &&
                                                   ((GameObject*)x.Address)->NamePlateIconId is starterIcon or helperIcon);
        }

        // Walks up to it and gets off the mount.
        private bool Reaches(IGameObject player, Vector3 target)
        {
            if (Vector3.Distance(player.Position, target) > Reach)
            {
                Walk(EMovementType.Quest, target, Reach - 1);
                return false;
            }

            if (movement.Destination != null)
                movement.Stop();
            if (!condition[ConditionFlag.Mounted])
                return true;
            if (EzThrottler.Throttle("Fate.GetOff", 1000))
                gameFunctions.Unmount();
            return false;
        }

        private ETaskResult End()
        {
            // At the end the table keeps the last progress for a moment, or drops the FATE at once.
            FateState? state = fateTable.FirstOrDefault(x => x.FateId == Task.FateId)?.State;
            bool finished = _joined && state != FateState.Failed && (_item == 0 || _handedIn);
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
            // Another one may be easier to reach.
            if (_work == EFateWork.PickUp)
                _badPickups.Add(_pickup);
            else
                _walkFailures++;
            _nextWalk = DateTime.Now.AddSeconds(5);
        }

        public void StopNow()
        {
            combat.Stop("FATE step over");
            if (movement.Destination != null)
                movement.Stop();
        }

        public string GetDebugState() => _joined && _item != 0 ? _LF("In a FATE: {0} ({1}%, carrying {2} to hand in)", Task.Name, _progress, _carried) : _joined ? _LF("In a FATE: {0} ({1}%)", Task.Name, _progress) : _LF("Going to a FATE: {0}", Task.Name);

        // Once there it fights on its own.
        public override bool ShouldInterruptOnDamage() => !_joined;
    }
}
