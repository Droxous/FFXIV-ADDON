using Dalamud.Plugin;
using NSubstitute;
using Questionable.Controller;
using Questionable.External;
using Questionable.Windows.ConfigComponents;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class PluginSelectionTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void LoadedDevelopmentCopy_BeatsDisabled(bool developmentCopyFirst, bool requireLoaded)
    {
        var disabledPlugin = CreatePlugin("BossMod", isLoaded: false);
        var developmentPlugin = CreatePlugin("BossMod", isLoaded: true);
        IExposedPlugin[] plugins = developmentCopyFirst
            ? [developmentPlugin, disabledPlugin]
            : [disabledPlugin, developmentPlugin];

        Assert.Same(developmentPlugin, PluginConfigComponent.FindInstalledPlugin(plugins, "BossMod", requireLoaded));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LoadedDevelopmentCopyOnly_IsSelected(bool requireLoaded)
    {
        var developmentPlugin = CreatePlugin("BossMod", isLoaded: true);

        Assert.Same(developmentPlugin,
            PluginConfigComponent.FindInstalledPlugin([developmentPlugin], "BossMod", requireLoaded));
    }

    [Fact]
    public void Navigation_IsTirelessNavigation()
    {
        var original = CreatePlugin("MappingTheRealm", isLoaded: true);
        var navigation = CreatePlugin("TirelessNavigation", isLoaded: true);
        Configuration configuration = new();

        Assert.True(NavigationSwap.HasNavigation([original, navigation], configuration));
        Assert.False(NavigationSwap.HasNavigation([original], configuration));
        Assert.False(NavigationSwap.HasNavigation([CreatePlugin("TirelessNavigation", isLoaded: false)], configuration));
        // It fishes with the original and gives back afterwards.
        configuration.NavigationSwappedIn = Environment.ProcessId;
        Assert.True(NavigationSwap.HasNavigation([original], configuration));
    }

    [Theory]
    [InlineData(null, null, null, false)]
    [InlineData(null, true, "TirelessBoss", true)]
    [InlineData(false, true, "TirelessBoss", true)]
    [InlineData(null, false, null, true)]
    [InlineData(false, false, null, false)]
    [InlineData(true, null, "BossMod", false)]
    [InlineData(true, false, "BossMod", false)]
    [InlineData(true, true, "BossMod", false)]
    public void TirelessBoss_StandsInForBossMod(bool? bossMod, bool? tirelessBoss, string? loaded, bool shown)
    {
        List<IExposedPlugin> plugins = [CreatePlugin("BossModReborn", isLoaded: true)];
        if (tirelessBoss is { } boss)
            plugins.Add(CreatePlugin("TirelessBoss", boss));
        if (bossMod is { } original)
            plugins.Add(CreatePlugin("BossMod", original));

        Assert.Equal(loaded, BossModIpc.FindLoaded(plugins));
        Assert.Equal(shown, PluginConfigComponent.HasTirelessBoss(plugins));
    }

    [Theory]
    [InlineData(null, null, null, false)]
    [InlineData(null, true, "TirelessDuty", true)]
    [InlineData(null, false, null, true)]
    [InlineData(false, true, "TirelessDuty", true)]
    [InlineData(false, false, null, false)]
    [InlineData(true, null, "AutoDuty", false)]
    [InlineData(true, true, "AutoDuty", false)]
    public void TirelessDuty_StandsInForAutoDuty(bool? autoDuty, bool? tirelessDuty, string? loaded, bool shown)
    {
        List<IExposedPlugin> plugins = [];
        if (tirelessDuty is { } duty)
            plugins.Add(CreatePlugin("TirelessDuty", duty));
        if (autoDuty is { } original)
            plugins.Add(CreatePlugin("AutoDuty", original));

        Assert.Equal(loaded, AutoDutyIpc.FindLoaded(plugins));
        Assert.Equal(shown, PluginConfigComponent.HasTirelessDuty(plugins));
        Assert.Equal(loaded == "TirelessDuty", PluginAdvice.IsHeldBack(plugins, () => """{"AnswerForAutoDuty": false}"""));
        Assert.False(PluginAdvice.IsHeldBack(plugins, () => null));
    }

    [Theory]
    [InlineData(null, true, true, true)]
    [InlineData(null, false, false, true)]
    [InlineData(false, true, true, true)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, false, false)]
    public void TirelessShopper_StandsIn(bool? knightshopper, bool tirelessShopper, bool expected, bool shown)
    {
        List<IExposedPlugin> plugins = [CreatePlugin("TirelessShopper", tirelessShopper)];
        if (knightshopper is { } original)
            plugins.Add(CreatePlugin("Knightshopper", original));

        Assert.Equal(expected, KnightshopperIpc.IsTirelessShopper(plugins));
        Assert.Equal(shown, KnightshopperIpc.PrefersTirelessShopper(plugins));
    }

    [Theory]
    [InlineData(null, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void TirelessCombat_WaitsForUninstall(bool? wrathCombo, bool tirelessCombat, bool expected)
    {
        List<IExposedPlugin> plugins = [CreatePlugin("TirelessCombat", tirelessCombat)];
        if (wrathCombo is { } original)
            plugins.Add(CreatePlugin("WrathCombo", original));

        Assert.Equal(expected, WrathComboModule.IsHeldBack(plugins));
        Assert.Equal(wrathCombo != null, WrathComboModule.IsInstalled(plugins));
    }

    [Theory]
    [InlineData(null, "{}", false, false)]
    [InlineData(null, null, true, true)]
    [InlineData(null, "{\"AnswerForKnightshopper\": false}", false, true)]
    [InlineData(null, "{\"Answer", false, false)]
    [InlineData(false, null, false, false)]
    [InlineData(true, null, true, false)]
    public void ShopperAdvice_TellsWhatStopsIt(bool? knightshopper, string? settings, bool refused, bool expected)
    {
        List<IExposedPlugin> plugins = [CreatePlugin("TirelessShopper", isLoaded: true)];
        if (knightshopper is { } original)
            plugins.Add(CreatePlugin("Knightshopper", original));

        Assert.Equal(expected, PluginAdvice.ForShopper(plugins, refused, () => settings) != null);
        Assert.Null(PluginAdvice.ForShopper(plugins[1..], refused, () => settings));
    }

    [Fact]
    public void DisabledCopyOnly_IsSelectedForStatus()
    {
        var disabledPlugin = CreatePlugin("BossMod", isLoaded: false);

        Assert.Same(disabledPlugin,
            PluginConfigComponent.FindInstalledPlugin([disabledPlugin], "BossMod", requireLoaded: false));
    }

    [Fact]
    public void DisabledCopyOnly_SkippedIfLoadedNeeded()
    {
        var disabledPlugin = CreatePlugin("BossMod", isLoaded: false);

        Assert.Null(PluginConfigComponent.FindInstalledPlugin([disabledPlugin], "BossMod", requireLoaded: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingPlugin_ReturnsNull(bool requireLoaded)
    {
        Assert.Null(PluginConfigComponent.FindInstalledPlugin([], "BossMod", requireLoaded));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnrelatedLoadedPlugin_IsNotSelected(bool requireLoaded)
    {
        var unrelatedPlugin = CreatePlugin("vnavmesh", isLoaded: true);

        Assert.Null(PluginConfigComponent.FindInstalledPlugin([unrelatedPlugin], "BossMod", requireLoaded));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnrelatedLoaded_KeepsDisabledMatch(bool requireLoaded)
    {
        var unrelatedPlugin = CreatePlugin("vnavmesh", isLoaded: true);
        var disabledPlugin = CreatePlugin("BossMod", isLoaded: false);

        Assert.Same(requireLoaded ? null : disabledPlugin,
            PluginConfigComponent.FindInstalledPlugin([unrelatedPlugin, disabledPlugin], "BossMod", requireLoaded));
    }

    private static IExposedPlugin CreatePlugin(string internalName, bool isLoaded)
    {
        var plugin = Substitute.For<IExposedPlugin>();
        plugin.InternalName.Returns(internalName);
        plugin.IsLoaded.Returns(isLoaded);
        return plugin;
    }
}
