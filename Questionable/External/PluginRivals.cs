namespace Questionable.External;

// Plugins that do the same job and get in each other's way when both are on.
internal static class PluginRivals
{
    internal enum EJob
    {
        // Both answer the same calls, so one of them is asked and the other one acts.
        Calls,
        // Both press the buttons.
        Fights,
    }

    private static readonly (EJob Job, string[] Plugins)[] Groups =
    [
        (EJob.Calls, [Brand.NavigationPlugin, "MappingTheRealm"]),
        (EJob.Calls, [Brand.DutyPlugin, AutoDutyIpc.PluginName]),
        (EJob.Calls, [Brand.BossPlugin, BossModIpc.PluginName, "BossModReborn"]),
        (EJob.Fights, [Brand.CombatPlugin, WrathComboModule.PluginName, "RotationSolver"]),
    ];

    internal sealed record Clash(EJob Job, IReadOnlyList<string> Plugins)
    {
        // Named as they are, so nothing stands in for another one here.
        public string Text => Job == EJob.Calls
            ? _LF("{0} are both on and do the same job, so they get in each other's way. Turn all but one of them off.", string.Join(", ", Plugins))
            : _LF("{0} are both on and both press your buttons in a fight. Turn all but one of them off.", string.Join(", ", Plugins));
    }

    internal static List<Clash> Find(IReadOnlyCollection<string> loaded) =>
    [
        .. Groups.Select(x => new Clash(x.Job, [.. x.Plugins.Where(loaded.Contains)])).Where(x => x.Plugins.Count > 1),
    ];
}
