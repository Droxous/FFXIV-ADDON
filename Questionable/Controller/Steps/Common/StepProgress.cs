namespace Questionable.Controller.Steps.Common;

// Whether the quest has noticed what a step did.
internal static class StepProgress
{
    internal static Func<bool> Watch(IQuestGameState gameState, ElementId quest, QuestSequence sequence, QuestStep step) =>
        () => IsDone(gameState.GetQuestProgressInfo(quest), sequence.Sequence, step.CompletionQuestVariablesFlags);

    internal static bool IsDone(QuestProgressInfo? progress, int sequence, IList<QuestWorkValue?> flags) =>
        progress != null && (progress.Sequence > sequence || QuestWorkUtils.HasCompletionFlags(flags) && QuestWorkUtils.Matches(flags, progress));
}
