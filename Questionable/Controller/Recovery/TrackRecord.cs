// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Which quests and goals worked in the game, and which didn't.
[RegisterSingleton]
internal sealed class TrackRecord
{
    // Problem: what went wrong last, until it works. Route: which version of the quest's route it was.
    internal sealed record Tally(string Name, int Worked, int Failed, DateTime At, string? Problem = null, string? Route = null, bool IsNew = false);

    internal sealed class Notes
    {
        public Dictionary<string, Tally> Quests { get; init; } = [];
        public Dictionary<string, Tally> Goals { get; init; } = [];
    }

    // The comment on every route that was made without having been in the game.
    internal const string NewRoute = "Made from the game's own data";
    internal const int MaxFailures = 2;
    // Whatever was in the way may be gone by then.
    internal static readonly TimeSpan TryAgain = TimeSpan.FromHours(20);
    private const int LinesShown = 80;

    private readonly string? _file;
    private readonly ILogger<TrackRecord> _logger;
    private Notes _notes;

    public TrackRecord(IDalamudPluginInterface pluginInterface, ILogger<TrackRecord> logger)
        : this(Path.Combine(pluginInterface.GetPluginConfigDirectory(), "track-record.json"), logger)
    {
    }

    internal TrackRecord(string? file, ILogger<TrackRecord> logger)
    {
        _file = file;
        _logger = logger;
        _notes = JsonStore.Load<Notes>(file, logger);
    }

    public IReadOnlyDictionary<string, Tally> Quests => _notes.Quests;
    public IReadOnlyDictionary<string, Tally> Goals => _notes.Goals;

    internal static bool IsNewRoute(QuestRoot root) => root.Comment?.StartsWith(NewRoute, StringComparison.Ordinal) == true;

    // A new route that hasn't been through yet.
    public bool IsUntried(Quest quest) => IsNewRoute(quest.Root) && _notes.Quests.GetValueOrDefault(quest.Id.ToString()) is not { Worked: > 0 };

    // A new route that failed gets one more try on another day, and then waits until it has been repaired.
    public bool MayTry(Quest quest, DateTime now) => !IsUntried(quest) ||
        _notes.Quests.GetValueOrDefault(quest.Id.ToString()) is not { Failed: > 0 } tally || MayTry(tally, RouteOf(quest), now);

    internal static bool MayTry(Tally tally, string? route, DateTime now) =>
        tally.Route != route || tally.Failed < MaxFailures && now - tally.At >= TryAgain;

    // Problem: null when it worked.
    public void Note(Quest quest, string? problem, DateTime now)
    {
        bool isNew = IsNewRoute(quest.Root);
        Note(_notes.Quests, quest.Id.ToString(), quest.Info.Name, problem, now, isNew ? RouteOf(quest) : null, isNew);
        Save();
    }

    public void Note(EGoal goal, string? problem, DateTime now)
    {
        Note(_notes.Goals, goal.ToString(), GoalNames.Of(goal), problem, now);
        Save();
    }

    internal static void Note(Dictionary<string, Tally> tallies, string key, string name, string? problem, DateTime now, string? route = null, bool isNew = false)
    {
        Tally before = tallies.GetValueOrDefault(key) is { } old && old.Route == route ? old : new(name, 0, 0, now);
        tallies[key] = problem == null
            ? new(name, before.Worked + 1, before.Failed, now, null, route, isNew)
            : new(name, before.Worked, before.Failed + 1, now, problem, route, isNew);
    }

    public void Clear()
    {
        _notes = new();
        Save();
    }

    // For the problem report, what needs work first.
    public IReadOnlyList<string> Describe()
    {
        List<string> lines = [.. _notes.Goals.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => Line("goal", x.Key, x.Value))];
        lines.AddRange(_notes.Quests.Where(x => x.Value.Problem != null).OrderByDescending(x => x.Value.At).Take(LinesShown).Select(x => Line("quest", x.Key, x.Value)));

        List<string> proven = [.. _notes.Quests.Where(x => x.Value is { IsNew: true, Worked: > 0 }).Select(x => x.Key)];
        // Lines of the report are cut off at some length.
        lines.AddRange(proven.Chunk(50).Select(x => "new routes that worked: " + string.Join(", ", x)));
        if (_notes.Quests.Count > 0)
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"quests that worked: {_notes.Quests.Count(x => x.Value.Worked > 0)}"));
        return lines;
    }

    private static string Line(string kind, string key, Tally tally) => string.Create(CultureInfo.InvariantCulture,
        $"{kind} {key}{(tally.IsNew ? " (new route)" : "")}: {tally.Worked} worked, {tally.Failed} failed{(tally.Problem == null ? "" : $", {tally.At:yyyy-MM-dd HH:mm}: {tally.Problem}")}");

    private string? RouteOf(Quest quest)
    {
        try
        {
            return QuestReporter.Fingerprint(quest.Root);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or NotSupportedException)
        {
            _logger.LogWarning(e, "Couldn't tell the version of the route of {Quest}", quest.Id);
            return null;
        }
    }

    private void Save() => JsonStore.Save(_file, _notes, _logger);
}
