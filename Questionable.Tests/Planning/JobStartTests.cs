// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class JobStartTests
{
    [Fact]
    public void OnlyDragoon_MissesAllOthers()
    {
        List<Job> missing = JobStart.Missing(EJobGroup.All, [Job.DRG]);
        Assert.Equal(30, missing.Count);
        Assert.DoesNotContain(Job.LNC, missing);
        Assert.DoesNotContain(Job.DRG, missing);
        Assert.Contains(Job.GLA, missing);
        Assert.Contains(Job.PCT, missing);
        Assert.Contains(Job.FSH, missing);
    }

    [Fact]
    public void LimitedJobs_AreLeftOut()
    {
        List<Job> missing = JobStart.Missing(EJobGroup.Fighters, []);
        Assert.DoesNotContain(Job.BLU, missing);
        Assert.DoesNotContain(Job.BST, missing);
    }

    [Fact]
    public void Group_MissesOnlyItsOwn()
    {
        Assert.Equal([Job.CNJ, Job.ACN, Job.AST, Job.SGE], JobStart.Missing(EJobGroup.Healers, []).Order());
        Assert.Equal([Job.MIN, Job.FSH], JobStart.Missing(EJobGroup.Gatherers, [Job.BTN]).Order());
    }

    // Scholar and Summoner level together.
    [Fact]
    public void Scholar_CountsForArcanist() => Assert.DoesNotContain(Job.ACN, JobStart.Missing(EJobGroup.Casters, [Job.SCH]));

    [Theory]
    [InlineData(Job.SCH, Job.ACN)]
    [InlineData(Job.PLD, Job.GLA)]
    [InlineData(Job.GLA, Job.GLA)]
    [InlineData(Job.SAM, Job.SAM)]
    [InlineData(Job.CRP, Job.CRP)]
    public void BaseOf_IsWhereItStarts(Job job, Job expected) => Assert.Equal(expected, JobStart.BaseOf(job));
}
