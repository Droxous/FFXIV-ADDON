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
    // Something on the side, which is no failure of the goal.
    public bool IsExtra { get; init; }
    public Action<bool>? Ended { get; init; }
    // Another plugin that gets nowhere is stopped after this.
    public TimeSpan Limit { get; init; } = TimeSpan.FromHours(3);
    // Whether a round that was cut short still brought something.
    public Func<bool>? GotSome { get; init; }
    // How much of the goal's count the round finished.
    public Func<int> Count { get; init; } = () => 0;
}
