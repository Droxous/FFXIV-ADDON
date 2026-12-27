// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Notices a step that keeps being planned again without getting anywhere.
internal sealed class RedoCounter
{
    internal const int MaxTimes = 15;
    internal static readonly TimeSpan Within = TimeSpan.FromMinutes(30);

    private readonly Queue<DateTime> _times = [];
    private (ElementId Quest, byte Sequence, int Step)? _at;

    // True once the step was planned again too often.
    public bool Add(ElementId quest, byte sequence, int step, DateTime now)
    {
        if (_at != (quest, sequence, step))
        {
            _at = (quest, sequence, step);
            _times.Clear();
        }

        _times.Enqueue(now);
        while (_times.TryPeek(out DateTime first) && now - first > Within)
            _times.Dequeue();
        if (_times.Count <= MaxTimes)
            return false;

        _times.Clear();
        return true;
    }
}
