// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Movement;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// The Gold Saucer's lotteries: Mini Cactpot every day, and Jumbo Cactpot every week.
[RegisterSingleton<IGoalRunner, CactpotGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class CactpotGoal(ZoneEntry zoneEntry, RunLog runLog) : IGoalRunner
{
    private const uint GoldSaucer = 144;
    private const int JapanOffset = 9;
    private static readonly Vector3 MiniBroker = new(-49.28f, 1.6f, 22.22f);
    private static readonly Vector3 JumboBroker = new(122.86f, 12.99f, -9.37f);
    private static readonly Vector3 Cashier = new(126.42f, 12.95f, -20.25f);

    // Until when each character is done.
    private readonly Dictionary<ulong, DateTime> _mini = [];
    private readonly Dictionary<ulong, DateTime> _jumbo = [];

    public EGoal Kind => EGoal.Cactpot;

    private static ulong Character => CharacterRun.CurrentId ?? 0;

    private static bool IsDue(Dictionary<ulong, DateTime> done) => DateTime.Now >= done.GetValueOrDefault(Character);

    public GoalCheck Check(PlanGoal goal) =>
        !zoneEntry.CanEnter(GoldSaucer) ? GoalCheck.Blocked(_L("You haven't been to the Gold Saucer yet."))
        : IsDue(_mini) || IsDue(_jumbo) ? GoalCheck.Ready
        : GoalCheck.Done(_L("No tickets left"), Earlier(_mini[Character], _jumbo[Character]));

    public IEnumerable<uint> NextZones(PlanGoal goal) => [GoldSaucer];

    public GoalRound CreateRound(PlanGoal goal)
    {
        ulong character = Character;
        uint mgp = Mgp;
        if (IsDue(_mini))
            return new(_L("Mini Cactpot"))
            {
                Tasks = [new Travel.Task(GoldSaucer, MiniBroker, MiniCactpot.Broker), new MiniCactpot.Task()],
                Ended = ok =>
                {
                    if (!ok)
                        return;
                    _mini[character] = GameResets.DailyLocal;
                    NoteUnplayed(mgp, _L("No Mini Cactpot ticket was played. That's fine if you used up today's yourself; otherwise the broker's windows weren't as expected."));
                },
                Count = () => 1,
            };

        DateTime until = NextDrawing(DateTime.UtcNow, Svc.PlayerState.HomeWorld.ValueNullable?.DataCenter.ValueNullable?.Region.RowId ?? 0)
            .ToLocalTime().AddMinutes(5);
        return new(_L("Jumbo Cactpot"))
        {
            Tasks =
            [
                new Travel.Task(GoldSaucer, Cashier, JumboCactpot.Cashier), new JumboCactpot.Task(JumboCactpot.Cashier),
                new Travel.Task(GoldSaucer, JumboBroker, JumboCactpot.Broker), new JumboCactpot.Task(JumboCactpot.Broker),
            ],
            Ended = ok =>
            {
                if (!ok)
                    return;
                _jumbo[character] = until;
                NoteUnplayed(mgp, _L("No Jumbo Cactpot ticket was bought. That's fine if you bought this week's yourself; otherwise the broker's windows weren't as expected."));
            },
            Count = () => 1,
        };
    }

    // Tickets cost MGP and every Mini Cactpot pays some, so it always changes.
    private void NoteUnplayed(uint before, string text)
    {
        if (Mgp == before)
            runLog.Add(ERunEvent.Skipped, text);
    }

    private static unsafe uint Mgp => InventoryManager.Instance()->GetGoldSaucerCoin();

    private static DateTime Earlier(DateTime a, DateTime b) => a < b ? a : b;

    // Every region draws at another time. Japanese time: Saturday 21:00 in Japan, 18:00 in Oceania, Sunday 4:00 in Europe, 11:00 in America.
    internal static DateTime NextDrawing(DateTime utcNow, uint region)
    {
        (DayOfWeek day, int hour) = region switch
        {
            2 or 7 => (DayOfWeek.Sunday, 11),
            3 => (DayOfWeek.Sunday, 4),
            4 => (DayOfWeek.Saturday, 18),
            _ => (DayOfWeek.Saturday, 21),
        };
        DateTime now = utcNow.AddHours(JapanOffset);
        DateTime drawing = now.Date.AddDays((day - now.DayOfWeek + 7) % 7).AddHours(hour);
        return (drawing > now ? drawing : drawing.AddDays(7)).AddHours(-JapanOffset);
    }
}
