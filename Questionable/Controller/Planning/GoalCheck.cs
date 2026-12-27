// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Planning;

// Whether a goal can run now. Until: when a finished or waiting goal has something to do again.
internal readonly record struct GoalCheck(GoalCheck.EState State, string? Note = null, DateTime? Until = null, bool IsWait = false)
{
    internal enum EState
    {
        Ready,
        Done,
        Blocked,
    }

    public static GoalCheck Ready => new(EState.Ready);
    public static GoalCheck Done(string? note = null, DateTime? until = null) => new(EState.Done, note, until);
    public static GoalCheck Blocked(string note, DateTime? until = null) => new(EState.Blocked, note, until);
    // Nothing is wrong, its time just hasn't come.
    public static GoalCheck Wait(string note, DateTime until) => new(EState.Blocked, note, until, IsWait: true);
}
