// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Movement;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Fills the week's Wondrous Tails journal with duties that can be run alone, and hands it in.
[RegisterSingleton<IGoalRunner, WondrousTailsGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class WondrousTailsGoal(
    BingoBook book,
    DutyRuns dutyRuns,
    TerritoryData territoryData,
    ZoneEntry zoneEntry,
    IQuestGameState gameState,
    Configuration configuration) : IGoalRunner
{
    // Keeping Up with the Aliapohs.
    private const ushort UnlockQuest = 2392;
    private const int NeededLevel = 60;
    private readonly Dictionary<ulong, DateTime> _noBook = [];
    private readonly HashSet<uint> _didNotCount = [];

    public EGoal Kind => EGoal.WondrousTails;

    public void Begin() => _didNotCount.Clear();

    public GoalCheck Check(PlanGoal goal)
    {
        if (!gameState.IsQuestComplete(UnlockQuest))
            return GoalCheck.Blocked(_L("Do the quest \"Keeping Up with the Aliapohs\" in Idyllshire first."));
        if (!zoneEntry.CanEnter(BingoNpc.TerritoryId))
            return GoalCheck.Blocked(_L("You need to be attuned to the aetheryte in Idyllshire."));

        if (!BingoBook.HasBook)
            return _noBook.TryGetValue(CharacterRun.CurrentId ?? 0, out DateTime until) && DateTime.Now < until
                ? GoalCheck.Done(_L("All done for this week"), until)
                : JobLeveling.LevelOf(JobLeveling.CurrentJob) < NeededLevel
                    ? GoalCheck.Blocked(_LF("Khloe only talks to jobs from level {0}.", NeededLevel))
                    : GoalCheck.Ready;
        if (BingoBook.Stickers >= BingoBook.Full || BingoBook.Claimable.Count > 0)
            return GoalCheck.Ready;
        if (CombatController.CantFight(JobLeveling.CurrentJob))
            return GoalCheck.Blocked(CombatController.CantFightMessage.Shown);
        return FindDuty() != null
            ? GoalCheck.Ready
            : GoalCheck.Blocked(configuration.Duties.RunUnsynced
                ? _LF("{0} of {1} stickers. The duties that are left can't be done alone.", BingoBook.Stickers, BingoBook.Full)
                : _LF("{0} of {1} stickers. More of the duties can be done with unsynced runs, which the duty settings allow.", BingoBook.Stickers, BingoBook.Full));
    }

    public IEnumerable<uint> NextZones(PlanGoal goal) =>
        !BingoBook.HasBook || BingoBook.Stickers >= BingoBook.Full ? [BingoNpc.TerritoryId]
        : FindDuty() is { } duty ? [duty.TerritoryId]
        : [];

    public GoalRound? CreateRound(PlanGoal goal)
    {
        ITask[] visit = [new Travel.Task(BingoNpc.TerritoryId, BingoNpc.Position, BingoNpc.DataId), new MountStep.UnmountTask()];
        if (!BingoBook.HasBook)
            return new(_L("Getting a Wondrous Tails journal"))
            {
                Tasks = [.. visit, new BingoNpc.Task(HandsIn: false)],
                IsStep = true,
                Ended = ok =>
                {
                    // Khloe has one for each week.
                    if (ok && !BingoBook.HasBook)
                        _noBook[CharacterRun.CurrentId ?? 0] = GameResets.WeeklyLocal;
                },
            };

        if (BingoBook.Stickers >= BingoBook.Full)
            return new(_L("Handing in the Wondrous Tails journal"))
            {
                Tasks = [.. visit, new BingoNpc.Task(HandsIn: true)],
                Count = () => BingoBook.HasBook && BingoBook.Stickers >= BingoBook.Full ? 0 : 1,
            };

        int stickers = BingoBook.Stickers;
        if (BingoBook.Claimable.Count > 0)
            return new(_L("Taking stickers")) { Tasks = [new MountStep.UnmountTask(), new BingoStickers.Task()], Count = () => BingoBook.Stickers > stickers ? 1 : 0 };

        if (FindDuty() is not { } duty)
            return null;

        return new(_LF("{0} ({1} of {2} stickers)", duty.Name, stickers, BingoBook.Full))
        {
            Tasks = dutyRuns.Tasks(duty),
            Proof = GoalRound.Need(() => BingoBook.Claimable.Count > 0, _L("it brought no sticker")),
            Ended = _ =>
            {
                if (BingoBook.Claimable.Count == 0)
                    _didNotCount.Add(duty.Id);
            },
        };
    }

    // The easiest one takes the least time.
    private TerritoryData.CfcData? FindDuty()
    {
        List<BingoBook.Order> orders = book.Open();
        return territoryData.AllCfcs.Where(x => !_didNotCount.Contains(x.Id) && orders.Exists(y => book.Counts(y, x)))
            .OrderBy(x => x.RequiredLevel).ThenBy(x => x.RequiredItemLevel).FirstOrDefault(dutyRuns.CanRun);
    }
}
