namespace Questionable.Controller.Recovery;

// Writes down the way the player walks.
internal sealed class WayNotes
{
    internal const float Spacing = 1.5f;
    // Farther at once was a teleport.
    internal const float MaxGap = 30;
    private const int MaxPoints = 400;

    private readonly List<ShownPoint> _points = [];
    private uint _territoryId;
    private Vector3? _last;
    private bool _afloat;
    private bool _jumping;

    public uint TerritoryId => _territoryId;

    public void Add(uint territoryId, Vector3 position, bool afloat, bool jumping)
    {
        if (territoryId != _territoryId || _last is { } last && Vector3.Distance(last, position) > MaxGap)
        {
            _points.Clear();
            _last = null;
            _jumping = false;
        }

        _territoryId = territoryId;
        // Routes fly by themselves, so only where it ends counts.
        if (afloat)
        {
            _points.Clear();
            _points.Add(ShownPoint.From(position));
        }
        else if (jumping)
        {
            if (!_jumping && !_afloat && _last is { } takeOff)
            {
                if (_points.Count > 0 && Vector3.Distance(_points[^1].At, takeOff) < 0.1f)
                    _points.RemoveAt(_points.Count - 1);
                _points.Add(ShownPoint.From(takeOff, jump: true));
            }
        }
        else if (_points.Count == 0 || _jumping || Vector3.Distance(_points[^1].At, position) >= Spacing)
            AddPoint(position);

        _afloat = afloat;
        _jumping = jumping && !afloat;
        _last = position;
    }

    private void AddPoint(Vector3 position)
    {
        // Back where it was before: the loop isn't part of the way.
        if (_points.FindIndex(x => Vector3.Distance(x.At, position) < 1) is >= 0 and var loop)
            _points.RemoveRange(loop, _points.Count - loop);
        _points.Add(ShownPoint.From(position));
        if (_points.Count > MaxPoints)
            _points.RemoveAt(0);
    }

    // Up to where the player stands now.
    public IReadOnlyList<ShownPoint> Copy() =>
        _last is { } last && !_jumping && _points.Count > 0 && Vector3.Distance(_points[^1].At, last) >= 0.3f ? [.. _points, ShownPoint.From(last)] : [.. _points];
}
