namespace Questionable.Controller.Steps.Interactions;

internal static class Say
{
    internal static bool IsPreventedTurnIn(QuestStep step, Configuration configuration) =>
        step.InteractionType == EInteractionType.CompleteQuest && configuration.Advanced.PreventQuestCompletion;

    internal sealed class Factory(ExcelFunctions excelFunctions, Configuration configuration, ICondition condition, IQuestGameState gameState) : ITaskFactory
    {
        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            if (step.InteractionType is EInteractionType.AcceptQuest or EInteractionType.CompleteQuest)
            {
                if (step.ChatMessage == null || IsPreventedTurnIn(step, configuration))
                    return [];
            }
            else if (step.InteractionType != EInteractionType.Say)
                return [];


            if (step.ChatMessage == null)
                throw new ArgumentException($"{nameof(step.ChatMessage)} is missing", nameof(step));

            string excelString =
                excelFunctions.GetDialogueText(quest, step.ChatMessage.ExcelSheet, step.ChatMessage.Key, isRegex: false)
                    .GetString() ?? throw new InvalidOperationException($"No text for {step.ChatMessage.Key}");

            MountStep.UnmountTask unmount = new();
            Task task = new(excelString) { Worked = StepProgress.Watch(gameState, quest.Id, sequence, step) };
            return [new WaitCondition.Task(() => !condition[ConditionFlag.InCombat], "Wait(not in combat)"), unmount, task];
        }
    }

    internal sealed record Task(string ChatMessage) : ITask
    {
        public Func<bool>? Worked { get; init; }
        public override string ToString() => $"Say({ChatMessage})";
    }

    internal sealed class Executor(ChatFunctions chatFunctions) : DelayedTaskExecutor<Task>
    {
        protected override bool StartInternal()
        {
            chatFunctions.ExecuteCommand($"/say {Task.ChatMessage}");
            return true;
        }

        protected override bool Worked => Task.Worked?.Invoke() == true;

        public override bool ShouldInterruptOnDamage() => true;
    }
}
