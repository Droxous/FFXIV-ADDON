using ECommons.ExcelServices;
using Questionable.Controller.Steps.Shared;
using static Questionable.Utils.CacheUtils;
using Quest = Questionable.Domain.Quest;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Side quests one by one: a preset with everything needed before its quests, or whatever the player's level allows.
[RegisterSingleton(Registration = RegistrationStrategy.SelfWithProxyFactory, Duplicate = DuplicateStrategy.Append)]
internal sealed class SideQuestGoal(
    PriorityPresets presets,
    QuestData questData,
    QuestRegistry questRegistry,
    QuestFunctions questFunctions,
    QuestController questController,
    QuestStarter questStarter,
    AutoDutyProvider autoDuty,
    BossModIpc bossMod,
    ClassJobUtils classJobUtils,
    LeveBook leveBook,
    MateriaBag materiaBag,
    TrackRecord trackRecord,
    IClientState clientState,
    IObjectTable objectTable) : IGoalRunner
{
    internal const string AnyQuest = "";
    private const int LooksAhead = 10;
    private static readonly TimeSpan FirstWait = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan LaterWait = TimeSpan.FromHours(3);

    // Switches: another job has to take it.
    internal sealed record Candidate(ElementId Id, bool Accepted, uint TerritoryId, bool Switches = false, Vector3? Position = null);

    private static readonly TimeSpan NothingHere = TimeSpan.FromSeconds(20);

    private readonly Dictionary<ElementId, (int Times, DateTime Until)> _failed = [];
    private CachedValue<List<(Job Job, int Level)>> _gearsets = new(ttlSeconds: 1);
    // Zones without work, so that other goals don't look through all quests after each round.
    private readonly Dictionary<(PlanGoal Goal, uint Zone), DateTime> _nothingHere = [];

    private (ElementId Quest, Job Job)? _switchedFor;

    public EGoal Kind => EGoal.SideQuests;

    public void Begin()
    {
        _failed.Clear();
        _nothingHere.Clear();
        _switchedFor = null;
    }

    public GoalCheck Check(PlanGoal goal)
    {
        if (goal.Preset != AnyQuest && presets.GetName(goal.Preset) == null)
            return GoalCheck.Blocked(_L("Pick which quests to do first."));

        List<ElementId> wanted = Wanted(goal);
        if (wanted.Count == 0)
            return GoalCheck.Done(_L("No quests left"));
        // Stops at the first one it finds; looking at all of them takes a moment.
        if (Candidates(wanted).Any())
            return GoalCheck.Ready;

        return NextRetry(wanted.SelectMany(WithEarlier), DateTime.Now) is { } retry
            ? GoalCheck.Blocked(_L("Some quests failed and get another try later."), retry)
            : GoalCheck.Blocked(_LF("The other {0} quests need a higher level, the main story or you.", wanted.Count));
    }

    // The same for quests that another goal needs.
    internal bool HasWork(List<ElementId> wanted) => Candidates(Open(wanted)).Any();

    internal DateTime? RetryAt(List<ElementId> wanted) => NextRetry(Open(wanted).SelectMany(WithEarlier), DateTime.Now);

    private List<ElementId> Open(List<ElementId> wanted) => [.. wanted.Where(x => !questFunctions.IsQuestComplete(x))];

    public GoalOutlook Look(PlanGoal goal)
    {
        List<ElementId> wanted = Wanted(goal);
        return new(Pick(Candidates(wanted).Take(LooksAhead)) is { } first && questRegistry.TryGetQuest(first.Id, out Quest? quest)
            ? _LF("{0} quests are open, '{1}' comes first. Some may need the main story or a higher level.", wanted.Count, quest.Info.Name)
            : _LF("{0} quests are open.", wanted.Count))
        {
            Work = [(nameof(EGoal.SideQuests), wanted.Count)],
        };
    }

    public GoalRound? CreateRound(PlanGoal goal) => RoundFor(Wanted(goal));

    internal GoalRound? RoundFor(List<ElementId> wanted)
    {
        if (Pick(Candidates(Open(wanted))) is not { } pick || !questRegistry.TryGetQuest(pick.Id, out Quest? quest))
            return null;

        Job current = JobLeveling.CurrentJob;
        if (JobFor(quest) is { } job && job != current)
        {
            if (_switchedFor == (quest.Id, job))
            {
                _switchedFor = null;
                NoteEnd(quest.Id, ok: false, DateTime.Now);
                return null;
            }

            _switchedFor = (quest.Id, job);
            return new(_LF("Switching to {0}", job)) { Tasks = [new SwitchClassJob.Task(job), new WaitAtEnd.WaitDelay()], IsStep = true };
        }

        _switchedFor = null;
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
            IsTrial = trackRecord.IsUntried(quest),
            // What another goal can do in this zone goes before the way to the next one.
            CanYield = !pick.Accepted && pick.TerritoryId != clientState.TerritoryType,
        };
    }

    public bool HasWorkHere(PlanGoal goal)
    {
        uint zone = clientState.TerritoryType;
        DateTime now = DateTime.Now;
        if (_nothingHere.TryGetValue((goal, zone), out DateTime until) && now < until)
            return false;
        if (Candidates(Wanted(goal), startsIn: zone).Any())
            return true;

        _nothingHere[(goal, zone)] = now + NothingHere;
        return false;
    }

    private Candidate? Pick(IEnumerable<Candidate> candidates) => Pick(candidates, clientState.TerritoryType, objectTable[0]?.Position);

    // One that is already in the journal first, then the nearest one in this zone, then the zone with the most of them.
    internal static Candidate? Pick(IEnumerable<Candidate> candidates, uint territoryId, Vector3? here = null)
    {
        List<Candidate> all = [.. candidates];
        Dictionary<uint, int> starting = all.Where(x => !x.Accepted).CountBy(x => x.TerritoryId).ToDictionary();
        return all.OrderByDescending(x => x.Accepted).ThenByDescending(x => x.TerritoryId == territoryId).ThenBy(x => x.Switches)
            .ThenBy(x => x.TerritoryId == territoryId && x.Position is { } start && here is { } from ? Vector3.Distance(start, from) : 0)
            .ThenByDescending(x => x.TerritoryId == territoryId ? 0 : starting.GetValueOrDefault(x.TerritoryId))
            .FirstOrDefault();
    }

    internal static bool IsPlainSideQuest(QuestInfo quest) =>
        !quest.IsMainScenarioQuest && !quest.IsRepeatable && !quest.IsSeasonalEvent && quest.AlliedSociety == EAlliedSociety.None;

    // The game offers a quest only to the jobs it is for, and most have fights.
    private Job? JobFor(Quest quest)
    {
        if (questFunctions.IsQuestAccepted(quest.Id))
            return null;

        Job current = JobLeveling.CurrentJob;
        int level = JobLeveling.LevelOf(current);
        List<(Job, int)> gearsets = _gearsets.Get(() => [.. classJobUtils.GetJobGearSets(combatOnly: false).Select(x => (x.ClassJob, (int)x.Level))]);
        if (PickJob(quest.Info.ClassJobs, quest.Info.Level, current, level, gearsets) is { } job)
            return job;

        // Its route changes to the new job, so any other one will do for the way there.
        return StartsJob(quest.FindSequence(0)?.Steps, x => Inventory.Count(x) > 0) && quest.Info.ClassJobs.Any(x => JobLeveling.LevelOf(x) >= quest.Info.Level)
            ? PickJob([], quest.Info.Level, current, level, gearsets)
            : null;
    }

    // The first quest of a class or job makes its gearset, so there can't be one yet.
    internal static bool StartsJob(IReadOnlyList<QuestStep>? steps, Func<uint, bool> has) =>
        steps?.Any(x => x.InteractionType is EInteractionType.CreateGearset or EInteractionType.UpdateGearset) == true &&
        steps.Any(x => x is { InteractionType: EInteractionType.EquipItem, ItemId: { } weapon } && has(weapon));

    // Null: none of the player's jobs can take it.
    internal static Job? PickJob(IReadOnlyList<Job> questJobs, int level, Job current, int currentLevel, IReadOnlyList<(Job Job, int Level)> gearsets)
    {
        List<(Job Job, int Level)> fitting =
        [
            .. gearsets.Prepend((current, currentLevel)).Where(x => x.Item2 >= level && (questJobs.Count == 0 || questJobs.Contains(x.Item1)) &&
                (x.Item1 == current || !JobLeveling.IsLimited(x.Item1))),
        ];
        return fitting.OrderBy(x => CombatController.CantFight(x.Job)).ThenByDescending(x => x.Job == current).ThenByDescending(x => x.Level)
            .Select(x => (Job?)x.Job).FirstOrDefault();
    }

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

    internal DateTime? NextRetry(IEnumerable<ElementId> quests, DateTime now) =>
        _failed.Count == 0 ? null : quests.Where(x => IsWaiting(x, now)).Min(x => (DateTime?)_failed[x].Until);

    private List<ElementId> Wanted(PlanGoal goal)
    {
        if (goal.Preset != AnyQuest)
            return presets.TryGetById(goal.Preset, out _, out List<ElementId>? quests)
                ? [.. quests.Where(x => !questFunctions.IsQuestComplete(x) && IsFrom(goal, x))]
                : [];

        return
        [
            .. questRegistry.AllQuests.Where(x => !x.Root.Disabled && x.Info is QuestInfo info && IsPlainSideQuest(info) &&
                    GoalExpansion.Fits(goal, info.Expansion) && !questFunctions.IsQuestComplete(x.Id) && !questFunctions.IsQuestUnobtainable(x.Id))
                .OrderBy(x => x.Info.Level).ThenBy(x => x.Id.Value).Select(x => x.Id),
        ];
    }

    // What these need first counts as well, no matter where it is from.
    private bool IsFrom(PlanGoal goal, ElementId id) =>
        goal.Expansion == 0 || questData.TryGetQuestInfo(id, out IQuestInfo? info) && GoalExpansion.Fits(goal, info.Expansion);

    // With a zone only those that are taken there, which is cheaper to tell than whether they can be done.
    private IEnumerable<Candidate> Candidates(List<ElementId> wanted, uint? startsIn = null)
    {
        HashSet<ElementId> seen = [];
        DateTime now = DateTime.Now;
        foreach (ElementId id in wanted.SelectMany(WithEarlier))
            if (seen.Add(id) && !IsWaiting(id, now) && questRegistry.TryGetQuest(id, out Quest? quest) &&
                (startsIn == null || quest.FindSequence(0)?.FindStep(0)?.TerritoryId == startsIn && !questFunctions.IsQuestAccepted(id)) &&
                CanDo(quest))
                yield return Describe(quest);
    }

    private Candidate Describe(Quest quest)
    {
        bool accepted = questFunctions.IsQuestAccepted(quest.Id);
        QuestStep? next = quest.FindSequence(accepted ? questFunctions.GetQuestSequence(quest.Id) : (byte)0)?.FindStep(0);
        return new(quest.Id, accepted, next?.TerritoryId ?? 0, !accepted && JobFor(quest) is { } job && job != JobLeveling.CurrentJob, next?.Position);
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
        if (quest.Root.Disabled || SetAsideQuests.Contains(quest.Id, questFunctions.GetQuestSequence(quest.Id)) ||
            !trackRecord.MayTry(quest, DateTime.Now))
            return false;

        bool accepted = questFunctions.IsQuestAccepted(quest.Id);
        // The goal switches to a job that is high enough.
        if (accepted ? questFunctions.IsQuestHidden(quest.Id)
                : !questFunctions.IsReadyToAcceptQuest(quest.Id, ignoreLevel: true) || JobFor(quest) == null)
            return false;

        byte sequence = questFunctions.GetQuestSequence(quest.Id);
        return quest.AllSteps().Where(x => !accepted || x.Sequence.Sequence >= sequence).All(x => CanDo(quest, x.Sequence, x.Step));
    }

    // An accepted quest is done with the job the player is on.
    private bool CanDoLeve(Quest quest) => TrialLeves.Of(quest.Id) is { } id && leveBook.Find(id) is { } leve &&
        !leve.IsTooWeakFor(JobLeveling.LevelOf(JobFor(quest) ?? JobLeveling.CurrentJob));

    private bool CanMeld(Quest quest, QuestSequence sequence, QuestStep step) =>
        MeldQuests.IsStep(quest.Id, step) && MeldQuests.Of(quest.Id) is { } materia &&
        MeldQuests.GearFor(sequence, step) is { ItemId: { } gear } craft &&
        (materiaBag.HasMelded(gear, craft.ItemQuality, materia) ||
         questFunctions.IsQuestComplete(MeldQuests.Unlock) && materiaBag.Pick(gear, materia) != null);

    private bool CanDo(Quest quest, QuestSequence sequence, QuestStep step) => step.InteractionType switch
    {
        EInteractionType.Instruction => TrialLeves.IsStep(quest.Id, step) && CanDoLeve(quest),
        EInteractionType.WaitForManualProgress => CanMeld(quest, sequence, step),
        EInteractionType.Snipe => questFunctions.CanSnipe,
        EInteractionType.Duty => autoDuty.CanRunDuty(step.DutyOptions),
        EInteractionType.SinglePlayerDuty => bossMod.CanRunQuestBattle(quest.Id, step.SinglePlayerDutyOptions),
        _ => true,
    };
}
