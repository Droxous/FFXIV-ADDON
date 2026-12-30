using Questionable.Controller.Steps.Shared;
namespace Questionable.Controller.Steps.Interactions;

internal static class Emote
{
    internal sealed class Factory(Configuration configuration, ICondition condition, IQuestGameState gameState) : ITaskFactory
    {
        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            if (step.InteractionType is EInteractionType.AcceptQuest or EInteractionType.CompleteQuest
                or EInteractionType.SinglePlayerDuty)
            {
                if (step.Emote == null)
                    yield break;
                if (step.InteractionType is EInteractionType.CompleteQuest)
                {
                    if (configuration.Advanced.PreventQuestCompletion)
                    {
                        if (configuration.Advanced.AbandonQuestBeforeCompletion)
                            yield return new AbandonQuest.Task(quest);
                        yield break;
                    }
                }
            }
            else if (step.InteractionType != EInteractionType.Emote)
                yield break;
            if (!step.Emote.HasValue)
                throw new ArgumentException($"{nameof(step.Emote)} is missing", nameof(step));

            yield return new WaitCondition.Task(() => !condition[ConditionFlag.InCombat], "Wait(not in combat)");
            yield return new MountStep.UnmountTask();
            Func<bool> worked = StepProgress.Watch(gameState, quest.Id, sequence, step);
            if (step.DataId != null)
                yield return new UseOnObject(step.Emote.Value, step.DataId.Value) { Worked = worked };
            else
                yield return new UseOnSelf(step.Emote.Value) { Worked = worked };
        }
    }

    internal sealed record UseOnObject(EEmote Emote, uint DataId) : ITask
    {
        public Func<bool>? Worked { get; init; }
        public override string ToString() => $"Emote({Emote} on {DataId})";
    }

    internal sealed class UseOnObjectExecutor(ChatFunctions chatFunctions)
        : DelayedTaskExecutor<UseOnObject>
    {
        private bool _emoteFired;

        protected override bool StartInternal()
        {
            _emoteFired = chatFunctions.UseEmote(Task.DataId, Task.Emote);
            return true;
        }

        protected override bool Worked => _emoteFired && Task.Worked?.Invoke() == true;

        protected override ETaskResult UpdateInternal()
        {
            if (!_emoteFired)
                throw new TaskException(_LE("Couldn't find {0} to use an emote on", Task.DataId));

            return ETaskResult.TaskComplete;
        }

        public override bool ShouldInterruptOnDamage() => true;
    }

    internal sealed record UseOnSelf(EEmote Emote) : ITask
    {
        public Func<bool>? Worked { get; init; }
        public override string ToString() => $"Emote({Emote})";
    }

    internal sealed class UseOnSelfExecutor(ChatFunctions chatFunctions) : DelayedTaskExecutor<UseOnSelf>
    {
        protected override bool StartInternal()
        {
            chatFunctions.UseEmote(Task.Emote);
            return true;
        }

        protected override bool Worked => Task.Worked?.Invoke() == true;

        public override bool ShouldInterruptOnDamage() => true;
    }
}
