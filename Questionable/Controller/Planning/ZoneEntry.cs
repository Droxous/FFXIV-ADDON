// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Movement;
using Questionable.Model.Common.Converter;

namespace Questionable.Controller.Planning;

// Zones the character can teleport to.
[RegisterSingleton]
internal sealed class ZoneEntry(AetheryteData aetheryteData, AetheryteFunctions aetheryteFunctions, IClientState clientState)
{
    private const float Arrival = 20;

    public bool CanEnter(uint territoryId) => territoryId == clientState.TerritoryType || AetheryteIn(territoryId) != null;

    // This zone, then one after the other, so that none is visited twice.
    internal static IEnumerable<uint> HereFirst(IEnumerable<uint> territoryIds, uint here) =>
        territoryIds.Distinct().OrderByDescending(x => x == here).ThenBy(x => x);

    public ITask? TravelTo(uint territoryId) => AetheryteIn(territoryId) is { } aetheryte
        ? new Travel.Task(territoryId, aetheryteData.Locations[aetheryte], null, Arrival)
        : null;

    public GoalRound? RoundTo(uint territoryId) => TravelTo(territoryId) is not { } travel ? null
        : new(_LF("Going to {0}", TerritoryData.GetNameAndId(territoryId)))
        {
            Tasks = [travel],
            IsStep = true,
            CanYield = true,
            Proof = GoalRound.Need(() => clientState.TerritoryType == territoryId, _L("the way ended in another zone")),
        };

    private EAetheryteLocation? AetheryteIn(uint territoryId)
    {
        foreach ((EAetheryteLocation location, uint territory) in aetheryteData.TerritoryIds)
            if (territory == territoryId && AetheryteConverter.IsLargeAetheryte(location) &&
                aetheryteData.Locations.ContainsKey(location) && aetheryteFunctions.IsAetheryteUnlocked(location))
                return location;
        return null;
    }
}
