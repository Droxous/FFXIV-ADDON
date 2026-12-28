// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Text.Json;

namespace Questionable.Controller.Recovery;

// What went wrong while nobody was watching, and what was done about it.
[RegisterSingleton]
internal sealed class RunLog
{
    internal sealed record Entry(DateTime At, ERunEvent Event, string Text, string? Place = null)
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public string Line => string.Create(CultureInfo.InvariantCulture, $"{At:yyyy-MM-dd HH:mm:ss} {Event}: {Text}{(Place == null ? "" : $" ({Place})")}");
    }

    internal const int MaxEntries = 400;

    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private readonly string? _file;
    private readonly TimeProvider _clock;
    private readonly ILogger<RunLog> _logger;
    private readonly List<Entry> _entries;

    public RunLog(IDalamudPluginInterface pluginInterface, ILogger<RunLog> logger)
        : this(Path.Combine(pluginInterface.GetPluginConfigDirectory(), "run-log.json"), logger)
    {
    }

    internal RunLog(string? file, ILogger<RunLog> logger, TimeProvider? clock = null)
    {
        _file = file;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
        _entries = Load();
    }

    public IReadOnlyList<Entry> Entries => _entries;

    // Where the player is, to add to problems.
    internal Func<string?>? Place { get; set; }

    internal static bool IsProblem(ERunEvent kind) =>
        kind is ERunEvent.Problem or ERunEvent.Skipped or ERunEvent.Waiting or ERunEvent.Stopped;

    public void Add(ERunEvent kind, string text)
    {
        string? place = IsProblem(kind) || kind is ERunEvent.Retry or ERunEvent.Rerouted ? Place?.Invoke() : null;
        _entries.Add(new(_clock.GetLocalNow().DateTime, kind, text, place));
        _logger.LogInformation("Run log: {Event}: {Text} ({Place})", kind, text, place);
        if (_entries.Count > MaxEntries)
            _entries.RemoveRange(0, _entries.Count - MaxEntries);
        Save();
    }

    public int ProblemsSince(DateTime at) => _entries.Count(x => x.At >= at && IsProblem(x.Event));

    public bool JustStopped =>
        _entries is [.., { Event: ERunEvent.Stopped or ERunEvent.Done } last] && _clock.GetLocalNow().DateTime - last.At < TimeSpan.FromSeconds(2);

    public void Clear()
    {
        _entries.Clear();
        Save();
    }

    private List<Entry> Load()
    {
        try
        {
            if (_file != null && File.Exists(_file))
                return JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(_file), Json) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't read the run log, starting a new one");
        }

        return [];
    }

    private void Save()
    {
        if (_file == null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(_entries, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't save the run log");
        }
    }
}
