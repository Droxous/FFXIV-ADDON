// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// The game doesn't tell why a fight is over. In a lost one the enemies vanish without having been defeated.
internal sealed class LossWatch
{
    private readonly HashSet<ulong> _standing = [];

    public bool IsLost => _standing.Count > 0;

    public void Begin() => _standing.Clear();

    public void See(ulong enemy, bool dead)
    {
        if (dead)
            _standing.Remove(enemy);
        else
            _standing.Add(enemy);
    }
}
