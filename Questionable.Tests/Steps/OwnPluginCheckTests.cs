using Dalamud.Plugin;
using NSubstitute;
using Questionable.External;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class OwnPluginCheckTests
{
    private static IExposedPlugin Plugin(string version, bool isLoaded)
    {
        IExposedPlugin plugin = Substitute.For<IExposedPlugin>();
        plugin.InternalName.Returns("TirelessDuty");
        plugin.IsLoaded.Returns(isLoaded);
        plugin.Version.Returns(Version.Parse(version));
        return plugin;
    }

    private static OwnPluginCheck.EState StateOf(string? newest, params IExposedPlugin[] installed) =>
        OwnPluginCheck.StateOf(new("TirelessDuty", "Tireless Duty", newest == null ? null : Version.Parse(newest)), installed).Kind;

    [Fact]
    public void Versions_DecideOnTheState()
    {
        Assert.Equal(OwnPluginCheck.EState.Missing, StateOf("0.3.0.0"));
        Assert.Equal(OwnPluginCheck.EState.Outdated, StateOf("0.3.0.0", Plugin("0.2.0.0", isLoaded: true)));
        Assert.Equal(OwnPluginCheck.EState.Good, StateOf("0.3.0.0", Plugin("0.3.0.0", isLoaded: true)));
        Assert.Equal(OwnPluginCheck.EState.Good, StateOf(newest: null, Plugin("0.2.0.0", isLoaded: true)));
    }

    [Fact]
    public void LoadedCopy_ComesFirst() =>
        Assert.Equal(OwnPluginCheck.EState.Good, StateOf("0.3.0.0", Plugin("0.2.0.0", isLoaded: false), Plugin("0.3.0.0", isLoaded: true)));

    [Fact]
    public void OffPlugin_IsNamedOff() =>
        Assert.Equal(OwnPluginCheck.EState.Off, StateOf("0.3.0.0", Plugin("0.2.0.0", isLoaded: false)));
}
