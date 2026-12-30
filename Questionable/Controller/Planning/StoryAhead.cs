using Quest = Questionable.Domain.Quest;

namespace Questionable.Controller.Planning;

// Looks through the next quests of the main story for the first one that can't be done without the player.
[RegisterSingleton]
internal sealed class StoryAhead(
    IQuestCatalog catalog,
    QuestFunctions questFunctions,
    IQuestGameState state,
    AutoDutyProvider autoDuty,
    BossModIpc bossMod,
    GroupDuty groupDuty,
    Configuration configuration)
{
    internal const int MostQuests = 100;

    // Quests: how many can be done before that. LevelTo: up to where jobs are leveled for them.
    internal sealed record Outlook(int Quests, string? First, string? Stop, int LevelTo);

    public Outlook Look()
    {
        int count = 0, levelTo = 0;
        string? first = null;
        foreach (QuestInfo quest in Next().Take(MostQuests))
        {
            first ??= quest.Name;
            if (FindStop(quest) is { } stop)
                return new(count, first, stop, levelTo);

            if (quest.Level > state.StoryLevel)
                levelTo = quest.Level;
            count++;
        }

        return new(count, first, null, levelTo);
    }

    public IEnumerable<QuestInfo> Next() =>
        Order([.. catalog.MainScenarioQuests.Where(x => !questFunctions.IsQuestComplete(x.QuestId) && !questFunctions.IsQuestUnobtainable(x.QuestId))],
            x => (QuestId)x.QuestId, x => x.PreviousQuests.Select(y => y.QuestId));

    // Each quest comes after the ones it needs. What isn't in the list doesn't hold anything up.
    internal static IEnumerable<T> Order<T>(List<T> left, Func<T, QuestId> idOf, Func<T, IEnumerable<QuestId>> needs)
    {
        HashSet<QuestId> open = [.. left.Select(idOf)];
        while (left.FindIndex(x => !needs(x).Any(open.Contains)) is var next and >= 0)
        {
            T quest = left[next];
            left.RemoveAt(next);
            open.Remove(idOf(quest));
            yield return quest;
        }
    }

    private string? FindStop(QuestInfo info)
    {
        if (!catalog.TryGetQuest(info.QuestId, out Quest? quest) || quest.Root.Disabled)
            return _LF("There is no route for '{0}' yet.", info.Name);
        if (info.Level > state.StoryLevel && !configuration.Plan.LevelForStory)
            return _LF("'{0}' needs level {1}.", info.Name, info.Level);

        byte from = questFunctions.IsQuestAccepted(quest.Id) ? questFunctions.GetQuestSequence(quest.Id) : (byte)0;
        return quest.AllSteps().Where(x => x.Sequence.Sequence >= from).Select(x => FindStop(quest, x.Step)).FirstOrDefault(x => x != null);
    }

    private string? FindStop(Quest quest, QuestStep step) => step.InteractionType switch
    {
        EInteractionType.Instruction or EInteractionType.WaitForManualProgress => _LF("'{0}' has a part that you have to do yourself.", quest.Info.Name),
        EInteractionType.Snipe when !questFunctions.CanSnipe => _LF("'{0}' has a part that you have to do yourself.", quest.Info.Name),
        EInteractionType.Duty when step.DutyOptions is { } duty && !autoDuty.CanRunDuty(duty) && !groupDuty.MayQueue(duty.ContentFinderConditionId) =>
            _LF("'{0}' needs '{1}', which you have to run yourself.", quest.Info.Name, TerritoryData.CfcName(duty.ContentFinderConditionId) ?? "?"),
        EInteractionType.SinglePlayerDuty when !bossMod.CanRunQuestBattle(quest.Id, step.SinglePlayerDutyOptions) =>
            _LF("'{0}' has a fight that you have to do yourself.", quest.Info.Name),
        _ => null,
    };
}
