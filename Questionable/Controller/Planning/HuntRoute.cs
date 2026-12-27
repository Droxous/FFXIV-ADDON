// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Planning;

// The places to look for one mark. It outlives the task, which starts anew after every fight.
internal sealed class HuntRoute(IReadOnlyList<Vector3> spots)
{
    // Enemies load at about this distance.
    internal const float Spacing = 90;
    private const int MaxSpots = 60;

    public int Next { get; set; }
    public int Count => spots.Count;
    public Vector3? Current => Next < spots.Count ? spots[Next] : null;
    public DateTime StartedAt { get; } = DateTime.Now;

    // Known spots first, then the rest of the zone, always on to the nearest one.
    internal static HuntRoute Create(IReadOnlyList<Vector3> known, Vector3 from, IEnumerable<Vector3> zone)
    {
        List<Vector3> route = [];
        HashSet<Vector3> rest = [];
        foreach (Vector3 spot in zone.OrderBy(x => Flat(x, from)))
            if (known.Concat(rest).All(x => Flat(x, spot) >= Spacing))
                rest.Add(spot);

        Vector3 at = from;
        foreach (HashSet<Vector3> group in new[] { known.ToHashSet(), rest })
            while (group.Count > 0 && route.Count < MaxSpots)
            {
                at = group.MinBy(x => Flat(x, at));
                group.Remove(at);
                route.Add(at);
            }

        return new(route);
    }

    internal static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
}
