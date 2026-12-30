using Questionable.Controller.Planning;
using Questionable.Controller.Steps.Activities;
using Questionable.Functions;
using Xunit;
using Job = ECommons.ExcelServices.Job;

namespace Questionable.Tests.Steps;

public sealed class SaleKeepsTests
{
    private static readonly SupplyList.Mission[] Missions = [new(Job.CRP, 10, 1, IsOpen: true), new(Job.BSM, 11, 1, IsOpen: false)];

    private static uint[] Items(bool withSupply)
    {
        Configuration.PlanConfiguration plan = new() { FoodId = 7 };
        plan.Goals.Add(new() { Kind = EGoal.Craft, ItemId = 5 });
        plan.Goals.Add(new() { Kind = EGoal.Gather, ItemId = 6, Enabled = false });
        plan.Goals.Add(new() { Kind = EGoal.Supply, Enabled = withSupply });
        return [.. SaleKeeps.ItemsFor(plan, Missions)];
    }

    [Fact]
    public void PlanItems_AreKept() => Assert.Equal([5u, 7u], Items(withSupply: false));

    [Fact]
    public void OpenMissions_AreKept() => Assert.Equal([5u, 7u, 10u], Items(withSupply: true));
}
