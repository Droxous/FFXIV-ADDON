// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller;

// Where to walk when none of the enemies a step wants are near: around the spot, then farther out.
internal sealed class EnemySearch(Vector3 center)
{
    // They come back after a while, so a short wait is often enough.
    internal static readonly TimeSpan Wait = TimeSpan.FromSeconds(8);
    private const float Near = 40;
    private const float Far = 80;

    private readonly List<Vector3> _places = [.. Ring(center, Near, 4), .. Ring(center, Far, 8), center];
    private int _next;
    private DateTime? _aloneSince;

    public bool IsWalking { get; set; }

    public Vector3? Next(bool isAlone, DateTime now)
    {
        if (!isAlone)
        {
            _aloneSince = null;
            return null;
        }

        _aloneSince ??= now;
        if (now - _aloneSince < Wait)
            return null;

        _aloneSince = null;
        return _places[_next++ % _places.Count];
    }

    private static IEnumerable<Vector3> Ring(Vector3 center, float radius, int count) =>
        Enumerable.Range(0, count).Select(x => center + radius *
            new Vector3(MathF.Cos(x * MathF.Tau / count), 0, MathF.Sin(x * MathF.Tau / count)));
}
