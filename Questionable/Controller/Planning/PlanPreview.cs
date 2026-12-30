using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// What the plan is going to do, in which order, about how long it takes and where it will probably stop.
[RegisterSingleton]
internal sealed class PlanPreview(Planner planner, WorkTimes times, Configuration configuration)
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(30);

    internal enum EState
    {
        Goes,
        Done,
        Waits,
        Stops,
    }

    // Time: null when it has never been measured.
    internal sealed record Line(string Goal, EState State, string? Text, string? Stop, TimeSpan? Time);

    internal sealed record Result(IReadOnlyList<Line> Lines, TimeSpan Total, bool IsComplete);

    private DateTime _nextLook;
    private Result? _result;

    public void Refresh() => _nextLook = DateTime.MinValue;

    // Looking at every goal takes a moment.
    public Result Look()
    {
        DateTime now = DateTime.Now;
        if (_result != null && now < _nextLook)
            return _result;

        _nextLook = now + LookEvery;
        planner.Forget();
        return _result = SumUp([.. configuration.Plan.Goals.Where(x => x.Enabled).Select(Look)], configuration.Plan.StopAfterHours);
    }

    // Complete: the time of everything that goes is known.
    internal static Result SumUp(IReadOnlyList<Line> lines, int stopAfterHours)
    {
        TimeSpan total = TimeSpan.FromMinutes(lines.Sum(x => x.Time?.TotalMinutes ?? 0));
        bool complete = lines.All(x => x.State != EState.Goes || x.Time != null);
        return stopAfterHours > 0 && total >= TimeSpan.FromHours(stopAfterHours) ? new(lines, TimeSpan.FromHours(stopAfterHours), IsComplete: true) : new(lines, total, complete);
    }

    private Line Look(PlanGoal goal)
    {
        string name = GoalNames.Of(goal);
        GoalCheck check = planner.Check(goal);
        if (check.State == GoalCheck.EState.Done)
            return new(name, EState.Done, check.Note, null, null);
        if (check.State == GoalCheck.EState.Blocked)
            return new(name, check.IsWait ? EState.Waits : EState.Stops, null, check.Note, null);

        GoalOutlook? outlook = planner.Look(goal);
        return new(name, EState.Goes, outlook?.Text, outlook?.Stop, TimeOf(goal, outlook));
    }

    private TimeSpan? TimeOf(PlanGoal goal, GoalOutlook? outlook)
    {
        TimeSpan? time = goal.Count > 0 ? times.Of(WorkTimes.RoundOf(goal), goal.Count)
            : outlook is { Work.Count: > 0 } ? Sum(outlook.Work.Select(x => times.Of(x.Key, x.Amount)))
            : times.Of(WorkTimes.WholeOf(goal));
        return Limit(time, goal.Kind == EGoal.Command ? 0 : goal.Minutes) ?? (goal.Kind == EGoal.Command ? TimeSpan.FromMinutes(goal.Minutes) : null);
    }

    internal static TimeSpan? Sum(IEnumerable<TimeSpan?> times)
    {
        TimeSpan sum = TimeSpan.Zero;
        foreach (TimeSpan? time in times)
        {
            if (time == null)
                return null;
            sum += time.Value;
        }

        return sum;
    }

    internal static TimeSpan? Limit(TimeSpan? time, int minutes) =>
        minutes > 0 && (time == null || time > TimeSpan.FromMinutes(minutes)) ? TimeSpan.FromMinutes(minutes) : time;
}
