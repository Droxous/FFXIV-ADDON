// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Planning;

// One piece of work for a goal: either tasks to queue, or a run to start.
internal sealed record GoalRound(string Label)
{
    public IReadOnlyList<ITask> Tasks { get; init; } = [];
    public Action? StartRun { get; init; }
    // For a run: whether it did what it was for. Without it, the way the run stopped tells.
    public Func<bool>? IsDone { get; init; }
    // Looks at the game after the tasks: null when they brought what they were for, otherwise what is missing.
    public Func<string?>? Proof { get; init; }
    // Only the way to the goal, such as another zone or job. It says nothing about whether the goal itself works.
    public bool IsStep { get; init; }
    // Whether this works isn't known yet, so a failure says nothing about the goal.
    public bool IsTrial { get; init; }
    // It leaves the zone or waits, so another goal with something to do here can go first.
    public bool CanYield { get; init; }
    // Something on the side, which is no failure of the goal.
    public bool IsExtra { get; init; }
    public Action<bool>? Ended { get; init; }
    // Another plugin that gets nowhere is stopped after this.
    public TimeSpan Limit { get; init; } = TimeSpan.FromHours(3);
    // Whether a round that was cut short still brought something.
    public Func<bool>? GotSome { get; init; }
    // How much of the goal's count the round finished.
    public Func<int> Count { get; init; } = () => 0;

    internal static Func<string?> Need(Func<bool> isThere, string missing) => () => isThere() ? null : missing;
    internal static Func<string?> Gained(uint itemId, int before) =>
        Need(() => Inventory.Count(itemId) > before, _LF("no more {0} in the bags than before", Svc.Data.ItemName(itemId)));
}
