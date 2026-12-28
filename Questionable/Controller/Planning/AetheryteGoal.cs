// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Movement;
using Questionable.Model.Common.Converter;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Attunes to the aetherytes and aethernet shards that are still missing in zones the character can teleport to.
[RegisterSingleton<IGoalRunner, AetheryteGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class AetheryteGoal(
    AetheryteData aetheryteData,
    AetheryteFunctions aetheryteFunctions,
    ZoneEntry zoneEntry,
    IClientState clientState,
    IObjectTable objectTable,
    IDataManager dataManager) : IGoalRunner
{
    private readonly HashSet<EAetheryteLocation> _failed = [];
    private readonly Lazy<Dictionary<uint, byte>> _networks = new(() => Networks(dataManager));

    public EGoal Kind => EGoal.Aetherytes;

    public void Begin() => _failed.Clear();

    public GoalCheck Check(PlanGoal goal) =>
        Missing(goal).Any() ? GoalCheck.Ready
        : _failed.Where(x => IsFrom(goal, x)).ToList() is { Count: > 0 } failed ? GoalCheck.Blocked(_LF("{0} couldn't be reached.", string.Join(", ", failed.Select(AetheryteData.NameOf))))
        : GoalCheck.Done(_L("Attuned to everything in the zones you can go to"));

    public bool HasWorkHere(PlanGoal goal) => Missing(goal).Any(x => aetheryteData.TerritoryIds[x] == clientState.TerritoryType);

    public IEnumerable<uint> NextZones(PlanGoal goal) =>
        ZoneEntry.HereFirst(Missing(goal).Select(x => (uint)aetheryteData.TerritoryIds[x]), clientState.TerritoryType);

    public GoalRound? CreateRound(PlanGoal goal)
    {
        uint here = clientState.TerritoryType;
        Vector3 from = objectTable[0]?.Position ?? Vector3.Zero;
        if (Missing(goal).OrderByDescending(x => aetheryteData.TerritoryIds[x] == here).ThenBy(x => aetheryteData.TerritoryIds[x])
                .ThenBy(x => aetheryteData.TerritoryIds[x] == here ? Vector3.Distance(aetheryteData.Locations[x], from) : 0)
                .Cast<EAetheryteLocation?>().FirstOrDefault() is not { } next)
            return null;

        return new(_LF("Attuning to {0}", AetheryteData.NameOf(next)))
        {
            Tasks =
            [
                new Travel.Task(aetheryteData.TerritoryIds[next], aetheryteData.Locations[next], (uint)next),
                new MountStep.UnmountTask(),
                AetheryteConverter.IsLargeAetheryte(next) ? new Aetheryte.Attune(next, null) : new AethernetShard.Attune(next),
            ],
            Proof = GoalRound.Need(() => aetheryteFunctions.IsAetheryteUnlocked(next), _L("it still isn't attuned")),
            Count = () => aetheryteFunctions.IsAetheryteUnlocked(next) ? 1 : 0,
            Ended = _ =>
            {
                if (!aetheryteFunctions.IsAetheryteUnlocked(next))
                    _failed.Add(next);
            },
        };
    }

    private IEnumerable<EAetheryteLocation> Missing(PlanGoal goal)
    {
        HashSet<byte> open = [.. _networks.Value.Where(x => IsLarge(x.Key) && aetheryteFunctions.IsAetheryteUnlocked((EAetheryteLocation)x.Key)).Select(x => x.Value)];
        return _networks.Value.Keys.Select(x => (EAetheryteLocation)x).Where(x =>
            !_failed.Contains(x) && IsFrom(goal, x) && aetheryteData.Locations.ContainsKey(x) && aetheryteData.TerritoryIds.TryGetValue(x, out uint territory) &&
            (IsLarge((uint)x) ? zoneEntry.CanEnter(territory) : open.Contains(_networks.Value[(uint)x])) &&
            !aetheryteFunctions.IsAetheryteUnlocked(x));
    }

    private bool IsFrom(PlanGoal goal, EAetheryteLocation location) =>
        goal.Expansion == 0 || aetheryteData.TerritoryIds.TryGetValue(location, out uint territory) &&
        dataManager.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().GetRowOrDefault(territory) is { } zone &&
        GoalExpansion.Fits(goal, (EExpansionVersion)zone.ExVersion.RowId);

    private static bool IsLarge(uint id) => AetheryteConverter.IsLargeAetheryte((EAetheryteLocation)id);

    // Shards belong to the aetheryte of the same city. Gates and landings open by themselves.
    private static Dictionary<uint, byte> Networks(IDataManager dataManager) => dataManager.GetExcelSheet<Lumina.Excel.Sheets.Aetheryte>()
        .Where(x => x.RowId > 1 && !x.Invisible && x.Territory.RowId > 1 && (x.IsAetheryte || x.AethernetGroup > 0))
        .ToDictionary(x => x.RowId, x => x.AethernetGroup);
}
