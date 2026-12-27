// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Text.Json;

namespace Questionable.Controller.Recovery;

// Places where the character walked into something that MappingTheRealm's map doesn't have. Its routes lead around them.
[RegisterSingleton]
internal sealed class WallMemory : IDisposable
{
    // A circle on the map.
    internal sealed record Wall(uint TerritoryId, float X, float Z, float Radius, bool InFlight);

    internal const int MaxWalls = 300;
    internal const float FirstRadius = 1.5f;
    // Yalms a route through the circle counts as longer, so one with no other way through still works.
    private const float Penalty = 250;
    // MappingTheRealm keeps 0.6 yalms away from the circle, and the character has to start outside.
    private const float Gap = 1.1f;

    private readonly string? _file;
    private readonly MappingTheRealmIpc? _mappingTheRealm;
    private readonly ILogger<WallMemory> _logger;
    private readonly HashSet<Wall> _walls;
    private readonly Dictionary<Wall, string> _areas = [];

    public WallMemory(IDalamudPluginInterface pluginInterface, MappingTheRealmIpc mappingTheRealm, ILogger<WallMemory> logger)
        : this(Path.Combine(pluginInterface.GetPluginConfigDirectory(), "walls.json"), mappingTheRealm, logger)
    {
    }

    internal WallMemory(string? file, MappingTheRealmIpc? mappingTheRealm, ILogger<WallMemory> logger)
    {
        _file = file;
        _mappingTheRealm = mappingTheRealm;
        _logger = logger;
        _walls = Load();
    }

    public int Count => _walls.Count;

    // Right in front of the character. Small at first, because the right way can be next to it, and larger each time in a row.
    internal static Wall Ahead(uint territoryId, Vector3 position, float rotation, bool inFlight, int hits)
    {
        float radius = FirstRadius * MathF.Pow(2, Math.Clamp(hits, 0, 3));
        (float sin, float cos) = MathF.SinCos(rotation);
        return new(territoryId, MathF.Round(position.X + sin * (radius + Gap), 1), MathF.Round(position.Z + cos * (radius + Gap), 1), radius, inFlight);
    }

    // MappingTheRealm forgets them when it's reloaded.
    public void Tell()
    {
        if (_mappingTheRealm?.IsReady() != true)
        {
            _areas.Clear();
            return;
        }

        foreach (Wall wall in _walls)
            Avoid(wall);
    }

    // Another plugin answers now, and it doesn't know them.
    public void Forget() => _areas.Clear();

    public void Avoid(Wall wall)
    {
        if (_areas.ContainsKey(wall) || _mappingTheRealm?.Avoid(wall.TerritoryId, new(wall.X, wall.Z), wall.Radius, wall.InFlight, Penalty) is not { } id)
            return;

        _areas[wall] = id;
    }

    // Going around it worked, so it's remembered.
    public void Keep(IEnumerable<Wall> walls)
    {
        foreach (Wall wall in walls)
        {
            if (_walls.Count >= MaxWalls && _walls.First() is { } oldest)
            {
                _walls.Remove(oldest);
                Release(oldest);
            }

            _walls.Add(wall);
        }

        Save();
    }

    private void Release(Wall wall)
    {
        if (!_walls.Contains(wall) && _areas.Remove(wall, out string? id))
            _mappingTheRealm?.EndAvoid(id);
    }

    public void Clear()
    {
        Wall[] walls = [.. _areas.Keys];
        _walls.Clear();
        foreach (Wall wall in walls)
            Release(wall);
        Save();
    }

    // MappingTheRealm would keep them, and get them a second time after a reload.
    public void Dispose()
    {
        foreach (string id in _areas.Values)
            _mappingTheRealm?.EndAvoid(id);
        _areas.Clear();
    }

    private HashSet<Wall> Load()
    {
        try
        {
            if (_file != null && File.Exists(_file))
                return [.. (JsonSerializer.Deserialize<List<Wall?>>(File.ReadAllText(_file)) ?? []).OfType<Wall>().Where(x => x.Radius > 0)];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't read the remembered walls, starting over");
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
            File.WriteAllText(_file, JsonSerializer.Serialize(_walls));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't save the remembered walls");
        }
    }
}
