using Questionable.Controller.Planning;
using Xunit;
using static Questionable.Controller.Planning.PlanPreview;

namespace Questionable.Tests.Planning;

public sealed class PlanPreviewTests
{
    private static Line Goes(int? minutes) => new("Goal", EState.Goes, null, null, minutes is { } known ? TimeSpan.FromMinutes(known) : null);

    [Fact]
    public void UnknownTime_LeavesTheSumOpen()
    {
        Result result = SumUp([Goes(30), Goes(null), new("Goal", EState.Done, null, null, null)], stopAfterHours: 0);
        Assert.Equal((TimeSpan.FromMinutes(30), false), (result.Total, result.IsComplete));
        Assert.True(SumUp([Goes(30), new("Goal", EState.Done, null, null, null)], stopAfterHours: 0).IsComplete);
    }

    [Fact]
    public void PlanEnd_CapsTheSum()
    {
        Result result = SumUp([Goes(600), Goes(null)], stopAfterHours: 8);
        Assert.Equal((TimeSpan.FromHours(8), true), (result.Total, result.IsComplete));
    }

    [Theory]
    [InlineData(null, 0, null)]
    [InlineData(50, 0, 50)]
    [InlineData(50, 30, 30)]
    [InlineData(null, 30, 30)]
    public void GoalLimit_CapsItsTime(int? minutes, int limit, int? expected) =>
        Assert.Equal((double?)expected, Limit(minutes is { } known ? TimeSpan.FromMinutes(known) : null, limit)?.TotalMinutes);
}
