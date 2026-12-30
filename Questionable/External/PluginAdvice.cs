using System.Text.Json;

namespace Questionable.External;

// Settings of other plugins that get a run stuck, read from their files.
[RegisterSingleton]
internal sealed class PluginAdvice(IDalamudPluginInterface pluginInterface, Configuration configuration, ILogger<PluginAdvice> logger)
{
    internal sealed record Advice(string Plugin, string Text);

    internal const string Navigation = Brand.NavigationPlugin;
    internal const string Shopper = KnightshopperIpc.PluginName;
    // Frees itself on the ground, in the air and under water.
    internal static readonly Version GoodNavigation = new(2, 2, 0, 0);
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
        if (VersionOf(Navigation) is { } version)
            found.AddRange(ForNavigation(version, Read(Path.Combine(Navigation, "Navigation", "config.json"))).Select(x => new Advice(Navigation, x)));

        if (VersionOf(Shopper) != null && (ShopperRefused || !MayAsk(Read($"{Shopper}.json"))))
            found.Add(new(Shopper, ShopperRefused ? ShopperText.Shown : _LF("Knightshopper may not let Questionable buy anything yet: {0} isn't on its list of allowed plugins. Add it there, and turn on both switches that allow purchases by other plugins (IPC).", Brand.Name)));

        if (ForShopper(pluginInterface.InstalledPlugins, ShopperRefused, () => Read($"{Brand.ShopPlugin}.json")) is { } shopper)
            found.Add(new(Brand.ShopPlugin, shopper));

        if (IsHeldBack(pluginInterface.InstalledPlugins))
            found.Add(new(Brand.DutyPlugin, _LF("{0} doesn't run anything for Questionable while AutoDuty is installed, even if that is turned off. Uninstall AutoDuty.", Brand.Duty)));

        if (configuration.General.CombatModule == ECombatModule.WrathCombo && WrathComboModule.IsHeldBack(pluginInterface.InstalledPlugins))
            found.Add(new(Brand.CombatPlugin, _LF("{0} doesn't fight for Questionable while the original Wrath Combo is installed, even if that is turned off. Uninstall the original Wrath Combo.", Brand.Combat)));

        HashSet<string> loaded = [.. pluginInterface.InstalledPlugins.Where(x => x.IsLoaded).Select(x => x.InternalName)];
        found.AddRange(PluginRivals.Find(loaded).Select(x => new Advice(x.Plugins[0], x.Text)));
        return _found = found;
    }

    internal static bool IsHeldBack(IEnumerable<IExposedPlugin> plugins)
    {
        IExposedPlugin[] all = [.. plugins];
        return AutoDutyIpc.FindLoaded(all) == null && all.Any(x => x.InternalName == Brand.DutyPlugin && x.IsLoaded);
    }

    // Null: nothing keeps Tireless Shopper from buying, or Knightshopper does it.
    internal static string? ForShopper(IEnumerable<IExposedPlugin> plugins, bool refused, Func<string?> settings)
    {
        IExposedPlugin[] all = [.. plugins];
        if (!all.Any(x => x.InternalName == Brand.ShopPlugin && x.IsLoaded))
            return null;
        if (KnightshopperIpc.IsInstalled(all))
            return all.Any(x => x.InternalName == Shopper && x.IsLoaded)
                ? null
                : _LF("{0} doesn't buy anything for Questionable while the original Knightshopper is installed, even if that is turned off. Uninstall the original Knightshopper.", Brand.Shop);
        if (!Answers(settings()))
            return _LF("{0} doesn't buy anything for Questionable, because the switch to answer in place of the original Knightshopper is off. Turn it on in its settings, under Other plugins.", Brand.Shop);
        return refused ? OwnShopperText.Shown : null;
    }

    // Without a file it still has its defaults.
    internal static bool Answers(string? settings)
    {
        try
        {
            using JsonDocument json = JsonDocument.Parse(settings ?? "{}");
            return json.RootElement.ValueKind != JsonValueKind.Object ||
                   !json.RootElement.TryGetProperty("AnswerForKnightshopper", out JsonElement value) || value.ValueKind != JsonValueKind.False;
        }
        catch (JsonException)
        {
            // It's being written right now.
            return true;
        }
    }

    private static LocalText OwnShopperText =>
        _LE("{0} doesn't let Questionable buy anything. Allow it in {0}'s settings, under Other plugins.", Brand.Shop);

    internal static LocalText ShopperText => Brand.UsesTirelessShopper ? OwnShopperText :
        _LE("Knightshopper doesn't let Questionable buy anything. In Knightshopper's settings, turn on both switches that allow purchases by other plugins (IPC), and add {0} to its list of allowed plugins.", Brand.Name);

    internal static List<string> ForNavigation(Version version, string? settings)
    {
        const string name = Brand.Navigation;
        List<string> found = [];
        if (version < GoodNavigation)
            found.Add(_LF("{0} {1} gets stuck more often. Update it to {2} or newer in the plugin installer.", name, version, GoodNavigation));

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
