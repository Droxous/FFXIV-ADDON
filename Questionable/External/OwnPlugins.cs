namespace Questionable.External;

// Keeps the texts in line with the plugins that run the duties and fights and do the shopping now.
[RegisterSingleton]
internal sealed class OwnPlugins : IDisposable
{
    private readonly IDalamudPluginInterface _pluginInterface;

    public OwnPlugins(IDalamudPluginInterface pluginInterface)
    {
        _pluginInterface = pluginInterface;
        _pluginInterface.ActivePluginsChanged += Update;
        Refresh();
    }

    public void Dispose() => _pluginInterface.ActivePluginsChanged -= Update;

    private void Update(IActivePluginsChangedEventArgs args) => Refresh();

    private void Refresh()
    {
        IExposedPlugin[] plugins = [.. _pluginInterface.InstalledPlugins];
        Brand.UsesTirelessDuty = AutoDutyIpc.FindLoaded(plugins) == Brand.DutyPlugin;
        Brand.UsesTirelessBoss = BossModIpc.FindLoaded(plugins) == Brand.BossPlugin;
        // These two also before they are installed, because they are the ones to install then.
        Brand.UsesTirelessShopper = KnightshopperIpc.PrefersTirelessShopper(plugins);
        Brand.UsesTirelessCombat = !WrathComboModule.IsInstalled(plugins);
    }
}
