// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// How long a quest has been at the same part, without the time it had good reasons to be.
internal sealed class SequenceWatch
{
    internal static readonly TimeSpan Limit = TimeSpan.FromMinutes(12);
    // The game moves a quest on within seconds of its last step, and the last steps are done once more before this.
    internal static readonly TimeSpan FinishedLimit = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(5);

    private (ElementId Quest, byte Sequence)? _part;
    private TimeSpan _spent;
    private TimeSpan _finished;
    private DateTime _last;

    public bool Update((ElementId Quest, byte Sequence) part, bool finished, bool paused, DateTime now)
    {
        TimeSpan passed = now - _last;
        _last = now;
        if (_part != part)
        {
            Reset();
            _part = part;
            return false;
        }

        if (!finished)
            _finished = TimeSpan.Zero;
        if (paused || passed > MaxGap)
            return false;

        _spent += passed;
        if (finished)
            _finished += passed;
        if (_spent < Limit && _finished < FinishedLimit)
            return false;

        Reset();
        return true;
    }

    public void Reset()
    {
        _part = null;
        _spent = _finished = TimeSpan.Zero;
    }
}
