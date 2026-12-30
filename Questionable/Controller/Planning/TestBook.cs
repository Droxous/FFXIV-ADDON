using System.Text.Json;
using Questionable.Windows;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// What came out of trying each kind of goal once on this computer.
[RegisterSingleton]
internal sealed class TestBook
{
    // FromPlan: a normal plan showed it, no test.
    internal sealed record Result(ETestResult Outcome, DateTime At, string Version, string? Note = null, bool FromPlan = false);

    internal sealed class Notes
    {
        public Dictionary<EGoal, Result> Goals { get; init; } = [];
        // Repairs, sales and the like between goals.
        public Dictionary<string, Result> Extras { get; init; } = [];
    }

    private const uint GysahlGreens = 4868;
    private const uint MerlthorGoby = 4869;
    private const uint MapleLumber = 5361;
    private const uint MapleLog = 5380;
    private const uint Sastasha = 4;

    private readonly string? _file;
    private readonly TrackRecord _trackRecord;
    private readonly ILogger<TestBook> _logger;
    private readonly Notes _notes;

    public TestBook(IDalamudPluginInterface pluginInterface, TrackRecord trackRecord, ILogger<TestBook> logger)
        : this(Path.Combine(pluginInterface.GetPluginConfigDirectory(), "tests.json"), trackRecord, logger)
    {
    }

    internal TestBook(string? file, TrackRecord trackRecord, ILogger<TestBook> logger)
    {
        _file = file;
        _trackRecord = trackRecord;
        _logger = logger;
        _notes = JsonStore.Load<Notes>(file, logger);
    }

    public IReadOnlyDictionary<string, Result> Extras => _notes.Extras;

    // Commands can do anything, so nothing tells whether they worked.
    internal static IEnumerable<EGoal> Kinds => Enum.GetValues<EGoal>().Where(x => x != EGoal.Command);

    public Result? Of(EGoal kind) => _notes.Goals.GetValueOrDefault(kind) is { } tested ? tested
        : _trackRecord.Goals.GetValueOrDefault(kind.ToString()) is not { } tally ? null
        : new(tally.Problem == null ? ETestResult.Worked : ETestResult.Failed, tally.At, string.Empty, tally.Problem, FromPlan: true);

    public void Note(EGoal kind, ETestResult outcome, string? note, DateTime now)
    {
        _notes.Goals[kind] = new(outcome, now, WhatsNew.Current, note);
        JsonStore.Save(_file, _notes, _logger);
    }

    public void NoteExtra(string label, string? problem, DateTime now)
    {
        _notes.Extras[label] = new(problem == null ? ETestResult.Worked : ETestResult.Failed, now, WhatsNew.Current, problem);
        JsonStore.Save(_file, _notes, _logger);
    }

    // The player's own goal of that kind, or a small one that a new character can do. Once is enough.
    internal static PlanGoal GoalFor(EGoal kind, IEnumerable<PlanGoal> own, Func<uint, int> countOf)
    {
        PlanGoal goal = own.Where(x => x.Kind == kind).OrderByDescending(x => x.Enabled).FirstOrDefault() is { } theirs
            ? JsonSerializer.Deserialize<PlanGoal>(JsonSerializer.Serialize(theirs))!
            : new() { Kind = kind };
        goal.Enabled = true;
        goal.Count = 1;
        goal.Minutes = kind is EGoal.OceanFishing or EGoal.Tomestones or EGoal.LevelJob or EGoal.Dailies or EGoal.Story ? 90 : 45;
        if (goal.ItemId == 0)
            goal.ItemId = kind switch
            {
                EGoal.Buy => GysahlGreens,
                EGoal.Craft => MapleLumber,
                EGoal.Gather => MapleLog,
                EGoal.Fish => MerlthorGoby,
                _ => 0,
            };
        if (kind == EGoal.Dungeon && goal.DutyId == 0)
            goal.DutyId = Sastasha;
        // Otherwise there may be nothing left to get.
        if (goal.ItemId != 0)
            goal.ItemCount = countOf(goal.ItemId) + 1;
        return goal;
    }

    // For the problem report, what needs work first.
    public IReadOnlyList<string> Describe() =>
    [
        .. _notes.Goals.OrderBy(x => x.Value.Outcome == ETestResult.Worked).ThenBy(x => x.Key).Select(x => Line(x.Key.ToString(), x.Value)),
        .. _notes.Extras.OrderBy(x => x.Value.Outcome == ETestResult.Worked).ThenBy(x => x.Key, StringComparer.Ordinal).Select(x => Line(x.Key, x.Value)),
    ];

    private static string Line(string name, Result result) => string.Create(CultureInfo.InvariantCulture,
        $"test {name}: {result.Outcome}, {result.At:yyyy-MM-dd HH:mm}, v{result.Version}{(result.Note == null ? "" : $": {result.Note}")}");
}
