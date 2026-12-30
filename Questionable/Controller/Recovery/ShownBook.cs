using Questionable.Controller.Steps.Movement;

namespace Questionable.Controller.Recovery;

// What the player showed: ways to places, and whom to use for a step.
[RegisterSingleton]
internal sealed class ShownBook : IDisposable
{
    internal sealed class Notes
    {
        public Dictionary<string, ShownWay> Ways { get; init; } = [];
        public Dictionary<string, ShownStep> Steps { get; init; } = [];
        // For the problem report.
        public List<string> Seen { get; init; } = [];
    }

    internal const int MaxWays = 300;
    internal const int MaxWayFailures = 2;
    private const int MaxSeen = 20;

    private readonly string? _file;
    private readonly QuestRegistry? _questRegistry;
    private readonly ILogger<ShownBook> _logger;
    private readonly Notes _notes;

    public ShownBook(IDalamudPluginInterface pluginInterface, QuestRegistry questRegistry, ILogger<ShownBook> logger)
        : this(Path.Combine(pluginInterface.GetPluginConfigDirectory(), "shown.json"), questRegistry, logger)
    {
    }

    internal ShownBook(string? file, QuestRegistry? questRegistry, ILogger<ShownBook> logger)
    {
        _file = file;
        _questRegistry = questRegistry;
        _logger = logger;
        _notes = JsonStore.Load<Notes>(file, logger);
        if (questRegistry == null)
            return;

        questRegistry.Reloaded += OnReloaded;
        ApplyAll();
    }

    public int Count => _notes.Ways.Count + _notes.Steps.Count;

    public void Dispose()
    {
        if (_questRegistry != null)
            _questRegistry.Reloaded -= OnReloaded;
    }

    // The same as the journey to that step has.
    internal static string? SpotOf(QuestStep step) => step.Position is { } position
        ? TravelMemory.Key(step.TerritoryId, MoveTo.Goal(step, position), Travel.InteractTarget(step))
        : null;

    internal static string KeyOf(ElementId quest, byte sequence, int step) => string.Create(CultureInfo.InvariantCulture, $"{quest}/{sequence}/{step}");

    public ShownWay? WayTo(string spot) => _notes.Ways.GetValueOrDefault(spot);

    public void LearnWay(string spot, IReadOnlyList<ShownPoint> points)
    {
        if (points.Count == 0)
            return;
        if (_notes.Ways.Count >= MaxWays && !_notes.Ways.ContainsKey(spot))
            _notes.Ways.Remove(_notes.Ways.Keys.First());
        _notes.Ways[spot] = new(points);
        Save();
    }

    public void NoteWay(string spot, bool worked)
    {
        if (WayTo(spot) is not { } way || worked && way.Failures == 0)
            return;

        if (worked)
            _notes.Ways[spot] = way with { Failures = 0 };
        else if (way.Failures + 1 >= MaxWayFailures)
            _notes.Ways.Remove(spot);
        else
            _notes.Ways[spot] = way with { Failures = way.Failures + 1 };
        Save();
    }

    public void LearnStep(ElementId quest, byte sequence, int index, QuestStep step, uint dataId, Vector3 position, uint territoryId)
    {
        string key = KeyOf(quest, sequence, index);
        // Shown once more: what the route says is still the same.
        if (_notes.Steps.GetValueOrDefault(key) is { } before)
            before.Undo(step);
        ShownStep shown = new(step.InteractionType, step.DataId, step.Position is { } was ? ShownPoint.From(was) : null, step.TerritoryId,
            dataId, ShownPoint.From(position), territoryId);
        shown.Apply(step);
        _notes.Steps[key] = shown;
        Save();
    }

    // Doing it the shown way failed, so the route counts again.
    public bool ForgetStep(ElementId quest, byte sequence, int index, QuestStep step)
    {
        if (!_notes.Steps.Remove(KeyOf(quest, sequence, index), out ShownStep? shown))
            return false;

        shown.Undo(step);
        Save();
        return true;
    }

    public void NoteSeen(string text)
    {
        _notes.Seen.Add(text);
        if (_notes.Seen.Count > MaxSeen)
            _notes.Seen.RemoveAt(0);
        Save();
    }

    public void Clear()
    {
        foreach ((string key, ShownStep shown) in _notes.Steps)
            if (Find(key) is { } step)
                shown.Undo(step);
        _notes.Ways.Clear();
        _notes.Steps.Clear();
        _notes.Seen.Clear();
        Save();
    }

    public IReadOnlyList<string> Describe() =>
    [
        .. _notes.Seen.Select(x => "shown " + x),
        .. _notes.Ways.Where(x => x.Value.Failures > 0).Select(x => $"shown way to {x.Key} failed {x.Value.Failures} times"),
    ];

    private void OnReloaded(object? sender, EventArgs e) => ApplyAll();

    private void ApplyAll()
    {
        foreach ((string key, ShownStep shown) in _notes.Steps)
            if (Find(key) is { } step && !shown.Apply(step))
                _logger.LogInformation("The route of {Step} is another one now, so what was shown doesn't count", key);
    }

    private QuestStep? Find(string key) =>
        key.Split('/') is [var quest, var sequence, var index] && ElementId.TryFromString(quest, out ElementId? id) &&
        _questRegistry?.TryGetQuest(id, out Quest? found) == true && byte.TryParse(sequence, CultureInfo.InvariantCulture, out byte part) &&
        int.TryParse(index, CultureInfo.InvariantCulture, out int step)
            ? found.FindSequence(part)?.FindStep(step)
            : null;

    private void Save() => JsonStore.Save(_file, _notes, _logger);
}
