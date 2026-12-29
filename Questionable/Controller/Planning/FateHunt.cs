// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Fates;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Interactions;

namespace Questionable.Controller.Planning;

// Picks the zone and the next FATE.
[RegisterSingleton]
internal sealed class FateHunt(
    IFateTable fateTable,
    IObjectTable objectTable,
    IClientState clientState,
    ZoneEntry zoneEntry,
    ILogger<FateHunt> logger)
{
    private static readonly TimeSpan QuietLimit = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan AvoidFor = TimeSpan.FromMinutes(30);

    private readonly Dictionary<ushort, DateTime> _avoid = [];
    private DateTime? _quietSince;
    private uint _quietIn;

    public int Finished { get; private set; }

    public void NoteFinished() => Finished++;

    public void Avoid(ushort fateId) => _avoid[fateId] = DateTime.Now + AvoidFor;

    public bool CanRun(int level, uint territoryId) => ZonesFor(level, territoryId).Count > 0;

    private List<uint> ZonesFor(int level, uint territoryId) => ZonesFor(level, territoryId, zoneEntry.CanEnter);

    internal static List<uint> ZonesFor(int level, uint territoryId, Func<uint, bool> canEnter) =>
        [.. (territoryId != 0 ? [territoryId] : FateZones.For(level)).Where(canEnter)];

    // The first one from anywhere else, and one after the other from there.
    internal static uint After(List<uint> zones, uint here) => zones[(zones.IndexOf(here) + 1) % zones.Count];

    public IEnumerable<uint> NextZones(int level, uint territoryId) =>
        ZonesFor(level, territoryId) is { Count: > 0 } zones ? [After(zones, clientState.TerritoryType)] : [];

    public GoalRound? CreateRound(int level, uint territoryId)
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
                    Tasks = [new FateStep.Task(fate.Id, fate.Name), new Combat.Recheck()],
                    Count = () => Finished - finished,
                    // One that was too strong would be picked again right away.
                    Ended = ok =>
                    {
                        if (!ok)
                            Avoid(fate.Id);
                    },
                };
            }

            _quietSince ??= DateTime.Now;
            if (zones.Count == 1 || DateTime.Now - _quietSince < QuietLimit)
                return new(_L("Waiting for a FATE")) { Tasks = [new FateStep.Wait(TimeSpan.FromSeconds(10))], CanYield = true };
        }

        return zoneEntry.RoundTo(After(zones, here));
    }

    internal bool ShouldAvoid(ushort fateId) => _avoid.TryGetValue(fateId, out DateTime until) && DateTime.Now < until;

    private List<FatePick.Option> Options()
    {
        if (objectTable[0]?.Position is not { } here)
            return [];

        return
        [
            .. fateTable.Where(x => x.State == FateState.Running)
                .Select(x => OptionFor(x, here)),
        ];
    }

    internal FatePick.Option OptionFor(IFate fate, Vector3 from) => new(fate.FateId, fate.Name.TextValue, fate.Level, fate.Progress,
        fate.TimeRemaining, fate.HasBonus, Vector3.Distance(fate.Position, from), FateDelivery.ItemOf(fate) != 0, IsForCrafters(fate));

    // The Firmament's and Cosmic Exploration's: crafters and gatherers bring materials there.
    private static bool IsForCrafters(IFate fate) =>
        fate.GameData.ValueNullable is { } data && (data.Rule is 7 or 9 || data.ReqEventItem.RowId != 0 || data.TurnInEventItem.RowId != 0);
}
