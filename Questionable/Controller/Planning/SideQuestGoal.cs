// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Quest = Questionable.Domain.Quest;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Side quests one by one: a preset with everything needed before its quests, or whatever the player's level allows.
[RegisterSingleton<IGoalRunner, SideQuestGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class SideQuestGoal(
    PriorityPresets presets,
    QuestData questData,
    QuestRegistry questRegistry,
    QuestFunctions questFunctions,
    QuestController questController,
    QuestStarter questStarter,
    AutoDutyProvider autoDuty,
    BossModIpc bossMod,
    IClientState clientState) : IGoalRunner
{
    internal const string AnyQuest = "";
    private static readonly TimeSpan FirstWait = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan LaterWait = TimeSpan.FromHours(3);

    internal sealed record Candidate(ElementId Id, bool Accepted, uint TerritoryId);

    private readonly Dictionary<ElementId, (int Times, DateTime Until)> _failed = [];

    public EGoal Kind => EGoal.SideQuests;

    public GoalCheck Check(PlanGoal goal)
    {
        if (goal.Preset != AnyQuest && presets.GetName(goal.Preset) == null)
            return GoalCheck.Blocked(_L("Pick which quests to do first."));

        List<ElementId> wanted = Wanted(goal);
        if (wanted.Count == 0)
            return GoalCheck.Done(_L("No quests left"));
        // Stops at the first one it finds; looking at all of them takes a moment.
        return Candidates(wanted).Any()
            ? GoalCheck.Ready
            : GoalCheck.Blocked(_LF("The other {0} quests need a higher level, the main story or you.", wanted.Count));
    }

    public GoalRound? CreateRound(PlanGoal goal)
    {
        if (Pick(Candidates(Wanted(goal)), clientState.TerritoryType) is not { } pick || !questRegistry.TryGetQuest(pick.Id, out Quest? quest))
            return null;

        return new(quest.Info.Name)
        {
            StartRun = () =>
            {
                questController.SetNextQuest(quest);
                questStarter.StartSingleQuest("Plan");
            },
            IsDone = () => questFunctions.IsQuestComplete(quest.Id),
            Ended = ok => NoteEnd(quest.Id, ok, DateTime.Now),
            Count = () => 1,
        };
    }

    // One that is already in the journal first, then one that starts in this zone.
    internal static Candidate? Pick(IEnumerable<Candidate> candidates, uint territoryId) =>
        candidates.OrderByDescending(x => x.Accepted).ThenByDescending(x => x.TerritoryId == territoryId).FirstOrDefault();

    internal static bool IsPlainSideQuest(QuestInfo quest) =>
        !quest.IsMainScenarioQuest && !quest.IsRepeatable && !quest.IsSeasonalEvent && quest.AlliedSociety == EAlliedSociety.None;

    internal void NoteEnd(ElementId id, bool ok, DateTime now)
    {
        if (ok)
        {
            _failed.Remove(id);
            return;
        }

        int times = _failed.GetValueOrDefault(id).Times + 1;
        _failed[id] = (times, now + (times == 1 ? FirstWait : LaterWait));
    }

    internal bool IsWaiting(ElementId id, DateTime now) => _failed.TryGetValue(id, out var failed) && now < failed.Until;

    private List<ElementId> Wanted(PlanGoal goal)
    {
        if (goal.Preset != AnyQuest)
            return presets.TryGetById(goal.Preset, out _, out List<ElementId>? quests)
                ? [.. quests.Where(x => !questFunctions.IsQuestComplete(x))]
                : [];

        return
        [
            .. questRegistry.AllQuests.Where(x => !x.Root.Disabled && x.Info is QuestInfo info && IsPlainSideQuest(info) &&
                    !questFunctions.IsQuestComplete(x.Id) && !questFunctions.IsQuestUnobtainable(x.Id))
                .OrderBy(x => x.Info.Level).ThenBy(x => x.Id.Value).Select(x => x.Id),
        ];
    }

    private IEnumerable<Candidate> Candidates(List<ElementId> wanted)
    {
        HashSet<ElementId> seen = [];
        DateTime now = DateTime.Now;
        foreach (ElementId id in wanted.SelectMany(WithEarlier))
            if (seen.Add(id) && !IsWaiting(id, now) && questRegistry.TryGetQuest(id, out Quest? quest) && CanDo(quest))
                yield return new(id, questFunctions.IsQuestAccepted(id), quest.FindSequence(0)?.FindStep(0)?.TerritoryId ?? 0);
    }

    // A quest behind the main story has to wait for it.
    private IEnumerable<ElementId> WithEarlier(ElementId id)
    {
        if (id is not QuestId questId || questFunctions.IsQuestAccepted(id))
            return [id];

        (List<QuestId> chain, QuestId? story) = QuestChain.Before(questId,
            x => questData.TryGetQuestInfo(x, out IQuestInfo? info) ? info : null, questFunctions.IsPreviousQuestMet);
        return story == null ? chain : [];
    }

    private bool CanDo(Quest quest)
    {
        if (quest.Root.Disabled || SetAsideQuests.Contains(quest.Id, questFunctions.GetQuestSequence(quest.Id)))
            return false;

        bool accepted = questFunctions.IsQuestAccepted(quest.Id);
        if (accepted ? questFunctions.IsQuestHidden(quest.Id)
                : !questFunctions.IsReadyToAcceptQuest(quest.Id) || !questFunctions.HasClassJobAtQuestLevel(quest.Id))
            return false;

        byte sequence = questFunctions.GetQuestSequence(quest.Id);
        return quest.AllSteps().Where(x => !accepted || x.Sequence.Sequence >= sequence).All(x => CanDo(quest, x.Step));
    }

    private bool CanDo(Quest quest, QuestStep step) => step.InteractionType switch
    {
        EInteractionType.Instruction or EInteractionType.WaitForManualProgress => false,
        EInteractionType.Snipe => questFunctions.CanSnipe,
        EInteractionType.Duty => autoDuty.CanRunDuty(step.DutyOptions),
        EInteractionType.SinglePlayerDuty => bossMod.CanRunQuestBattle(quest.Id, step.SinglePlayerDutyOptions),
        _ => true,
    };
}
