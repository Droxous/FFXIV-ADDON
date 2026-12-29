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
    public void FurthestFighter_GoesFirst()
    {
        Assert.Equal([Job.PLD, Job.DRG, Job.WHM], JobGroups.Order([(Job.WHM, 12), (Job.DRG, 51), (Job.PLD, 60)], Job.WHM));
        Assert.Equal(Job.DRG, JobGroups.Order([(Job.WHM, 50), (Job.DRG, 50)], Job.DRG).First());
    }

    [Fact]
    public void Professions_ComeAfterFighters() =>
        Assert.Equal([Job.GLA, Job.CRP], JobGroups.Order([(Job.CRP, 1), (Job.GLA, 1)], Job.CRP));

    [Fact]
    public void LowestProfession_GoesFirst() =>
        Assert.Equal([Job.WVR, Job.BSM, Job.CRP], JobGroups.Order([(Job.CRP, 60), (Job.BSM, 51), (Job.WVR, 12)], Job.CRP));

    [Fact]
    public void CurrentProfession_StaysForAWhile()
    {
        Assert.Equal(Job.CRP, JobGroups.Order([(Job.WVR, 50), (Job.CRP, 54)], Job.CRP).First());
        Assert.Equal(Job.WVR, JobGroups.Order([(Job.WVR, 50), (Job.CRP, 55)], Job.CRP).First());
    }

    [Fact]
    public void Boat_DoesNotWait() =>
        Assert.Equal(Job.FSH, JobGroups.Order([(Job.MIN, 10), (Job.FSH, 80)], Job.MIN).First());
}
