// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// How often the fight of a quest had to be started again.
[RegisterSingleton]
internal sealed class LostFights
{
    internal const int Max = 4;

    private (ElementId Quest, int Sequence)? _fight;
    private int _count;

    public int Count(ElementId? quest, int sequence) => _fight is { } fight && fight.Quest == quest && fight.Sequence == sequence ? _count : 0;

    public int Add(ElementId quest, int sequence)
    {
        _count = Count(quest, sequence) + 1;
        _fight = (quest, sequence);
        return _count;
    }
}
