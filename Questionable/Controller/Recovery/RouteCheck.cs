// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;
using EAutomationType = Questionable.Controller.QuestController.EAutomationType;

namespace Questionable.Controller.Recovery;

// Looks closely at new routes, so a wrong one costs minutes and says where it is wrong.
[RegisterSingleton]
internal sealed class RouteCheck : IDisposable
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);

    private readonly QuestController _questController;
    private readonly TrackRecord _trackRecord;
    private readonly FightMemory _fightMemory;
    private readonly QuestFunctions _questFunctions;
    private readonly QuestRegistry _questRegistry;
    private readonly GameFunctions _gameFunctions;
    private readonly RunLog _runLog;
    private readonly ICondition _condition;
    private readonly SequenceWatch _watch = new();
    private DateTime _nextLook;
    private (ElementId Quest, byte Sequence, string Text)? _seen;

    public RouteCheck(QuestController questController, TrackRecord trackRecord, FightMemory fightMemory, QuestFunctions questFunctions, QuestRegistry questRegistry, GameFunctions gameFunctions,
        RunLog runLog, ICondition condition)
    {
        _questController = questController;
        _trackRecord = trackRecord;
        _fightMemory = fightMemory;
        _questFunctions = questFunctions;
        _questRegistry = questRegistry;
        _gameFunctions = gameFunctions;
        _runLog = runLog;
        _condition = condition;

        _questController.IsUntried = trackRecord.IsUntried;
        _questController.PlaceOf = PlaceOf;
        _questController.QuestCompleted += OnQuestCompleted;
    }

    public void Dispose()
    {
        _questController.QuestCompleted -= OnQuestCompleted;
        _questController.IsUntried = null;
        _questController.PlaceOf = null;
    }

    public void Update()
    {
        DateTime now = DateTime.Now;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        // A quest that goes on after its fight means that the fight was won.
        _fightMemory.Observe(x => _questFunctions.GetQuestProgressInfo(x)?.Sequence, now);
        if (_questController.AutomationType == EAutomationType.Manual || _questController.SimulatedQuest != null ||
            _questController.CurrentQuest is not { } current || !_trackRecord.IsUntried(current.Quest))
        {
            _watch.Reset();
            return;
        }

        ITask? task = _questController.TaskQueue.CurrentTaskExecutor?.CurrentTask;
        if (task is Interact.Task interact)
        {
            if (Look(interact) is { } text)
                _seen = (current.Quest.Id, current.Sequence, text);
            else if (_seen?.Sequence != current.Sequence || _seen?.Quest != current.Quest.Id)
                _seen = null;
        }

        bool paused = _questController.HasExternalOperation || _questController.IsRecovering || _questController.IsWaitingOnPlayer ||
                      _gameFunctions.IsOccupied() || task is WaitAtEnd.WaitDelay or SocietyFate.Task ||
                      _condition.Any(ConditionFlag.InCombat, ConditionFlag.BoundByDuty, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.Unconscious);
        bool finished = current.Step == QuestStepPlanner.CompletedStep;
        if (!_watch.Update((current.Quest.Id, current.Sequence), finished, paused, now))
            return;

        _questController.StopStalled("New route didn't move on", finished
            ? _L("Everything was done, but the quest didn't go on")
            : _LF("The quest didn't go on for {0} min", (int)SequenceWatch.Limit.TotalMinutes));
    }

    // What is wrong with whom the step wants to talk to.
    private unsafe string? Look(Interact.Task task)
    {
        if (_gameFunctions.FindObjectByDataId(task.DataId) is not { } target)
            return _LF("{0} isn't there", task.DataId);
        if (!target.IsTargetable)
            return _LF("{0} can't be used", task.DataId);
        return !task.SkipMarkerCheck && ((GameObject*)target.Address)->NamePlateIconId == 0 ? _LF("{0} has no quest marker", task.DataId) : null;
    }

    private string PlaceOf(QuestController.QuestProgress quest)
    {
        string place = PlaceOf(quest.Sequence, quest.Step, quest.FindStep());
        return _seen is { } seen && seen.Quest == quest.Quest.Id && seen.Sequence == quest.Sequence ? $"{place}, {seen.Text}" : place;
    }

    internal static string PlaceOf(byte sequence, int step, QuestStep? data) => step == QuestStepPlanner.CompletedStep
        ? _LF("sequence {0}, after the last step", sequence)
        : _LF("sequence {0}, step {1}", sequence, step) + (data == null ? "" : $", {data.InteractionType}{(data.DataId is { } id ? $" {id}" : "")}");

    private void OnQuestCompleted(object? sender, QuestCompletedEventArgs e)
    {
        if (!_questRegistry.TryGetQuest(e.QuestId, out Quest? quest))
            return;

        bool untried = _trackRecord.IsUntried(quest);
        _trackRecord.Note(quest, problem: null, DateTime.Now);
        if (untried)
            _runLog.Add(ERunEvent.Done, _LF("The new route of {0} worked", quest.Info.Name));
    }
}
