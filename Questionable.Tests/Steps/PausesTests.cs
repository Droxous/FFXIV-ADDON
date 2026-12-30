using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using NSubstitute;
using Questionable.Controller.Recovery;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class PausesTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Local);
    private static readonly TimeSpan Full = TimeSpan.FromSeconds(1);
    private readonly ICondition _condition = Substitute.For<ICondition>();
    private readonly Configuration _configuration = new();
    private readonly Pauses _pauses;

    public PausesTests() => _pauses = new(_configuration, _condition);

    private void Answer(double seconds, int times = Pauses.Needed)
    {
        for (int i = 0; i < times; i++)
            _pauses.Note(TimeSpan.FromSeconds(seconds));
    }

    [Fact]
    public void FewAnswers_KeepFullPause()
    {
        Answer(0.1, Pauses.Needed - 1);
        Assert.Equal(Full, _pauses.Shorten(Full, Now));
    }

    [Theory]
    [InlineData(0.02, 0.3)]
    [InlineData(0.2, 0.6)]
    [InlineData(0.5, 1)]
    public void Pause_FollowsSlowestAnswer(double answer, double expected)
    {
        Answer(0.02);
        Answer(answer, 1);
        Assert.Equal(expected, _pauses.Shorten(Full, Now).TotalSeconds, 0.001);
    }

    [Fact]
    public void Trouble_BringsFullPausesBack()
    {
        Answer(0.1);
        _pauses.NoteTrouble(Now);
        Assert.Equal(Full, _pauses.Shorten(Full, Now.AddMinutes(9)));
        Assert.True(_pauses.Shorten(Full, Now.AddMinutes(11)) < Full);
    }

    [Fact]
    public void Fight_KeepsFullPauseForAWhile()
    {
        Answer(0.1);
        _condition[ConditionFlag.InCombat].Returns(true);
        Assert.Equal(Full, _pauses.Shorten(Full, Now));
        _condition[ConditionFlag.InCombat].Returns(false);
        Assert.Equal(Full, _pauses.Shorten(Full, Now.AddSeconds(3)));
        Assert.True(_pauses.Shorten(Full, Now.AddSeconds(6)) < Full);
    }

    [Fact]
    public void TurnedOff_KeepsFullPause()
    {
        Answer(0.1);
        _configuration.Recovery.ShortPauses = false;
        Assert.Equal(Full, _pauses.Shorten(Full, Now));
    }
}
