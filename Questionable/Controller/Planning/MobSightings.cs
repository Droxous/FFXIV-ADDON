// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Text.Json;
using Dalamud.Game.ClientState.Objects.Types;

namespace Questionable.Controller.Planning;

// Remembers where hunted enemies were seen, because the game's data doesn't say it.
[RegisterSingleton]
internal sealed class MobSightings : IDisposable
{
    internal const int MaxSpots = 5;
    private const float SpotSize = 60;
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan MissingFor = TimeSpan.FromHours(2);

    // Plain numbers, so the file stays readable and small.
    internal sealed record Spot(float X, float Y, float Z)
    {
        internal Vector3 Position => new(X, Y, Z);
    }

    private readonly string? _file;
    private readonly HuntFunctions? _hunt;
    private readonly HuntingLog? _log;
    private readonly IFramework? _framework;
    private readonly IClientState? _clientState;
    private readonly IObjectTable? _objectTable;
    private readonly ILogger<MobSightings> _logger;
    private readonly Dictionary<string, List<Spot>> _spots;
    private readonly Dictionary<string, DateTime> _missing = [];
    private DateTime _nextLook;
    private DateTime _nextSave;
    private bool _changed;

    public MobSightings(IDalamudPluginInterface pluginInterface, HuntFunctions hunt, HuntingLog log, IFramework framework,
        IClientState clientState, IObjectTable objectTable, ILogger<MobSightings> logger)
        : this(Path.Combine(pluginInterface.GetPluginConfigDirectory(), "mob-sightings.json"), logger)
    {
        _hunt = hunt;
        _log = log;
        _framework = framework;
        _clientState = clientState;
        _objectTable = objectTable;
        _framework.Update += Look;
    }

    internal MobSightings(string? file, ILogger<MobSightings> logger)
    {
        _file = file;
        _logger = logger;
        _spots = Load();
    }

    public void Dispose()
    {
        if (_framework != null)
            _framework.Update -= Look;
        Save();
    }

    private static string Key(uint territoryId, uint nameId) => string.Create(CultureInfo.InvariantCulture, $"{territoryId}/{nameId}");

    public IReadOnlyList<Vector3> Get(uint territoryId, uint nameId) =>
        _spots.TryGetValue(Key(territoryId, nameId), out List<Spot>? spots) ? [.. spots.Select(x => x.Position)] : [];

    public void Add(uint territoryId, uint nameId, Vector3 position)
    {
        if (!_spots.TryGetValue(Key(territoryId, nameId), out List<Spot>? spots))
            _spots[Key(territoryId, nameId)] = spots = [];
        if (spots.Count >= MaxSpots || spots.Any(x => Vector3.Distance(x.Position, position) < SpotSize))
            return;

        spots.Add(new(MathF.Round(position.X), MathF.Round(position.Y), MathF.Round(position.Z)));
        _changed = true;
    }

    // Looked for everywhere without finding it.
    public void NoteMissing(uint territoryId, uint nameId) => _missing[Key(territoryId, nameId)] = DateTime.Now + MissingFor;

    public bool IsMissing(uint territoryId, uint nameId) =>
        _missing.TryGetValue(Key(territoryId, nameId), out DateTime until) && DateTime.Now < until;

    private void Look(IFramework framework)
    {
        DateTime now = DateTime.Now;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        if (!_clientState!.IsLoggedIn)
            return;

        foreach (IBattleNpc npc in _objectTable!.OfType<IBattleNpc>())
            if (_hunt!.IsHunted(npc.NameId) || _log!.IsWanted(npc.NameId))
                Add(_clientState.TerritoryType, npc.NameId, npc.Position);

        if (now < _nextSave)
            return;
        _nextSave = now + SaveEvery;
        Save();
    }

    private Dictionary<string, List<Spot>> Load()
    {
        try
        {
            if (_file != null && File.Exists(_file))
                return JsonSerializer.Deserialize<Dictionary<string, List<Spot>>>(File.ReadAllText(_file)) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't read the seen marks, starting over");
        }

        return [];
    }

    internal void Save()
    {
        if (!_changed || _file == null)
            return;

        _changed = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(_spots));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't save the seen marks");
        }
    }
}
