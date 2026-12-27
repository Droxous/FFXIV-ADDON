// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Numerics;
using Questionable.Controller.Planning;
using Questionable.Functions;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class SightseeingTests
{
    [Theory]
    [InlineData(800, 1159, 480, true)]
    [InlineData(800, 1159, 719, true)]
    [InlineData(800, 1159, 720, false)]
    // Past midnight.
    [InlineData(1800, 459, 1439, true)]
    [InlineData(1800, 459, 299, true)]
    [InlineData(1800, 459, 300, false)]
    [InlineData(1800, 459, 720, false)]
    // At any time.
    [InlineData(0, 0, 720, true)]
    public void Time_FitsTheSpot(int from, int to, int minute, bool expected)
    {
        var (first, last) = SightseeingLog.ToMinutes(from, to);
        Assert.Equal(expected, SightseeingLog.IsInTime(first, last, minute));
    }

    [Fact]
    public void Day_Takes70Minutes()
    {
        Assert.Equal(0, SightseeingLog.MinuteOfDay(0));
        Assert.Equal(60, SightseeingLog.MinuteOfDay(175));
        Assert.Equal(0, SightseeingLog.MinuteOfDay(70 * 60));
    }

    [Fact]
    public void Weather_IsKnownForTheFirstLog()
    {
        Assert.Equal(SightseeingLog.FirstWithoutWeather, SightseeingLog.Weathers.Length);
        Assert.DoesNotContain((byte)0, SightseeingLog.Weathers);
        Assert.True(SightseeingLog.Suits(SightseeingLog.ClearOrFair, 1));
        Assert.False(SightseeingLog.Suits(SightseeingLog.ClearOrFair, 3));
        Assert.True(SightseeingLog.Suits(7, 7));
    }

    [Fact]
    public void LaterSpot_KeepsItsTime()
    {
        SightseeingLog.Vista spot = new(189, "The Yawn", 622, Vector3.Zero, 0, EEmote.None, 1080, 300);
        Assert.True(spot.IsTimed);
        Assert.False(spot.NeedsWeather);
        Assert.False((spot with { From = 0, To = 0 }).IsTimed);
    }

    [Fact]
    public void Order_TimedFirstThenHere()
    {
        static SightseeingLog.Vista At(int index, uint zone, float x = 0) => new(index, $"{index}", zone, new(x, 0, 0), 0, EEmote.None, 0, 0);

        Assert.Equal([5, 101, 100, 102, 103, 104], SightseeingGoal.Order(
            [At(104, 30), At(102, 20), At(100, 10, 50), At(103, 20), At(101, 10, 5), At(5, 30)], here: 10, Vector3.Zero).Select(x => x.Index));
    }
}
