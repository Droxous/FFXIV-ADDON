using Questionable.Controller.CombatModules;
using Questionable.Controller.Steps.Shared;
namespace Questionable.Controller.Steps.Interactions;

internal static class Combat
{
    internal sealed class Factory() : ITaskFactory
    {
        private const ushort Mount147Id = 147;

        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            if (step.InteractionType != EInteractionType.Combat)
                yield break;
            if (SocietyFates.IsStep(quest.Id, step))
                yield break;
            if (!step.EnemySpawnType.HasValue)
                throw new ArgumentException($"{nameof(step.EnemySpawnType)} is missing", nameof(step));

            if (GameFunctions.GetMountId() != MagitekArmorModule.MountId &&
                GameFunctions.GetMountId() != Mount147Id)
            {
                yield return new MountStep.UnmountTask();
            }

            if (step.CombatDelaySecondsAtStart != null)
                yield return new WaitAtStart.WaitDelay(TimeSpan.FromSeconds(step.CombatDelaySecondsAtStart.Value));

            // The fight itself waits for the enemies to show up.
            const double delayAfter = 0.5;
            switch (step.EnemySpawnType)
            {
                case EEnemySpawnType.AfterInteraction:
                    if (!step.DataId.HasValue)
                        throw new ArgumentException($"{nameof(step.DataId)} is missing", nameof(step));

                    yield return new Interact.Task(step.DataId.Value, quest, EInteractionType.None, SkipMarkerCheck: true);
                    yield return new WaitAtEnd.WaitDelay(TimeSpan.FromSeconds(delayAfter));
                    yield return CreateTask(quest, sequence, step);
                    break;

                case EEnemySpawnType.AfterItemUse:
                    if (!step.ItemId.HasValue)
                        throw new ArgumentException($"{nameof(step.ItemId)} is missing", nameof(step));

                    if (step.GroundTarget == true)
                    {
                        if (step.DataId != null)
                        {
                            yield return new UseItem.UseOnGround(quest.Id, step.DataId.Value, step.ItemId.Value,
                                step.CompletionQuestVariablesFlags, StartingCombat: true);
                        }
                        else
                        {
                            if (!step.Position.HasValue)
                                throw new ArgumentException($"{nameof(step.Position)} is missing", nameof(step));

                            yield return new UseItem.UseOnPosition(quest.Id, step.Position.Value, step.ItemId.Value,
                                step.CompletionQuestVariablesFlags, StartingCombat: true);
                        }
                    }
                    else if (step.DataId != null)
                    {
                        yield return new UseItem.UseOnObject(quest.Id, step.DataId.Value, step.ItemId.Value,
                            step.CompletionQuestVariablesFlags, StartingCombat: true);
                    }
                    else
                    {
                        yield return new UseItem.UseOnSelf(quest.Id, step.ItemId.Value,
                            step.CompletionQuestVariablesFlags, StartingCombat: true);
                    }

                    yield return new WaitAtEnd.WaitDelay(TimeSpan.FromSeconds(delayAfter));
                    yield return CreateTask(quest, sequence, step);
                    break;

                case EEnemySpawnType.AfterAction:
                    if (!step.DataId.HasValue)
                        throw new ArgumentException($"{nameof(step.DataId)} is missing", nameof(step));
                    if (!step.Action.HasValue)
                        throw new ArgumentException($"{nameof(step.Action)} is missing", nameof(step));

                    if (!step.Action.Value.RequiresMount())
                        yield return new MountStep.UnmountTask();
                    yield return new ActionStep.UseOnObject(step.DataId.Value, Quest: null, step.Action.Value, CompletionFlags: null);
                    yield return new WaitAtEnd.WaitDelay(TimeSpan.FromSeconds(delayAfter));
                    yield return CreateTask(quest, sequence, step);
                    break;

                case EEnemySpawnType.AfterEmote:
                    if (!step.Emote.HasValue)
                        throw new ArgumentException($"{nameof(step.Emote)} is missing", nameof(step));

                    yield return new MountStep.UnmountTask();
                    if (step.DataId != null)
                        yield return new Emote.UseOnObject(step.Emote.Value, step.DataId.Value);
                    else
                        yield return new Emote.UseOnSelf(step.Emote.Value);
                    yield return new WaitAtEnd.WaitDelay(TimeSpan.FromSeconds(delayAfter));
                    yield return CreateTask(quest, sequence, step);
                    break;

                case EEnemySpawnType.AutoOnEnterArea:
                    if (step.CombatDelaySecondsAtStart == null)
                        yield return new WaitAtEnd.WaitDelay(TimeSpan.FromSeconds(delayAfter));

                    yield return CreateTask(quest, sequence, step);
                    break;

                case EEnemySpawnType.OverworldEnemies:
                case EEnemySpawnType.FateEnemies:
                case EEnemySpawnType.FinishCombatIfAny:
                    yield return CreateTask(quest, sequence, step);
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(step), $"Unknown spawn type {step.EnemySpawnType}");
            }
        }

        private static Task CreateTask(Quest quest, QuestSequence sequence, QuestStep step)
        {
            if (!step.EnemySpawnType.HasValue)
                throw new ArgumentException($"{nameof(step.EnemySpawnType)} is missing", nameof(step));

            bool isLastStep = sequence.Steps[^1] == step;
            return CreateTask(quest.Id,
                sequence.Sequence,
                isLastStep,
                step.EnemySpawnType.Value,
                step.KillEnemyDataIds,
                step.CompletionQuestVariablesFlags,
                step.ComplexCombatData,
                step.CombatItemUse,
                step.EnemySpawnType == EEnemySpawnType.OverworldEnemies ? step.Position : null);
        }

        internal static Task CreateTask(ElementId? elementId,
            int sequence,
            bool isLastStep,
            EEnemySpawnType enemySpawnType,
            IList<uint> killEnemyDataIds,
            IList<QuestWorkValue?> completionFlags,
            IList<ComplexCombatData> complexCombatData,
            CombatItemUse? combatItemUse,
            Vector3? searchFrom = null)
        {
            return new(new()
            {
                ElementId = elementId,
                Sequence = sequence,
                CompletionQuestVariablesFlags = completionFlags,
                SpawnType = enemySpawnType,
                KillEnemyDataIds = killEnemyDataIds.ToList(),
                ComplexCombatDatas = complexCombatData.ToList(),
                CombatItemUse = combatItemUse,
                SearchFrom = searchFrom,
            }, completionFlags, isLastStep);
        }
    }

    internal sealed record Recheck : ITask
    {
        public override string ToString() => "Check combat after interruption";
    }

    internal sealed class RecheckExecutor(ICondition condition)
        : TaskExecutor<Recheck>, ITaskExecutor.IExtraTaskCreator
    {
        protected override bool Start() => true;

        public override ETaskResult Update() => ETaskResult.CreateNewTasks;

        public IEnumerable<ITask> CreateExtraTasks()
        {
            if (!condition[ConditionFlag.InCombat])
                yield break;

            if (condition[ConditionFlag.Mounted])
                yield return new MountStep.UnmountTask();

            yield return Factory.CreateTask(elementId: null, -1, isLastStep: false,
                EEnemySpawnType.FinishCombatIfAny, [], [], [], combatItemUse: null);
        }

        public override bool ShouldInterruptOnDamage() => false;
    }

    internal sealed record Task
    (
        CombatController.CombatData CombatData,
        IList<QuestWorkValue?> CompletionFlags,
        bool IsLastStep) : ITask
    {
        public override string ToString()
        {
            if (CombatData.SpawnType == EEnemySpawnType.FinishCombatIfAny)
                return "HandleCombat(wait: not in combat, optional)";
            if (QuestWorkUtils.HasCompletionFlags(CompletionFlags))
                return "HandleCombat(wait: QW flags)";
            if (IsLastStep)
                return "HandleCombat(wait: next sequence)";

            return "HandleCombat(wait: not in combat)";
        }
    }

    internal sealed class Executor
    (
        CombatController combatController,
        IQuestGameState gameState,
        MovementController movementController,
        GameFunctions gameFunctions,
        LostFights lostFights,
        FightMemory fightMemory,
        AllyCare allyCare,
        RunLog runLog,
        IObjectTable objectTable,
        ICondition condition,
        ILogger<Executor> logger) : TaskExecutor<Task>
    {
        // Winning also takes the game a moment to notice.
        private static readonly TimeSpan Grace = TimeSpan.FromSeconds(10);
        // More enemies may still be coming, and walking away would lose the fight.
        private static readonly TimeSpan LongGrace = TimeSpan.FromSeconds(30);

        private CombatController.EStatus _status = CombatController.EStatus.NotStarted;
        private DateTime? _quietSince;
        private StepOut? _stepOut;

        protected override bool Start()
        {
            (_quietSince, _stepOut) = (null, null);
            bool starts = combatController.Start(Task.CombatData);
            if (starts)
                fightMemory.Enter(Task.CombatData.ElementId, Task.CombatData.Sequence);
            return starts;
        }

        public override ETaskResult Update()
        {
            if (_stepOut is { } stepOut)
                return Leave(stepOut);

            _status = combatController.Update();
            if (_status != CombatController.EStatus.Complete)
            {
                _quietSince = null;
                return ETaskResult.StillRunning;
            }

            if (QuestWorkUtils.HasCompletionFlags(Task.CompletionFlags) &&
                Task.CombatData.ElementId is QuestId questId)
            {
                QuestProgressInfo? questWork = gameState.GetQuestProgressInfo(questId);
                if (questWork == null)
                    return ETaskResult.StillRunning;

                if (QuestWorkUtils.Matches(Task.CompletionFlags, questWork))
                    return ETaskResult.TaskComplete;

                // On the last step the quest itself has to go on.
                if (!Task.IsLastStep && combatController.IsSettled(Task.CompletionFlags))
                {
                    combatController.Stop("No enemies wanted");
                    return ETaskResult.TaskComplete;
                }

                return CheckLoss();
            }

            if (Task.IsLastStep)
                return CheckLoss();

            combatController.Stop("Combat task complete");
            return ETaskResult.TaskComplete;
        }

        // The fight is over, but the quest didn't go on.
        private ETaskResult CheckLoss()
        {
            if (Task.CombatData.ElementId is not { } quest || !CanStartAgain(Task.CombatData.SpawnType))
                return ETaskResult.StillRunning;

            DateTime now = DateTime.Now;
            if (_quietSince == null || combatController.HasEnemy || movementController.IsPathRunning || gameFunctions.IsOccupied() ||
                condition.Any(ConditionFlag.InCombat, ConditionFlag.Unconscious, ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78))
                _quietSince = now;
            // Someone who already fought the ambush on the way has to come in again too.
            bool lost = combatController.WasLost;
            if (now - _quietSince < (lost ? Grace : LongGrace))
                return ETaskResult.StillRunning;

            bool byArea = Task.CombatData.SpawnType == EEnemySpawnType.AutoOnEnterArea;
            if (!lost && !byArea)
                return ETaskResult.StillRunning;

            int sequence = Task.CombatData.Sequence;
            if (lostFights.Count(quest, sequence) >= LostFights.Max)
                return lost ? throw new TaskException(_LE("The fight was lost {0} times.", LostFights.Max)) : ETaskResult.StillRunning;

            int count = lostFights.Add(quest, sequence);
            logger.LogWarning("The fight ended without progress ({Count}/{Max}), lost: {Lost}, fallen: {Fallen}", count, LostFights.Max, lost, allyCare.Fallen);
            FightLesson? lesson = lost ? fightMemory.Lose(allyCare.Fallen, allyCare.Killers, now) : null;
            runLog.Add(ERunEvent.Retry, $"{Describe(lost, allyCare.Fallen)} {lesson?.Change}".TrimEnd());
            combatController.Stop("Fight lost");
            if (!byArea || objectTable[0] is not { } player)
                return ETaskResult.RetryStep;

            _stepOut = new(player.Position);
            return ETaskResult.StillRunning;
        }

        // These fights only start when someone walks in.
        private ETaskResult Leave(StepOut stepOut)
        {
            if (movementController.IsPathRunning)
                return ETaskResult.StillRunning;
            if (objectTable[0] is not { } player || stepOut.Next(player.Position) is not { } place)
                return ETaskResult.RetryStep;

            try
            {
                movementController.NavigateTo(EMovementType.Combat, dataId: null, place, new()
                {
                    StopDistance = 10,
                    VerticalStopDistance = float.MaxValue,
                    Optional = true,
                });
            }
            catch (MovementController.PathfindingException e)
            {
                logger.LogInformation(e, "Can't step out to {Place}", place);
            }

            return ETaskResult.StillRunning;
        }

        internal static string Describe(bool lost, string? fallen) =>
            !lost ? _L("The fight was over, but the quest didn't go on. Starting it again.")
            : fallen != null ? _LF("The fight was lost, probably because {0} was defeated. Trying again.", fallen)
            : _L("The fight was lost. Trying again.");

        internal static bool CanStartAgain(EEnemySpawnType type) => type is EEnemySpawnType.AutoOnEnterArea or EEnemySpawnType.AfterInteraction
            or EEnemySpawnType.AfterItemUse or EEnemySpawnType.AfterAction or EEnemySpawnType.AfterEmote;

        public override bool ShouldInterruptOnDamage() => false;
    }
}
