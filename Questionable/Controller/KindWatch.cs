// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller;

// The game marks the enemies a quest still wants. Without the marker up close, that kind is done, whatever the route expects.
internal sealed class KindWatch
{
    // Markers are there long before this, and take a moment to go after the last kill.
    internal const float Range = 30f;
    internal static readonly TimeSpan ForTwo = TimeSpan.FromSeconds(1.5);
    internal static readonly TimeSpan ForOne = TimeSpan.FromSeconds(4);

    private readonly Dictionary<uint, Dictionary<ulong, DateTime>> _unmarked = [];
    private readonly HashSet<uint> _done = [];

    public void Begin()
    {
        _unmarked.Clear();
        _done.Clear();
    }

    // True once, when the kind has just turned out to be done.
    public bool See(uint kind, ulong enemy, bool marked, DateTime now)
    {
        if (marked)
        {
            _unmarked.Remove(kind);
            _done.Remove(kind);
            return false;
        }

        if (!_unmarked.TryGetValue(kind, out Dictionary<ulong, DateTime>? seen))
            _unmarked[kind] = seen = [];
        seen.TryAdd(enemy, now);
        return (seen.Values.Any(x => now - x >= ForOne) || seen.Values.Count(x => now - x >= ForTwo) >= 2) && _done.Add(kind);
    }

    public bool IsDone(uint kind) => _done.Contains(kind);
}
