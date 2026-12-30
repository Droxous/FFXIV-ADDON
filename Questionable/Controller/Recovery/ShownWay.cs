namespace Questionable.Controller.Recovery;

// The way on foot that the player took to a place. A single point is where a flight landed.
internal sealed record ShownWay(IReadOnlyList<ShownPoint> Points, int Failures = 0)
{
    internal const float JoinRange = 3;
    internal const float EndRange = 1.5f;
    // From this close, the start of the way would be a detour.
    internal const float CloseRange = 15;

    // The point to go on from, the number of points at the end of the way, or -1 when the way isn't near.
    public int Join(Vector3 position)
    {
        int nearest = -1;
        for (int i = 0; i < Points.Count; i++)
            if (Vector3.Distance(position, Points[i].At) is var distance && distance <= JoinRange &&
                (nearest < 0 || distance <= Vector3.Distance(position, Points[nearest].At)))
                nearest = i;
        return nearest == Points.Count - 1 && Vector3.Distance(position, Points[nearest].At) <= EndRange ? Points.Count : nearest;
    }

    public bool EndsNear(Vector3 position) =>
        Vector3.Distance(position, Points[^1].At) <= CloseRange && MathF.Abs(position.Y - Points[^1].Y) <= JoinRange;

    public int NextJump(int from)
    {
        for (int i = Math.Max(0, from); i < Points.Count; i++)
            if (Points[i].Jump)
                return i;
        return -1;
    }
}
