// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Text.Json;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// How far the plan got, so an update, a reload or a crash doesn't start it over.
[RegisterSingleton]
internal sealed class PlanSave
{
    internal sealed record Item(string Goal, int Count, TimeSpan Worked, int Holds, DateTime? NotBefore, bool IsDoneForNow, bool Finished, string? Note);

    // Interrupted: neither the player nor the plan itself ended it. Ran: counts towards the plan's time limit.
    internal sealed record State(ulong Character, DateTime At, TimeSpan Ran, uint StartJob, int StoryLevel, bool Interrupted, IReadOnlyList<Item> Items);

    // Later, what was done says little about what is left to do.
    internal static readonly TimeSpan KeptFor = TimeSpan.FromHours(24);

    private readonly string _file;
    private readonly ILogger<PlanSave> _logger;
    private State? _state;

    public PlanSave(IDalamudPluginInterface pluginInterface, ILogger<PlanSave> logger)
        : this(Path.Combine(pluginInterface.GetPluginConfigDirectory(), "plan-progress.json"), logger)
    {
    }

    internal PlanSave(string file, ILogger<PlanSave> logger)
    {
        _file = file;
        _logger = logger;
        _state = Load();
    }

    public State? For(ulong? character, DateTime now) =>
        _state is { } state && state.Character == character && now - state.At < KeptFor && state.Items.Any(x => !x.Finished) ? state : null;

    public void Write(State state)
    {
        _state = state;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            // A crash while writing must not cost the last good one.
            string next = _file + ".new";
            File.WriteAllText(next, JsonSerializer.Serialize(state));
            File.Move(next, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't save how far the plan got");
        }
    }

    public void Clear()
    {
        _state = null;
        try
        {
            File.Delete(_file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't delete how far the plan got");
        }
    }

    internal static IReadOnlyList<Item> Read(PlanProgress progress) =>
    [
        .. progress.Entries.Select(x => new Item(KeyOf(x.Goal), x.Count, x.Worked, x.Holds, x.NotBefore, x.IsDoneForNow, x.Finished, x.Note)),
    ];

    // Goals that were added or changed since then start from zero.
    internal static void Restore(PlanProgress progress, IEnumerable<Item> items)
    {
        List<Item> left = [.. items];
        foreach (PlanProgress.Entry entry in progress.Entries)
        {
            string key = KeyOf(entry.Goal);
            if (left.Find(x => x.Goal == key) is not { } item)
                continue;

            left.Remove(item);
            entry.Count = item.Count;
            entry.Worked = item.Worked;
            entry.Holds = item.Holds;
            entry.NotBefore = item.NotBefore;
            entry.IsDoneForNow = item.IsDoneForNow;
            entry.Finished = item.Finished;
            entry.Note = item.Note;
        }
    }

    private static string KeyOf(PlanGoal goal) => JsonSerializer.Serialize(goal);

    private State? Load()
    {
        try
        {
            return File.Exists(_file) && JsonSerializer.Deserialize<State>(File.ReadAllText(_file)) is { Items: not null } state ? state : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't read how far the plan got");
            return null;
        }
    }
}
