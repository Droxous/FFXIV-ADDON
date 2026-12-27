// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Fates;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Movement;
using Questionable.Model.Common.Converter;

namespace Questionable.Controller.Planning;

// Picks the zone and the next FATE.
[RegisterSingleton]
internal sealed class FateHunt(
    IFateTable fateTable,
    IObjectTable objectTable,
    IClientState clientState,
    AetheryteData aetheryteData,
    AetheryteFunctions aetheryteFunctions,
    ILogger<FateHunt> logger)
{
    private static readonly TimeSpan QuietLimit = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan AvoidFor = TimeSpan.FromMinutes(30);
    private const float Arrival = 20;

    private readonly Dictionary<ushort, DateTime> _avoid = [];
    private int _zone;
    private DateTime? _quietSince;
    private uint _quietIn;

    public int Finished { get; private set; }

    public void NoteFinished() => Finished++;

    public void Avoid(ushort fateId) => _avoid[fateId] = DateTime.Now + AvoidFor;

    public bool CanRun(int level, uint territoryId) => ZonesFor(level, territoryId).Count > 0;

    private List<uint> ZonesFor(int level, uint territoryId) =>
        [.. (territoryId != 0 ? [territoryId] : FateZones.For(level)).Where(x => x == clientState.TerritoryType || AetheryteIn(x) != null)];

    private EAetheryteLocation? AetheryteIn(uint territoryId)
    {
        foreach ((EAetheryteLocation location, uint territory) in aetheryteData.TerritoryIds)
            if (territory == territoryId && AetheryteConverter.IsLargeAetheryte(location) &&
                aetheryteData.Locations.ContainsKey(location) && aetheryteFunctions.IsAetheryteUnlocked(location))
                return location;
        return null;
    }

    public GoalRound? CreateRound(int level, uint territoryId, IReadOnlyList<ITask> before)
    {
        List<uint> zones = ZonesFor(level, territoryId);
        if (zones.Count == 0)
            return null;

        uint here = clientState.TerritoryType;
        if (here != _quietIn)
            (_quietIn, _quietSince) = (here, null);

        if (zones.Contains(here))
        {
            if (FatePick.Best(Options(), level, ShouldAvoid) is { } fate)
            {
                _quietSince = null;
                int finished = Finished;
                logger.LogInformation("Going to FATE {Id} '{Name}' (level {Level}, {Progress}%, {Distance:N0} y away)",
                    fate.Id, fate.Name, fate.Level, fate.Progress, fate.Distance);
                return new(_LF("FATE: {0}", fate.Name))
                {
                    Tasks = [.. before, new FateStep.Task(fate.Id, fate.Name), new Combat.Recheck()],
                    Count = () => Finished - finished,
                };
            }

            _quietSince ??= DateTime.Now;
            if (zones.Count == 1 || DateTime.Now - _quietSince < QuietLimit)
                return new(_L("Waiting for a FATE")) { Tasks = [.. before, new FateStep.Wait(TimeSpan.FromSeconds(10))] };
        }

        _zone = zones.IndexOf(here) is >= 0 and var index ? index + 1 : 0;
        uint next = zones[_zone % zones.Count];
        if (AetheryteIn(next) is not { } aetheryte)
            return null;

        return new(_LF("Going to {0}", TerritoryData.GetNameAndId(next)))
        {
            Tasks = [.. before, new Travel.Task(next, aetheryteData.Locations[aetheryte], null, Arrival)],
        };
    }

    private bool ShouldAvoid(ushort fateId) => _avoid.TryGetValue(fateId, out DateTime until) && DateTime.Now < until;

    private List<FatePick.Option> Options()
    {
        if (objectTable[0]?.Position is not { } here)
            return [];

        return
        [
            .. fateTable.Where(x => x.State == FateState.Running)
                .Select(x => new FatePick.Option(x.FateId, x.Name.TextValue, x.Level, x.Progress, x.TimeRemaining, x.HasBonus,
                    Vector3.Distance(x.Position, here), x.GameData.ValueNullable?.TurnInEventItem.RowId is > 0)),
        ];
    }
}
