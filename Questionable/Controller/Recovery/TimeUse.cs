// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Where the time of a run goes, to see what is worth making faster.
internal sealed class TimeUse
{
    internal readonly record struct State(bool Retries, bool InDuty, bool Loads, bool Fights, bool Moves, bool Busy);

    // Waits: the steps it stood still in, with the time they took.
    internal sealed record Spent(IReadOnlyDictionary<ETimeUse, TimeSpan> Times, IReadOnlyDictionary<string, TimeSpan> Waits);

    private const int WaitsShown = 6;
    // A game that hangs, or a break between two runs.
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(5);

    private readonly Dictionary<ETimeUse, TimeSpan> _times = [];
    private readonly Dictionary<string, TimeSpan> _waits = new(StringComparer.Ordinal);
    private DateTime? _last;

    public Spent Total => new(new Dictionary<ETimeUse, TimeSpan>(_times), new Dictionary<string, TimeSpan>(_waits, StringComparer.Ordinal));

    public void Clear()
    {
        _times.Clear();
        _waits.Clear();
        _last = null;
    }

    public void Add(DateTime now, State state, string step)
    {
        TimeSpan passed = _last is { } last ? now - last : TimeSpan.Zero;
        _last = now;
        if (passed <= TimeSpan.Zero || passed > MaxGap)
            return;

        ETimeUse use = Of(state);
        _times[use] = _times.GetValueOrDefault(use) + passed;
        if (use == ETimeUse.Waiting)
            _waits[step] = _waits.GetValueOrDefault(step) + passed;
    }

    internal static ETimeUse Of(State state) =>
        state.Retries ? ETimeUse.Retries
        : state.InDuty ? ETimeUse.Duties
        : state.Loads ? ETimeUse.Loading
        : state.Fights ? ETimeUse.Fights
        : state.Moves ? ETimeUse.Travel
        : state.Busy ? ETimeUse.Work
        : ETimeUse.Waiting;

    // The largest first. What rounds to nothing is left out.
    internal static IReadOnlyList<(ETimeUse Use, int Percent)> Shares(Spent spent)
    {
        double all = spent.Times.Values.Sum(x => x.TotalSeconds);
        return all <= 0 ? [] :
        [
            .. spent.Times.OrderByDescending(x => x.Value)
                .Select(x => (x.Key, (int)Math.Round(x.Value.TotalSeconds / all * 100)))
                .Where(x => x.Item2 > 0),
        ];
    }

    // For the problem report.
    internal static string Describe(Spent spent) => string.Create(CultureInfo.InvariantCulture,
        $"{string.Join(", ", Shares(spent).Select(x => string.Create(CultureInfo.InvariantCulture, $"{x.Use} {x.Percent}%")))}; waited longest in: {string.Join(", ", spent.Waits
            .OrderByDescending(x => x.Value).Take(WaitsShown).Select(x => string.Create(CultureInfo.InvariantCulture, $"{x.Key} {x.Value.TotalMinutes:0.0} min")))}");
}
