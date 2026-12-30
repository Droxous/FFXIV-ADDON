using PlanConfig = Questionable.Configuration.PlanConfiguration;

namespace Questionable.Controller.Steps.Activities;

// What the plan still needs from the bags, so that it isn't sold in between.
[RegisterSingleton]
internal sealed class SaleKeeps(Configuration configuration, SupplyList supplies, JunkAwayAccess junkAway)
{
    // False: something that is needed could be sold.
    public bool Protect()
    {
        uint[] items = [.. ItemsFor(configuration.Plan, supplies.Today ?? [])];
        return junkAway.Keep(items) || items.All(x => Inventory.Count(x) == 0);
    }

    internal static IEnumerable<uint> ItemsFor(PlanConfig plan, IEnumerable<SupplyList.Mission> missions) =>
        plan.Goals.Where(x => x.Enabled).Select(x => x.ItemId)
            .Append(plan.FoodId)
            .Concat(plan.Goals.Exists(x => x.Enabled && x.Kind == EGoal.Supply) ? missions.Where(x => x.IsOpen).Select(x => x.ItemId) : [])
            .Where(x => x != 0).Distinct();
}
