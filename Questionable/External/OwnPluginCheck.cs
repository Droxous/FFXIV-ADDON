namespace Questionable.External;

// How the plugins that belong to Tireless are doing, for the settings and for the problem report.
[RegisterSingleton]
internal sealed class OwnPluginCheck(OwnPluginList list, PluginAdvice advice, IDalamudPluginInterface pluginInterface, ILogger<OwnPluginCheck> logger)
{
    private const int LinesEach = 6;

    internal enum EState
    {
        Missing,
        Off,
        Outdated,
        Good,
    }

    internal sealed record State(OwnPluginList.Entry Plugin, Version? Installed, EState Kind);

    public IReadOnlyList<State> Find()
    {
        list.Refresh();
        IExposedPlugin[] installed = [.. pluginInterface.InstalledPlugins];
        return [.. list.Entries.Select(x => StateOf(x, installed))];
    }

    public void LookAgain() => list.Refresh(now: true);

    public bool KnowsNewest => list.IsRead;

    // One that is on counts, whatever else is installed under that name.
    internal static State StateOf(OwnPluginList.Entry entry, IEnumerable<IExposedPlugin> installed)
    {
        IExposedPlugin? plugin = installed.Where(x => x.InternalName == entry.InternalName).OrderByDescending(x => x.IsLoaded).FirstOrDefault();
        return new(entry, plugin?.Version, plugin == null ? EState.Missing
            : !plugin.IsLoaded ? EState.Off
            : plugin.Version < entry.Newest ? EState.Outdated
            : EState.Good);
    }

    // In English, as the rest of the report. The last problems come from the log of all plugins.
    public List<string> Describe()
    {
        IReadOnlyList<State> states = Find();
        List<string> lines =
        [
            .. states.Where(x => x.Kind != EState.Missing).Select(x => $"- {x.Plugin.Name} {x.Installed}{x.Kind switch
            {
                EState.Off => ", installed but off",
                EState.Outdated => $", {x.Plugin.Newest} is out",
                _ => "",
            }}"),
            .. advice.Find().Select(x => $"Advice for {x.Plugin}: {x.Text}"),
        ];
        // Its own lines are further down.
        string[] others = [.. states.Where(x => x.Kind != EState.Missing && x.Plugin.InternalName != Brand.Name).Select(x => x.Plugin.InternalName)];
        lines.AddRange(ReadLog(others));
        return lines;
    }

    private List<string> ReadLog(string[] plugins)
    {
        try
        {
            return DalamudLog.FindFolder(pluginInterface.ConfigDirectory.Parent?.Parent?.FullName, File.Exists) is { } folder
                ? DalamudLog.ReadProblems(Path.Combine(folder, "dalamud.log"), plugins, LinesEach)
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(e, "Couldn't read dalamud.log");
            return [];
        }
    }
}
