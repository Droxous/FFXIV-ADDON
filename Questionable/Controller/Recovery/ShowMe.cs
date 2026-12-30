using Questionable.Controller.Planning;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace Questionable.Controller.Recovery;

// When a step fails, the player does it once, and it is done that way from then on.
[RegisterSingleton]
internal sealed class ShowMe : IDisposable
{
    internal sealed record Place(Quest Quest, byte Sequence, int Index, QuestStep Step, string? Problem);

    internal sealed record Use(uint DataId, Vector3 Position, uint TerritoryId, IReadOnlyList<ShownPoint> Way);

    private readonly record struct Progress(bool Accepted, bool Complete, byte Sequence, string Work);

    internal static readonly TimeSpan Limit = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.1);

    private readonly QuestController _questController;
    private readonly RunKeeper _runKeeper;
    private readonly Planner _planner;
    private readonly QuestFunctions _questFunctions;
    private readonly ShownBook _book;
    private readonly RunLog _runLog;
    private readonly Configuration _configuration;
    private readonly ITargetManager _targetManager;
    private readonly IObjectTable _objectTable;
    private readonly IClientState _clientState;
    private readonly ICondition _condition;
    private readonly IChatGui _chatGui;
    private readonly ILogger<ShowMe> _logger;

    private Place? _failed;
    private Place? _place;
    // A step that is up to the player anyway, watched without asking.
    private bool _quiet;
    private Progress _before;
    private WayNotes _way = new();
    private readonly List<Use> _uses = [];
    private bool _talking;
    private DateTime _since;
    private DateTime _nextLook;

    public ShowMe(QuestController questController, RunKeeper runKeeper, Planner planner, QuestFunctions questFunctions, ShownBook book, RunLog runLog,
        Configuration configuration, ITargetManager targetManager, IObjectTable objectTable, IClientState clientState, ICondition condition, IChatGui chatGui,
        ILogger<ShowMe> logger)
    {
        _questController = questController;
        _runKeeper = runKeeper;
        _planner = planner;
        _questFunctions = questFunctions;
        _book = book;
        _runLog = runLog;
        _configuration = configuration;
        _targetManager = targetManager;
        _objectTable = objectTable;
        _clientState = clientState;
        _condition = condition;
        _chatGui = chatGui;
        _logger = logger;
        _runKeeper.StepFailed = OnFailed;
    }

    public void Dispose() => _runKeeper.StepFailed = null;

    // The last step that failed, as long as the quest is still there.
    public Place? Offer => _place == null && !_questController.IsRunning && _failed is { } failed && Look(failed.Quest) is { Complete: false } now &&
        now.Sequence == failed.Sequence ? failed : null;

    public string? Status => _place is { } place && !_quiet ? _LF("Watching how you do this step of '{0}'", place.Quest.Info.Name) : null;

    private void OnFailed(Quest quest, RunStop stop)
    {
        if (quest.FindSequence(stop.Sequence) is not { Steps.Count: > 0 } sequence)
            return;

        // After the last step, that one is what didn't work.
        int index = Math.Clamp(stop.Step, 0, sequence.Steps.Count - 1);
        QuestStep step = sequence.Steps[index];
        if (_book.ForgetStep(quest.Id, stop.Sequence, index, step))
            _logger.LogInformation("Step {Index} of {Quest} failed the way it was shown, going by its route again", index, quest.Id);
        _failed = new(quest, stop.Sequence, index, step, stop.Detail ?? stop.Reason);
    }

    public void Begin()
    {
        if (Offer is not { } failed)
            return;

        // Nothing may start while the player does it.
        _planner.Cancel();
        _runKeeper.Cancel();
        Watch(failed, quiet: false);
    }

    public void Cancel() => _place = null;

    private void Watch(Place place, bool quiet)
    {
        _place = place;
        _quiet = quiet;
        _before = Look(place.Quest);
        _way = new();
        _uses.Clear();
        _talking = false;
        _since = DateTime.Now;
    }

    public void Update()
    {
        DateTime now = DateTime.Now;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        if (_place == null && _configuration.Recovery.Enabled && _questController.IsWaitingOnPlayer && _questController.SimulatedQuest == null &&
            _questController.CurrentQuest is { } current && current.FindStep() is { } step && ShownStep.IsManual(step.InteractionType))
            Watch(new(current.Quest, current.Sequence, current.Step, step, null), quiet: true);
        if (_place is not { } place)
            return;

        if (!_clientState.IsLoggedIn || now - _since > Limit)
        {
            Cancel();
            return;
        }

        if (_objectTable[0] is { } player && !_condition.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51))
            Note(player);
        Progress progress = Look(place.Quest);
        if (IsDone(progress, place))
            Learn(place);
        else if (_quiet ? !_questController.IsWaitingOnPlayer : _questController.IsRunning)
            Cancel();
    }

    private void Note(IGameObject player)
    {
        _way.Add(_clientState.TerritoryType, player.Position, _condition.Any(ConditionFlag.InFlight, ConditionFlag.Diving),
            _condition.Any(ConditionFlag.Jumping, ConditionFlag.Jumping61));
        bool talking = _condition.Any(ConditionFlag.OccupiedInEvent, ConditionFlag.OccupiedInQuestEvent);
        if (talking && !_talking && _targetManager.Target is { ObjectKind: ObjectKind.EventNpc or ObjectKind.EventObj, BaseId: > 0 } target)
            _uses.Add(new(target.BaseId, target.Position, _clientState.TerritoryType, _way.Copy()));
        _talking = talking;
    }

    private Progress Look(Quest quest) => new(_questFunctions.IsQuestAccepted(quest.Id), _questFunctions.IsQuestComplete(quest.Id),
        _questFunctions.GetQuestSequence(quest.Id), _questFunctions.GetQuestProgressInfo(quest.Id)?.ToString() ?? "");

    private bool IsDone(Progress now, Place place) =>
        now.Sequence != _before.Sequence || now.Complete != _before.Complete || now.Accepted != _before.Accepted ||
        // Another part of the same task moves this on as well.
        now.Work != _before.Work && _uses.Count > 0 && !_talking && !BelongsElsewhere(place, _uses[^1].DataId);

    private static bool BelongsElsewhere(Place place, uint dataId) =>
        BelongsElsewhere(place.Quest.FindSequence(place.Sequence)?.Steps ?? [], place.Step, dataId);

    internal static bool BelongsElsewhere(IEnumerable<QuestStep> steps, QuestStep step, uint dataId) =>
        steps.Any(x => x != step && x.DataId == dataId);

    // Whom the step should use instead. Null: it was right, or nobody can tell.
    internal static Use? FindOther(IReadOnlyList<QuestStep> steps, QuestStep step, IReadOnlyList<Use> uses)
    {
        if (uses.Count == 0 || !ShownStep.CanCorrect(step.InteractionType) || uses.Any(x => x.DataId == step.DataId) ||
            BelongsElsewhere(steps, step, uses[^1].DataId))
            return null;

        // Several of them in a row are more than one step can do.
        return ShownStep.IsManual(step.InteractionType) && uses.Select(x => x.DataId).Distinct().Count() > 1 ? null : uses[^1];
    }

    private void Learn(Place place)
    {
        _place = null;
        QuestStep step = place.Step;
        List<string> learned = [];
        string before = $"{step.InteractionType} {step.DataId}";
        Use? other = FindOther(place.Quest.FindSequence(place.Sequence)?.Steps ?? [], step, _uses);
        if (other != null)
        {
            _book.LearnStep(place.Quest.Id, place.Sequence, place.Index, step, other.DataId, other.Position, other.TerritoryId);
            learned.Add(_L("whom to talk to"));
        }

        Use? used = other ?? _uses.FindLast(x => x.DataId == step.DataId);
        (uint zone, IReadOnlyList<ShownPoint> way) = used != null ? (used.TerritoryId, used.Way) : (_way.TerritoryId, _way.Copy());
        if (!_quiet && ShownBook.SpotOf(step) is { } spot && zone == step.TerritoryId && way.Count > 0 &&
            Vector3.Distance(way[^1].At, step.Position!.Value) <= ShownWay.CloseRange)
        {
            _book.LearnWay(spot, way);
            learned.Add(_L("the way there"));
        }

        if (learned.Count == 0 && _quiet)
            return;

        _book.NoteSeen(string.Create(CultureInfo.InvariantCulture,
            $"{place.Quest.Id} sequence {place.Sequence} step {place.Index} ({before}): used {(_uses.Count == 0 ? "nothing" : string.Join(", ", _uses.TakeLast(3).Select(x => $"{x.DataId} at T{x.TerritoryId} <{x.Position.X:0.##}, {x.Position.Y:0.##}, {x.Position.Z:0.##}>")))}, {way.Count} points in T{zone}{(way.Count == 0 ? "" : $" from <{way[0].X:0.#}, {way[0].Y:0.#}, {way[0].Z:0.#}> to <{way[^1].X:0.#}, {way[^1].Y:0.#}, {way[^1].Z:0.#}>")}, {way.Count(x => x.Jump)} jumps, before: {place.Problem ?? "up to the player"}"));
        _failed = null;
        SetAsideQuests.Remove(place.Quest.Id);
        string text = learned.Count == 0
            ? _LF("The quest '{0}' went on, but it isn't clear what was different. What you did is in the problem report.", place.Quest.Info.Name)
            : _LF("Learned from you for '{0}': {1}.", place.Quest.Info.Name, string.Join(", ", learned));
        _runLog.Add(ERunEvent.Done, text);
        _chatGui.Print(_quiet ? text : text + " " + _L("Press Start to go on."), CommandHandler.MessageTag, CommandHandler.TagColor);
    }
}
