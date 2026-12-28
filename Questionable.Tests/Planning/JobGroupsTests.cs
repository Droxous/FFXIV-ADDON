// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class JobGroupsTests
{
    [Fact]
    public void Professions_AreCraftersAndGatherers()
    {
        Assert.Equal(11, JobGroups.Of(EJobGroup.Professions).Count());
        Assert.Equal(JobGroups.Of(EJobGroup.Professions), JobGroups.Of(EJobGroup.Crafters).Concat(JobGroups.Of(EJobGroup.Gatherers)));
    }

    [Fact]
    public void Fighters_AreAllTheRoles()
    {
        Job[] roles = [.. new[] { EJobGroup.Tanks, EJobGroup.Healers, EJobGroup.Melee, EJobGroup.Ranged, EJobGroup.Casters }.SelectMany(JobGroups.Of)];
        Assert.Equal(roles.Order(), JobGroups.Of(EJobGroup.Fighters).Order());
        Assert.DoesNotContain(Job.BLU, JobGroups.Of(EJobGroup.All));
    }

    [Fact]
    public void LowestJob_GoesFirst() =>
        Assert.Equal([Job.WHM, Job.DRG, Job.PLD], JobGroups.Order([(Job.PLD, 60), (Job.DRG, 51), (Job.WHM, 12)], Job.PLD));

    [Fact]
    public void CurrentJob_StaysForAWhile()
    {
        Assert.Equal(Job.DRG, JobGroups.Order([(Job.WHM, 50), (Job.DRG, 54)], Job.DRG).First());
        Assert.Equal(Job.WHM, JobGroups.Order([(Job.WHM, 50), (Job.DRG, 55)], Job.DRG).First());
    }

    [Fact]
    public void Boat_DoesNotWait() =>
        Assert.Equal(Job.FSH, JobGroups.Order([(Job.MIN, 10), (Job.FSH, 80)], Job.MIN).First());
}
