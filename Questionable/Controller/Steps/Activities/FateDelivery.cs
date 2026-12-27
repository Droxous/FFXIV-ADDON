// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Fates;

namespace Questionable.Controller.Steps.Activities;

// What to do next in a FATE that wants items brought to somebody.
internal static class FateDelivery
{
    // As many as the best reward needs.
    internal const int Batch = 10;
    private const int LastCallSeconds = 60;

    // The items lie around or drop from enemies. 0: this one is only a fight.
    internal static uint ItemOf(IFate fate) => fate.GameData.ValueNullable?.EventItem.RowId ?? 0;

    internal static EFateWork Next(int carried, int progress, long secondsLeft, bool handedIn, bool inCombat, bool itemNearby)
    {
        bool lastCall = progress >= 100 || secondsLeft < LastCallSeconds;
        if (carried >= Batch || carried > 0 && lastCall)
            return EFateWork.HandIn;
        // Without a hand-in there is no reward.
        if (progress >= 100 && handedIn)
            return EFateWork.Wait;
        return itemNearby && !inCombat ? EFateWork.PickUp : EFateWork.Fight;
    }
}
