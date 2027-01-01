using Questionable.Controller.Recovery;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class FailedDutiesTests
{
    private static readonly DateTime Now = new(2026, 12, 30, 22, 0, 0, DateTimeKind.Local);
    private readonly FailedDuties _duties = new();

    [Fact]
    public void FailedDungeon_IsLeftOutForAWhile()
    {
        TimeSpan rest = _duties.Failed(5, Now);
        Assert.True(_duties.Rests(5, Now));
        Assert.False(_duties.Rests(6, Now));
        Assert.False(_duties.Rests(5, Now + rest));
    }

    [Fact]
    public void NextFailure_RestsLonger()
    {
        Assert.Equal(FailedDuties.FirstRest, _duties.Failed(5, Now));
        Assert.Equal(FailedDuties.FirstRest * 2, _duties.Failed(5, Now));
        for (int i = 0; i < 10; i++)
            _duties.Failed(5, Now);
        Assert.Equal(FailedDuties.LongestRest, _duties.Failed(5, Now));
    }

    [Fact]
    public void NeverEntered_RestsShorter()
    {
        Assert.Equal(FailedDuties.ShortRest, _duties.Failed(5, Now, entered: false));
        Assert.Equal(FailedDuties.ShortRest * 2, _duties.Failed(5, Now, entered: false));
        for (int i = 0; i < 5; i++)
            _duties.Failed(5, Now, entered: false);
        Assert.Equal(FailedDuties.FirstRest, _duties.Failed(5, Now, entered: false));
        Assert.Equal(FailedDuties.FirstRest * 2, _duties.Failed(5, Now));
    }

    [Fact]
    public void FailedInside_RestsInFull()
    {
        _duties.Failed(5, Now, entered: false);
        Assert.Equal(FailedDuties.FirstRest, _duties.Failed(5, Now));
    }

    [Fact]
    public void NewPlan_ForgetsFailures()
    {
        _duties.Failed(5, Now);
        Assert.Equal(Now, _duties.FailedAt(5));
        Assert.Equal(Now + FailedDuties.FirstRest, _duties.RestsUntil(5));
        _duties.Clear();
        Assert.False(_duties.Rests(5, Now));
        Assert.Null(_duties.FailedAt(5));
    }

    [Fact]
    public void FinishedRun_ForgetsFailures()
    {
        _duties.Failed(5, Now);
        _duties.Worked(5);
        Assert.False(_duties.Rests(5, Now));
        Assert.Equal(FailedDuties.FirstRest, _duties.Failed(5, Now));
    }
}
