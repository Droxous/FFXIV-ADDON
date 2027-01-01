using System.Numerics;
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class BusyWatchTests
{
    private static readonly DateTime Now = new(2026, 12, 30, 22, 0, 0, DateTimeKind.Local);
    private readonly BusyWatch _busy = new();

    [Fact]
    public void Reason_IsToldOnce()
    {
        Assert.False(_busy.Update("AutoDuty", default, Now));
        Assert.True(_busy.Update("AutoDuty", default, Now + BusyWatch.TellAfter));
        Assert.False(_busy.Update("AutoDuty", default, Now + BusyWatch.TellAfter * 2));
    }

    [Fact]
    public void LongWait_LetsOthersGoOn()
    {
        _busy.Update("AutoDuty", default, Now);
        Assert.False(_busy.IsPast);
        _busy.Update("AutoDuty", default, Now + BusyWatch.Limit);
        Assert.True(_busy.IsPast);

        // Other work moves the character around.
        _busy.Update("AutoDuty", new Vector3(100, 0, 0), Now + BusyWatch.Limit * 2);
        _busy.Restart(Now + BusyWatch.Limit * 2);
        Assert.True(_busy.IsPast);

        _busy.Update(plugin: null, default, Now + BusyWatch.Limit * 3);
        Assert.False(_busy.IsPast);
    }

    [Fact]
    public void MovingCharacter_StartsOver()
    {
        _busy.Update("Gather & Chill", default, Now);
        _busy.Update("Gather & Chill", new Vector3(50, 0, 0), Now.AddMinutes(9));
        _busy.Update("Gather & Chill", new Vector3(50, 0, 0), Now.AddMinutes(11));
        Assert.False(_busy.IsPast);
    }
}
