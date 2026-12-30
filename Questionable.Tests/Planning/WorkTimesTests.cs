using ECommons.ExcelServices;
using Microsoft.Extensions.Logging.Abstractions;
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class WorkTimesTests
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    [Fact]
    public void Failures_MakeItTakeLonger()
    {
        WorkTimes times = new(file: null, NullLogger<WorkTimes>.Instance);
        Assert.Null(times.Of("Quest"));
        times.Note("Quest", 0, Hour);
        Assert.Null(times.Of("Quest"));
        times.Note("Quest", 1, Hour);
        Assert.Equal(TimeSpan.FromHours(6), times.Of("Quest", 3));
    }

    [Fact]
    public void OldTimes_FadeOut()
    {
        WorkTimes times = new(file: null, NullLogger<WorkTimes>.Instance);
        for (int i = 0; i < 100; i++)
            times.Note("Quest", 1, Hour);
        for (int i = 0; i < 100; i++)
            times.Note("Quest", 1, Hour / 2);
        Assert.InRange(times.Of("Quest")!.Value.TotalMinutes, 30, 33);
    }

    [Theory]
    [InlineData(Job.DRG, "Level:Fight")]
    [InlineData(Job.MIN, "Level:Gather")]
    [InlineData(Job.CUL, "Level:Craft")]
    [InlineData(Job.FSH, "Level:Fish")]
    public void Levels_AreKeptByKindOfJob(Job job, string key) => Assert.Equal(key, WorkTimes.LevelOf(job));
}
