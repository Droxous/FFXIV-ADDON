// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Plugin;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Questionable.External;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class PluginAdviceTests
{
    private static int Count(string? settings) => PluginAdvice.ForNavigation(PluginAdvice.GoodNavigation, settings).Count;

    [Fact]
    public void OldNavigation_SaysUpdate()
    {
        Assert.Single(PluginAdvice.ForNavigation(new(2, 0, 0, 4), settings: null));
        Assert.Empty(PluginAdvice.ForNavigation(new(2, 1, 0, 0), settings: null));
    }

    [Fact]
    public void Fork_IsNamedAndChecked()
    {
        const string off = """{"Payload":{"StopOnStuck":true,"RetryOnStuck":false}}""";
        Assert.Empty(PluginAdvice.ForNavigation(new(2, 2, 0, 0), settings: null, fork: true));
        Assert.Single(PluginAdvice.ForNavigation(new(2, 1, 0, 0), settings: null, fork: true));
        string advice = Assert.Single(PluginAdvice.ForNavigation(new(2, 2, 0, 0), off, fork: true));
        Assert.StartsWith("Tireless Navigation", advice, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadedFork_ReadsItsOwnFile()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        try
        {
            string settings = Path.Combine(folder.FullName, "TirelessNavigation", "Navigation");
            Directory.CreateDirectory(settings);
            File.WriteAllText(Path.Combine(settings, "config.json"), """{"Payload":{"StopOnStuck":false}}""");
            IExposedPlugin fork = Substitute.For<IExposedPlugin>();
            fork.InternalName.Returns("TirelessNavigation");
            fork.IsLoaded.Returns(true);
            fork.Version.Returns(PluginAdvice.GoodFork);
            IDalamudPluginInterface plugins = Substitute.For<IDalamudPluginInterface>();
            plugins.InstalledPlugins.Returns([fork]);
            plugins.ConfigFile.Returns(new FileInfo(Path.Combine(folder.FullName, "Tireless.json")));

            PluginAdvice.Advice found = Assert.Single(new PluginAdvice(plugins, NullLogger<PluginAdvice>.Instance).Find());
            Assert.Equal(PluginAdvice.Navigation, found.Plugin);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("""{"Payload":{"MovementStyle":0,"StopOnStuck":true,"RetryOnStuck":true,"AutoLoadNavmesh":true}}""", 0)]
    [InlineData("""{"Payload":{"MovementStyle":2}}""", 1)]
    [InlineData("""{"Payload":{"StopOnStuck":false,"RetryOnStuck":false,"AutoBuildNavmesh":false}}""", 2)]
    [InlineData("""{"Payload":{"MovementStyle":"Direct"}}""", 0)]
    [InlineData("[]", 0)]
    [InlineData("""{"Payl""", 0)]
    [InlineData(null, 0)]
    public void Settings_AreRead(string? settings, int expected) => Assert.Equal(expected, Count(settings));

    [Theory]
    [InlineData("""{"AllowedPlugins":["Tireless"]}""", true)]
    [InlineData("""{"AllowedPlugins":[]}""", false)]
    [InlineData(null, true)]
    public void ShopperList_IsRead(string? settings, bool expected) => Assert.Equal(expected, PluginAdvice.MayAsk(settings));
}
