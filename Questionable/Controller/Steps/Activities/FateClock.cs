// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Steps.Activities;

// How long each FATE has been waited for. Doing the step over must not start the wait again.
internal sealed class FateClock(TimeSpan limit)
{
    // By then it's another try, like the next day's quest.
    private static readonly TimeSpan Forget = TimeSpan.FromHours(1);
    private readonly Dictionary<ushort, DateTime> _since = [];

    internal bool IsOver(ushort fateId, DateTime now)
    {
        if (!_since.TryGetValue(fateId, out DateTime since) || now - since > Forget)
            _since[fateId] = since = now;
        return now - since > limit;
    }

    internal void Clear(ushort fateId) => _since.Remove(fateId);
}
