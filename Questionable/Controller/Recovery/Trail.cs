// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Where the character just walked, which is the one way out of a corner that surely works, and where it got caught.
[RegisterSingleton]
internal sealed class Trail(TimeProvider? timeProvider = null)
{
    internal const float Spacing = 1;
    internal const float FirstWayBack = 4;
    // Anything longer was a teleport, a jump or a fall.
    internal const float MaxGap = 3;
    internal const float SamePlace = 8;
    internal static readonly TimeSpan CaughtMemory = TimeSpan.FromMinutes(10);
    private const int MaxPoints = 60;

    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
    private readonly List<Vector3> _points = [];
    private readonly List<(uint TerritoryId, Vector3 Position, long At)> _caught = [];
    private uint _territoryId;
    private bool _afloat;

    public void Add(uint territoryId, Vector3 position, bool afloat)
    {
        if (territoryId != _territoryId || afloat != _afloat)
            _points.Clear();
        _territoryId = territoryId;
        _afloat = afloat;

        if (_points.Count > 0)
        {
            Vector3 step = position - _points[^1];
            float distance = step.Length();
            if (distance < Spacing)
                return;
            // Running back and forth isn't worth repeating.
            if (_points.FindIndex(x => Vector3.Distance(x, position) < Spacing) is >= 0 and var loop)
                _points.RemoveRange(loop, _points.Count - loop);
            // Nobody can walk back up a ledge.
            else if (distance > MaxGap || !afloat && MathF.Abs(step.Y) > new Vector2(step.X, step.Z).Length())
                _points.Clear();
        }

        _points.Add(position);
        if (_points.Count > MaxPoints)
            _points.RemoveAt(0);
    }

    // Empty when it isn't known how the character got here.
    public Vector3[] Back(uint territoryId, Vector3 position, float distance)
    {
        if (territoryId != _territoryId || _points.Count == 0 || Vector3.Distance(position, _points[^1]) > MaxGap)
            return [];

        List<Vector3> way = [];
        for (int i = _points.Count - 1; i >= 0; i--)
        {
            if (Vector3.Distance(position, _points[i]) < Spacing / 2)
                continue;
            way.Add(_points[i]);
            if (Vector3.Distance(position, _points[i]) >= distance)
                break;
        }

        return [.. way];
    }

    // After a teleport or a fall: some free ground behind the character instead.
    internal static Vector3[] Behind(Vector3 position, float rotation, Func<Vector3, Vector3?> floor, Func<Vector3, Vector3, bool> isClear)
    {
        foreach (int turn in (int[])[180, 135, 225, 90, 270])
        {
            (float sin, float cos) = MathF.SinCos(rotation + turn * MathF.PI / 180);
            Vector3 spot = position + new Vector3(sin * MaxGap, 0, cos * MaxGap);
            if (floor(spot) is { } ground && MathF.Abs(ground.Y - position.Y) <= 1 &&
                Vector2.Distance(new(ground.X, ground.Z), new(spot.X, spot.Z)) <= Spacing && isClear(position, ground))
                return [ground];
        }

        return [];
    }

    // How often that happened here lately, also on the way to somewhere else.
    public int Caught(uint territoryId, Vector3 position)
    {
        _caught.RemoveAll(x => _clock.GetElapsedTime(x.At) > CaughtMemory);
        int before = _caught.Count(x => x.TerritoryId == territoryId && Vector3.Distance(x.Position, position) < SamePlace);
        _caught.Add((territoryId, position, _clock.GetTimestamp()));
        return before;
    }
}
