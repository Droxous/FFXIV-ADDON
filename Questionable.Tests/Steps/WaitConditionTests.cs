using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using NSubstitute;
using Questionable.Controller.Steps;
using Questionable.Controller.Steps.Common;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class WaitConditionTests
{
    private readonly WaitCondition.Executor _executor = new();

    [Fact]
    public void NotInCombat_FightsBackAndEnds()
    {
        ICondition condition = Substitute.For<ICondition>();
        condition[ConditionFlag.InCombat].Returns(true);
        WaitCondition.Task task = WaitCondition.NotInCombat(condition);
        Assert.NotNull(task.Limit);

        Assert.True(_executor.Start(task));
        Assert.True(_executor.ShouldInterruptOnDamage());
        Assert.Equal(ETaskResult.StillRunning, _executor.Update());
    }

    [Fact]
    public void OutOfCombat_IsSkipped() =>
        Assert.False(_executor.Start(WaitCondition.NotInCombat(Substitute.For<ICondition>())));

    [Fact]
    public async Task PassedLimit_GoesOn()
    {
        Assert.True(_executor.Start(new WaitCondition.Task(() => false, "Never") { Limit = TimeSpan.Zero }));
        await Task.Delay(20);
        Assert.Equal(ETaskResult.StillRunning, _executor.Update());
        await Task.Delay(600);
        Assert.Equal(ETaskResult.TaskComplete, _executor.Update());
    }

    [Fact]
    public async Task NoLimit_KeepsWaiting()
    {
        Assert.True(_executor.Start(new WaitCondition.Task(() => false, "Never")));
        _executor.Update();
        await Task.Delay(600);
        Assert.Equal(ETaskResult.StillRunning, _executor.Update());
        Assert.False(_executor.ShouldInterruptOnDamage());
    }
}
