// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Common;
using Questionable.Controller.Steps.Movement;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Records the spots of the sightseeing log. Those of the first log need a time of day and a weather.
[RegisterSingleton<IGoalRunner, SightseeingGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class SightseeingGoal(
    SightseeingLog log,
    ZoneEntry zoneEntry,
    IClientState clientState,
    IObjectTable objectTable) : IGoalRunner
{
    // Standing there and nothing happens: that part of the log isn't open.
    private const int MaxIgnored = 4;
    private const float AtSpot = 5;
    // Parts of cities and zones without an own aetheryte, with the one next to them.
    private static readonly Dictionary<uint, uint> Entrances = new() { [128] = 129, [131] = 130, [133] = 132, [399] = 478 };

    private readonly HashSet<int> _failed = [];
    private readonly Dictionary<bool, int> _ignored = [];

    public EGoal Kind => EGoal.Sightseeing;

    public void Begin()
    {
        _failed.Clear();
        _ignored.Clear();
    }

    public GoalCheck Check(PlanGoal goal)
    {
        List<SightseeingLog.Vista> missing = [.. log.All.Where(x => !SightseeingLog.IsDone(x))];
        if (missing.Count == 0)
            return GoalCheck.Done(_L("Your sightseeing log is full"));

        List<SightseeingLog.Vista> possible = [.. missing.Where(CanDo)];
        if (possible.Any(IsReady))
            return GoalCheck.Ready;
        if (possible.Count > 0)
        {
            int hours = possible.Min(x => SightseeingLog.OpensIn(x)) ?? SightseeingLog.HoursAhead;
            // On its way an hour of the game before.
            return GoalCheck.Blocked(_L("The spots that are left need another time of day or weather."),
                DateTime.Now + SightseeingLog.Hour * Math.Max(1, hours - 1));
        }

        if (missing.Select(log.MissingQuest).OfType<string>().FirstOrDefault() is { } quest)
            return GoalCheck.Blocked(_LF("The next part of the sightseeing log needs the quest '{0}'.", quest));
        return GoalCheck.Blocked(_L("The spots that are left couldn't be reached or recorded, or you can't go there yet."));
    }

    public bool HasWorkHere(PlanGoal goal) => Next()?.TerritoryId == clientState.TerritoryType;

    public IEnumerable<uint> NextZones(PlanGoal goal) => Upcoming().Select(x => x.TerritoryId).Distinct();

    private SightseeingLog.Vista? Next() => Upcoming().FirstOrDefault();

    private IEnumerable<SightseeingLog.Vista> Upcoming() =>
        Order([.. log.All.Where(x => !SightseeingLog.IsDone(x) && CanDo(x) && IsReady(x))], clientState.TerritoryType,
            objectTable[0]?.Position ?? Vector3.Zero);

    public GoalRound? CreateRound(PlanGoal goal)
    {
        uint here = clientState.TerritoryType;
        if (Next() is not { } vista)
            return null;

        return new(_LF("Sightseeing: {0}", vista.Name))
        {
            Tasks = [new Travel.Task(vista.TerritoryId, vista.Position, null), new MountStep.UnmountTask(), new VistaStep.Task(vista)],
            CanYield = vista.TerritoryId != here && !vista.IsTimed,
            Proof = GoalRound.Need(() => SightseeingLog.IsDone(vista), _L("the spot wasn't recorded")),
            Count = () => 1,
            Ended = ok => NoteEnd(vista, ok),
        };
    }

    // The timed ones don't wait. Then this zone, and the zones with the most spots.
    internal static IEnumerable<SightseeingLog.Vista> Order(IReadOnlyList<SightseeingLog.Vista> vistas, uint here, Vector3 from)
    {
        Dictionary<uint, int> counts = vistas.CountBy(x => x.TerritoryId).ToDictionary();
        return vistas.OrderByDescending(x => x.IsTimed).ThenByDescending(x => x.TerritoryId == here)
            .ThenByDescending(x => counts[x.TerritoryId]).ThenBy(x => x.TerritoryId)
            .ThenBy(x => x.TerritoryId == here ? Vector3.Distance(x.Position, from) : 0);
    }

    // The way there takes about an hour of the game.
    private static bool IsReady(SightseeingLog.Vista vista) => SightseeingLog.IsOpen(vista, hours: vista.IsTimed ? 1 : 0);

    private bool CanDo(SightseeingLog.Vista vista)
    {
        int level = JobLeveling.LevelOf(JobLeveling.CurrentJob);
        return !_failed.Contains(vista.Index) && _ignored.GetValueOrDefault(vista.NeedsWeather) < MaxIgnored && level >= vista.MinLevel &&
               HuntGoal.IsStrongEnough(level, vista.TerritoryId) && zoneEntry.CanEnter(Entrances.GetValueOrDefault(vista.TerritoryId, vista.TerritoryId)) &&
               log.MissingQuest(vista) == null && !log.WaitsForBeginners(vista) && SightseeingLog.KnowsEmote(vista);
    }

    private void NoteEnd(SightseeingLog.Vista vista, bool ok)
    {
        if (ok)
        {
            _ignored.Remove(vista.NeedsWeather);
            return;
        }

        // It comes around again.
        if (!SightseeingLog.IsOpen(vista))
            return;

        _failed.Add(vista.Index);
        if (clientState.TerritoryType == vista.TerritoryId && objectTable[0] is { } player && Vector3.Distance(player.Position, vista.Position) < AtSpot)
            _ignored[vista.NeedsWeather] = _ignored.GetValueOrDefault(vista.NeedsWeather) + 1;
    }
}
