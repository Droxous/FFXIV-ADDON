using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Questionable.Controller;
using Questionable.External;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class GatherWalkingTests : IDisposable
{
    private readonly ExternalOperationFixture _operations = new();
    private readonly IDalamudPluginInterface _plugins = Substitute.For<IDalamudPluginInterface>();
    private readonly ICommandManager _commands = Substitute.For<ICommandManager>();
    private readonly VnavmeshIpc _vnavmesh;
    private readonly GatherWalking _walking;

    public GatherWalkingTests()
    {
        _vnavmesh = new(_plugins);
        _walking = new(_vnavmesh, _operations.Gathering, _operations.Objects, _commands, _operations.Framework,
            Substitute.For<IChatGui>(), NullLogger<GatherWalking>.Instance);
    }

    [Fact]
    public void PluginThatIsOff_IsTurnedOnOnce()
    {
        IExposedPlugin plugin = Substitute.For<IExposedPlugin>();
        plugin.InternalName.Returns("vnavmesh");
        _plugins.InstalledPlugins.Returns([plugin]);
        Assert.False(_walking.IsReady());
        Assert.False(_walking.IsReady());
        _commands.Received(1).ProcessCommand("/xlenableplugintemp \"vnavmesh\"");
    }

    [Fact]
    public void MissingPlugin_IsNotWaitedFor()
    {
        _plugins.InstalledPlugins.Returns([]);
        Assert.True(_walking.LacksPlugin);
        Assert.True(_walking.IsReady());
        Assert.Null(_walking.MapProgress);
        _commands.DidNotReceiveWithAnyArgs().ProcessCommand(default!);
    }

    public void Dispose()
    {
        _walking.Dispose();
        _vnavmesh.Dispose();
        _operations.Dispose();
    }
}
