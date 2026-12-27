// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Activities;

namespace Questionable.Controller.Planning;

// The ocean fishing boat leaves every two hours, and Feesh does the trip.
[RegisterSingleton]
internal sealed class OceanBoat(FeeshIpc feesh, IQuestGameState gameState)
{
    // All the Fish in the Sea.
    private const ushort UnlockQuest = 3843;
    internal static readonly TimeSpan Every = TimeSpan.FromHours(2);
    internal static readonly TimeSpan BoardingTime = TimeSpan.FromMinutes(15);
    // Longer than most rounds of other goals still take after it.
    internal static readonly TimeSpan Early = TimeSpan.FromMinutes(12);
    // The way there, and a line at the dock.
    internal static readonly TimeSpan LastCall = TimeSpan.FromMinutes(10);

    // The Indigo and the Ruby route.
    internal static bool IsAtSea(uint territoryId) => territoryId is 900 or 1163;

    // When boarding starts, for the boat that can still be caught.
    internal static DateTime Next(DateTime utc)
    {
        DateTime boat = new(utc.Ticks - utc.Ticks % Every.Ticks, DateTimeKind.Utc);
        return utc <= boat + LastCall ? boat : boat + Every;
    }

    internal static bool IsDue(DateTime utc) => utc >= Next(utc) - Early;

    // Null when it's time to go.
    public GoalCheck? Check()
    {
        if (!feesh.IsAvailable())
            return GoalCheck.Blocked(_L("Fishing needs Feesh, which is part of WahTools."));
        if (!gameState.IsQuestComplete(UnlockQuest))
            return GoalCheck.Blocked(_L("Do the quest \"All the Fish in the Sea\" in Limsa Lominsa first."));
        if (Inventory.FreeSlots() < GatherGoal.KeepFree)
            return GoalCheck.Blocked(_L("Your inventory is nearly full."));

        DateTime now = DateTime.UtcNow;
        return IsDue(now)
            ? null
            : GoalCheck.Wait(_LF("The next boat leaves at {0}", Next(now).ToLocalTime().ToString("t", CultureInfo.CurrentCulture)),
                (Next(now) - Early).ToLocalTime());
    }

    public static GoalRound CreateRound(IReadOnlyList<ITask> before) => new(_L("Ocean fishing"))
    {
        Tasks = [.. before, new OceanStep.Task(Next(DateTime.UtcNow))],
        Limit = Every,
        Count = () => 1,
    };
}
