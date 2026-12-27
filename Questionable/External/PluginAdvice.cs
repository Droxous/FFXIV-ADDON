// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Text.Json;
using Questionable.Windows.ConfigComponents;

namespace Questionable.External;

// Settings of other plugins that get a run stuck, read from their files.
[RegisterSingleton]
internal sealed class PluginAdvice(IDalamudPluginInterface pluginInterface, ILogger<PluginAdvice> logger)
{
    internal sealed record Advice(string Plugin, string Text);

    internal const string Navigation = "MappingTheRealm";
    internal const string Shopper = "Knightshopper";
    // Keeps farther away from corners and tries a second way around when it's caught on one.
    internal static readonly Version GoodNavigation = new(2, 0, 0, 5);
    // Also frees itself in the air and under water.
    internal static readonly Version GoodFork = new(2, 2, 0, 0);
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(5);

    private DateTime _nextCheck;
    private IReadOnlyList<Advice> _found = [];

    // It said no to a purchase since the plugin was loaded.
    internal bool ShopperRefused { get; set; }

    public IReadOnlyList<Advice> Find()
    {
        DateTime now = DateTime.Now;
        if (now < _nextCheck)
            return _found;

        _nextCheck = now + CheckEvery;
        List<Advice> found = [];
        foreach (string navigation in (string[])[Navigation, PluginConfigComponent.NavigationFork])
        {
            if (VersionOf(navigation) is { } version)
                found.AddRange(ForNavigation(version, Read(Path.Combine(navigation, "Navigation", "config.json")),
                    navigation != Navigation).Select(x => new Advice(Navigation, x)));
        }

        if (VersionOf(Shopper) != null && (ShopperRefused || !MayAsk(Read($"{Shopper}.json"))))
            found.Add(new(Shopper, ShopperRefused ? ShopperText.Shown : _LF("Knightshopper may not let Questionable buy anything yet: {0} isn't on its list of allowed plugins. Add it there, and turn on both switches that allow purchases by other plugins (IPC).", Brand.Name)));
        return _found = found;
    }

    internal static LocalText ShopperText =>
        _LE("Knightshopper doesn't let Questionable buy anything. In Knightshopper's settings, turn on both switches that allow purchases by other plugins (IPC), and add {0} to its list of allowed plugins.", Brand.Name);

    internal static List<string> ForNavigation(Version version, string? settings, bool fork = false)
    {
        string name = fork ? "Tireless Navigation" : "MappingTheRealm";
        Version good = fork ? GoodFork : GoodNavigation;
        List<string> found = [];
        if (version < good)
            found.Add(_LF("{0} {1} gets stuck more often. Update it to {2} or newer in the plugin installer.", name, version, good));

        JsonElement payload = default;
        try
        {
            if (settings != null)
            {
                using JsonDocument json = JsonDocument.Parse(settings);
                if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("Payload", out JsonElement element))
                    payload = element.Clone();
            }
        }
        catch (JsonException)
        {
            // It's being written right now, or has another format.
        }

        if (payload.ValueKind != JsonValueKind.Object)
            return found;

        if (payload.TryGetProperty("MovementStyle", out JsonElement style) && style.ValueKind == JsonValueKind.Number && style.TryGetInt32(out int number) && number > 0)
            found.Add(_LF("{0}'s movement style rounds off corners. Set it to Direct, or your character gets caught on them more often.", name));
        if (IsOff("StopOnStuck") || IsOff("RetryOnStuck"))
            found.Add(_LF("{0}'s own help against getting stuck is off. Turn on 'Stop when stuck' and 'Reroute when stuck' in its movement settings.", name));
        if (IsOff("AutoLoadNavmesh") || IsOff("AutoBuildNavmesh"))
            found.Add(_LF("{0} doesn't load or build zone maps by itself, so runs stop in zones without one. Turn on both 'Automatically' switches for zone data in its settings.", name));
        return found;

        bool IsOff(string name) => payload.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.False;
    }

    // Its list holds the names of the plugins. Without a file nothing can be told.
    internal static bool MayAsk(string? settings) => settings?.Contains(Brand.Name, StringComparison.OrdinalIgnoreCase) != false;

    private Version? VersionOf(string plugin) =>
        pluginInterface.InstalledPlugins.FirstOrDefault(x => x.InternalName == plugin && x.IsLoaded)?.Version;

    private string? Read(string file)
    {
        try
        {
            string path = Path.Combine(pluginInterface.ConfigFile.DirectoryName ?? "", file);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(e, "Couldn't read {File}", file);
            return null;
        }
    }
}
