namespace Questionable.Controller.Recovery;

// Enemies that nobody gets to right now, so that others are fought first. They walk around, so it may work again later.
internal sealed class LeftOutEnemies
{
    internal static readonly TimeSpan KeepFor = TimeSpan.FromSeconds(90);

    private readonly Dictionary<ulong, DateTime> _until = [];

    public void Add(ulong enemy, DateTime now)
    {
        foreach (ulong over in _until.Where(x => x.Value <= now).Select(x => x.Key).ToList())
            _until.Remove(over);
        _until[enemy] = now + KeepFor;
    }

    public void Remove(ulong enemy) => _until.Remove(enemy);

    public void Clear() => _until.Clear();

    public bool Contains(ulong enemy, DateTime now) => _until.TryGetValue(enemy, out DateTime until) && now < until;
}
