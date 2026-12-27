// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Movement;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, HuntGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class HuntGoal(
    HuntFunctions hunt,
    HuntBoards boards,
    MobSightings sightings,
    QuestRegistry questRegistry,
    ZoneEntry zoneEntry,
    IClientState clientState,
    IObjectTable objectTable) : IGoalRunner
{
    private static readonly TimeSpan BoardWait = TimeSpan.FromHours(2);
    private readonly Dictionary<(ulong Character, uint Expansion), DateTime> _triedBoards = [];

    public EGoal Kind => EGoal.Hunts;

    public GoalCheck Check(PlanGoal goal)
    {
        if (CombatController.CantFight(JobLeveling.CurrentJob))
            return GoalCheck.Blocked(CombatController.CantFightMessage.Shown);
        if (NextBoard(out bool loading) != null || loading || Marks().Any())
            return GoalCheck.Ready;
        return hunt.OpenMarks().Count > 0
            ? GoalCheck.Blocked(_L("The marks that are left weren't found, need a FATE, or are too strong or too far away."))
            : GoalCheck.Done(_L("No mark bills left"), GameResets.DailyLocal);
    }

    public GoalRound? CreateRound(PlanGoal goal)
    {
        if (NextBoard(out bool loading) is { } next)
        {
            _triedBoards[(CharacterRun.CurrentId ?? 0, next.Expansion)] = DateTime.Now;
            return new(_L("Taking mark bills"))
            {
                Tasks =
                [
                    new Travel.Task(next.Board.TerritoryId, next.Board.Position, next.Board.DataId),
                    new HuntBoard.Task([next.Board.DataId]),
                ],
            };
        }

        if (loading)
            return new(_L("Looking for the hunt boards")) { Tasks = [new FateStep.Wait(TimeSpan.FromSeconds(3))] };

        uint here = clientState.TerritoryType;
        if (Marks().OrderByDescending(x => x.TerritoryId == here).ThenBy(x => x.TerritoryId).FirstOrDefault() is not { } mark)
            return null;

        if (mark.TerritoryId != here)
            return zoneEntry.TravelTo(mark.TerritoryId) is not { } travel ? null
                : new(_LF("Going to {0}", TerritoryData.GetNameAndId(mark.TerritoryId))) { Tasks = [travel] };

        int left = hunt.KillsLeft(mark);
        return new(_LF("Hunting {0}", mark.Name))
        {
            Tasks = [new HuntStep.Task(mark, CreateRoute(mark)), new Combat.Recheck()],
            Count = () => left - hunt.KillsLeft(mark),
            // One that kills the player would otherwise be tried all night.
            Ended = ok =>
            {
                if (!ok)
                    sightings.NoteMissing(mark.TerritoryId, mark.NameId);
            },
        };
    }

    // The bill's area is a name on the map. Quest steps show which places in a zone can be reached.
    private HuntRoute CreateRoute(HuntFunctions.Mark mark)
    {
        Vector3 own = objectTable[0]?.Position ?? Vector3.Zero;
        List<Vector3> zone =
        [
            .. questRegistry.AllQuests.SelectMany(x => x.AllSteps())
                .Where(x => x.Step.TerritoryId == mark.TerritoryId && x.Step.Position != null)
                .Select(x => x.Step.Position!.Value),
        ];
        Vector3 from = own;
        if (hunt.FindArea(mark) is { } area)
        {
            Vector3 name = new(area.X, 0, area.Y);
            from = zone.Count == 0 ? name : name with { Y = zone.MinBy(x => HuntRoute.Flat(x, name)).Y };
            zone.Insert(0, from);
        }

        return HuntRoute.Create(sightings.Get(mark.TerritoryId, mark.NameId), from, zone);
    }

    private IEnumerable<HuntFunctions.Mark> Marks()
    {
        int level = JobLeveling.LevelOf(JobLeveling.CurrentJob);
        return hunt.OpenMarks().Where(x => !x.IsFate &&
            !sightings.IsMissing(x.TerritoryId, x.NameId) && IsStrongEnough(level, x.TerritoryId) && zoneEntry.CanEnter(x.TerritoryId));
    }

    internal static bool IsStrongEnough(int level, uint territoryId) =>
        FateZones.All.FirstOrDefault(x => x.TerritoryId == territoryId) is not { TerritoryId: > 0 } zone || level >= zone.From;

    private (uint Expansion, HuntBoards.Board Board)? NextBoard(out bool loading)
    {
        loading = false;
        foreach (uint expansion in hunt.NewBills.Select(hunt.ExpansionOf).OfType<uint>().Distinct())
        {
            if (_triedBoards.TryGetValue((CharacterRun.CurrentId ?? 0, expansion), out DateTime at) && DateTime.Now - at < BoardWait)
                continue;
            HuntBoards.Board? board = boards.Find(expansion, out loading);
            if (loading)
                return null;
            if (board != null)
                return (expansion, board);
        }

        return null;
    }
}
