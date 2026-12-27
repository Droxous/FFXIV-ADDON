// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Lumina.Excel.Sheets;
using Questionable.Controller.Steps.Shared;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Buys an item through Knightshopper, up to a number or whenever the currency is about to go over its limit.
[RegisterSingleton<IGoalRunner, BuyGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class BuyGoal(
    ItemOffers offers,
    ShopData shopData,
    KnightshopperIpc knightshopper,
    IQuestGameState gameState,
    IDataManager dataManager) : IGoalRunner
{
    // Teleports and repairs need some, too.
    private const int KeepGil = 20_000;
    private const int KeepFree = 5;
    // Of the limit.
    private const float NearlyFull = 0.8f;
    private static readonly TimeSpan LookAgain = TimeSpan.FromHours(1);

    public EGoal Kind => EGoal.Buy;

    // 0 means: only so that the currency doesn't run over.
    internal static bool Spends(PlanGoal goal) => goal.ItemCount == 0;

    public GoalCheck Check(PlanGoal goal)
    {
        if (goal.ItemId == 0)
            return GoalCheck.Blocked(_L("Pick an item first."));
        string name = dataManager.ItemName(goal.ItemId);
        int owned = Inventory.Count(goal.ItemId);
        if (!Spends(goal) && owned >= goal.ItemCount)
            return GoalCheck.Done(_LF("You have {0}", owned));
        if (offers.Find(goal.ItemId, goal.CurrencyId) is not { } offer || offer.CurrencyId == ItemOffers.Gil && !IsSoldForGil(goal.ItemId))
            return GoalCheck.Blocked(_LF("No shop sells '{0}' to you for that.", name));
        if (offer.CurrencyId == ItemOffers.Seals && CompanyRanks.Rank < Math.Max(1, offer.Rank))
            return GoalCheck.Blocked(_LF("'{0}' needs a higher rank in your Grand Company.", name));
        if (!knightshopper.IsReady())
            return GoalCheck.Blocked(_L("Buying needs the Knightshopper plugin."));
        if (Room(goal.ItemId) == 0)
            return GoalCheck.Blocked(_L("Your inventory is nearly full."));

        int held = Held(offer.CurrencyId);
        string currency = NameOf(offer.CurrencyId);
        if (Spends(goal))
            return IsNearlyFull(held, LimitOf(offer.CurrencyId)) && offer.Affordable(held) > 0
                ? GoalCheck.Ready
                : GoalCheck.Done(_LF("{0} of {1} {2}, no need to spend any", held, LimitOf(offer.CurrencyId), currency), DateTime.Now + LookAgain);
        return offer.Affordable(held) > 0
            ? GoalCheck.Ready
            : GoalCheck.Blocked(_LF("'{0}' costs {1} {2} (you have {3}).", name, offer.Price, currency, held), DateTime.Now + LookAgain);
    }

    public GoalRound? CreateRound(PlanGoal goal)
    {
        if (offers.Find(goal.ItemId, goal.CurrencyId) is not { } offer)
            return null;

        int owned = Inventory.Count(goal.ItemId);
        int wanted = Amount(Spends(goal) ? null : goal.ItemCount - owned, offer.Affordable(Held(offer.CurrencyId)), Room(goal.ItemId));
        if (wanted <= 0)
            return null;

        return new(_LF("Buying {0}x {1}", wanted, dataManager.ItemName(goal.ItemId)))
        {
            Tasks = [new Purchase.BuyTask(goal.ItemId, owned + wanted, Currency: offer.Knightshopper)],
            Proof = GoalRound.Gained(goal.ItemId, owned),
            Count = () => Inventory.Count(goal.ItemId) > owned ? 1 : 0,
        };
    }

    // Missing null: as many as possible.
    internal static int Amount(int? missing, int affordable, int room) => Math.Min(missing ?? int.MaxValue, Math.Min(affordable, room));

    internal static bool IsNearlyFull(int held, int limit) => limit > 0 && held >= limit * NearlyFull;

    private bool IsSoldForGil(uint itemId) => shopData.IsSoldForGil(itemId, x => gameState.IsQuestComplete((ushort)(x & 0xFFFF)));

    private int Room(uint itemId) => Math.Max(0, Inventory.FreeSlots() - KeepFree) *
        (int)(dataManager.GetExcelSheet<Item>().GetRowOrDefault(itemId)?.StackSize ?? 1);

    // The own company's rank decides how many seals fit.
    private int LimitOf(uint currencyId) => currencyId == ItemOffers.Seals
        ? (int)(dataManager.GetExcelSheet<GrandCompanyRank>().GetRowOrDefault(CompanyRanks.Rank)?.MaxSeals ?? 0)
        : offers.LimitOf(currencyId);

    private int Held(uint currencyId) => currencyId switch
    {
        ItemOffers.Gil => (int)Math.Clamp(gameState.Gil - KeepGil, 0, int.MaxValue),
        ItemOffers.Seals => CompanyRanks.Seals,
        _ => Inventory.Count(currencyId, EItemQuality.NQ),
    };

    internal static string NameOf(uint currencyId) => currencyId == ItemOffers.Seals ? _L("company seals") : Svc.Data.ItemName(currencyId);
}
