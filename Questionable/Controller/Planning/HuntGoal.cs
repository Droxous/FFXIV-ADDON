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
    MobRoutes routes,
    ZoneEntry zoneEntry,
    IClientState clientState) : IGoalRunner
{
    private static readonly TimeSpan BoardWait = TimeSpan.FromHours(2);
    private readonly Dictionary<(ulong Character, uint Expansion), DateTime> _triedBoards = [];

    public EGoal Kind => EGoal.Hunts;

    public GoalCheck Check(PlanGoal goal)
    {
        if (CombatController.CantFight(JobLeveling.CurrentJob))
            return GoalCheck.Blocked(CombatController.CantFightMessage.Shown);
        // Looking for a board can start a search, so it comes last.
        if (Marks().Any() || NextBoard(out bool loading) != null || loading)
            return GoalCheck.Ready;
        return hunt.OpenMarks().Count > 0
            ? GoalCheck.Blocked(_L("The marks that are left weren't found, need a FATE, or are too strong or too far away."))
            : GoalCheck.Done(_L("No mark bills left"), GameResets.DailyLocal);
    }

    public bool HasWorkHere(PlanGoal goal) =>
        NextBoard(out bool loading) == null && !loading && Marks().Any(x => x.TerritoryId == clientState.TerritoryType);

    public IEnumerable<uint> NextZones(PlanGoal goal) => ZoneEntry.HereFirst(Marks().Select(x => x.TerritoryId), clientState.TerritoryType);

    public GoalRound? CreateRound(PlanGoal goal)
    {
        if (NextBoard(out bool loading) is { } next)
        {
            _triedBoards[(CharacterRun.CurrentId ?? 0, next.Expansion)] = DateTime.Now;
            int bills = hunt.Bills.Count;
            return new(_L("Taking mark bills"))
            {
                IsStep = true,
                Proof = GoalRound.Need(() => hunt.Bills.Count > bills, _L("the board gave no mark bill")),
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
        if (Marks().OrderByDescending(x => x.TerritoryId == here).ThenBy(x => x.TerritoryId)
                .ThenBy(x => x.TerritoryId == here ? routes.Distance(here, x.NameId, hunt.FindArea(x)) : 0).FirstOrDefault() is not { } mark)
            return null;

        if (mark.TerritoryId != here)
            return zoneEntry.RoundTo(mark.TerritoryId);

        int left = hunt.KillsLeft(mark);
        return new(_LF("Hunting {0}", mark.Name))
        {
            Tasks = [new HuntStep.Task(mark, routes.Create(mark.TerritoryId, mark.NameId, hunt.FindArea(mark))), new Combat.Recheck()],
            Count = () => left - hunt.KillsLeft(mark),
            // One that kills the player would otherwise be tried all night.
            Ended = ok =>
            {
                if (!ok)
                    sightings.NoteMissing(mark.TerritoryId, mark.NameId);
            },
        };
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
