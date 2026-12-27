// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Globalization;
using Questionable.Controller.Planning;
using Questionable.Controller.Steps.Activities;
using Questionable.Data;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class CactpotTests
{
    // Known values of the best way to play, in MGP.
    [Theory]
    [InlineData(0, 9, 1518.4663690476190, new[] { 6, 8 }, 7)]
    [InlineData(0, 1, 1677.7854166666664, new[] { 2, 6 }, 8)]
    [InlineData(0, 8, 1527.0875, new[] { 2, 4, 6 }, 8)]
    public void FirstField_IsBest(int _, int number, double value, int[] best, int field)
    {
        int[] numbers = new int[9];
        numbers[field] = number;
        CactpotBoard board = new();
        Assert.Equal(value, board.ValueOf(numbers), 6);
        Assert.Contains(board.BestField(numbers), best);
    }

    [Fact]
    public void Line_TakesTheJackpot() =>
        // 1, 2 and 3 in the first row.
        Assert.Equal(5, new CactpotBoard().BestLine([1, 2, 3, 9, 0, 0, 0, 0, 0]));

    [Theory]
    [InlineData(6, 0)]
    [InlineData(5, 4)]
    public void Broker_LeavesWithoutTickets(int entries, int expected) =>
        Assert.Equal(expected, JumboCactpot.Executor.Pick(JumboCactpot.Broker, entries));

    [Theory]
    // 2026-12-26 is a Saturday. 11:00 on Sunday in Japan is 2:00 UTC.
    [InlineData(2, "2026-12-26T12:00:00", "2026-12-27T02:00:00")]
    [InlineData(2, "2026-12-27T02:00:00", "2027-01-03T02:00:00")]
    [InlineData(3, "2026-12-26T12:00:00", "2026-12-26T19:00:00")]
    [InlineData(1, "2026-12-26T12:00:00", "2027-01-02T12:00:00")]
    public void Drawing_DependsOnRegion(uint region, string now, string expected) =>
        Assert.Equal(Utc(expected), CactpotGoal.NextDrawing(Utc(now), region));

    private static DateTime Utc(string time) => DateTime.SpecifyKind(DateTime.Parse(time, CultureInfo.InvariantCulture), DateTimeKind.Utc);
}
