// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Text.Json;
using System.Text.Json.Serialization;
using Questionable.Controller.Steps.Movement;

namespace Questionable.Controller.Recovery;

// Which way of travelling worked at spots where the usual one doesn't.
[RegisterSingleton]
internal sealed class TravelMemory
{
    internal const int MaxSpots = 1000;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string? _file;
    private readonly ILogger<TravelMemory> _logger;
    private readonly Dictionary<string, ETravelTry> _spots;

    public TravelMemory(IDalamudPluginInterface pluginInterface, ILogger<TravelMemory> logger)
        : this(Path.Combine(pluginInterface.GetPluginConfigDirectory(), "travel-memory.json"), logger)
    {
    }

    internal TravelMemory(string? file, ILogger<TravelMemory> logger)
    {
        _file = file;
        _logger = logger;
        _spots = Load();
    }

    public int Count => _spots.Count;

    internal static string Key(uint territoryId, Vector3? position, uint? dataId) => position is { } at
        ? string.Create(CultureInfo.InvariantCulture, $"{territoryId}/{dataId ?? 0}/{at.X:0},{at.Y:0},{at.Z:0}")
        : string.Create(CultureInfo.InvariantCulture, $"{territoryId}/{dataId ?? 0}");

    public ETravelTry? Get(string key) => _spots.TryGetValue(key, out ETravelTry way) ? way : null;

    public void Learn(string key, ETravelTry way)
    {
        if (!TravelLadder.WorthLearning(way) || Get(key) == way)
            return;
        if (_spots.Count >= MaxSpots && !_spots.ContainsKey(key))
            _spots.Remove(_spots.Keys.First());
        _spots[key] = way;
        Save();
    }

    public void Forget(string key)
    {
        if (_spots.Remove(key))
            Save();
    }

    public void Clear()
    {
        _spots.Clear();
        Save();
    }

    // Some NPCs are only there in one part of the story, such as the mender in the Waking Sands.
    private static readonly TimeSpan MissingFor = TimeSpan.FromHours(6);
    private readonly Dictionary<uint, DateTime> _missing = [];

    public void NoteMissing(uint dataId, DateTime now) => _missing[dataId] = now + MissingFor;

    public uint[] Present(uint[] dataIds, DateTime now)
    {
        uint[] present = [.. dataIds.Where(x => !_missing.TryGetValue(x, out DateTime until) || now >= until)];
        return present.Length > 0 ? present : dataIds;
    }

    private Dictionary<string, ETravelTry> Load()
    {
        try
        {
            if (_file != null && File.Exists(_file))
                return JsonSerializer.Deserialize<Dictionary<string, ETravelTry>>(File.ReadAllText(_file), Json) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't read the remembered routes, starting over");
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
            File.WriteAllText(_file, JsonSerializer.Serialize(_spots, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't save the remembered routes");
        }
    }
}
