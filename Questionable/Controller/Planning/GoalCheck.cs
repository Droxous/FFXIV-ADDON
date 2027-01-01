namespace Questionable.Controller.Planning;

// Whether a goal can run now. Until: when a finished or waiting goal has something to do again.
internal readonly record struct GoalCheck(GoalCheck.EState State, string? Note = null, DateTime? Until = null, bool IsWait = false, bool IsShort = false)
{
    internal enum EState
    {
        Ready,
        Done,
        Blocked,
    }

    private static readonly TimeSpan Soon = TimeSpan.FromMinutes(30);

    // Without a time, a missing plugin or a low level can take the whole night. Full bags only hold a goal up for a moment.
    public bool IsSoon(DateTime now) => State == EState.Ready || State == EState.Blocked && (IsShort || Until <= now + Soon);

    public static GoalCheck Ready => new(EState.Ready);
    public static GoalCheck Done(string? note = null, DateTime? until = null) => new(EState.Done, note, until);
    public static GoalCheck Blocked(string note, DateTime? until = null) => new(EState.Blocked, note, until);
    public static GoalCheck FullBags => new(EState.Blocked, _L("Your inventory is nearly full."), IsShort: true);
    // Nothing is wrong, its time just hasn't come.
    public static GoalCheck Wait(string note, DateTime until) => new(EState.Blocked, note, until, IsWait: true);
}
