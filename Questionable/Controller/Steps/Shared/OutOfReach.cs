// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Steps.Shared;

// Items that only vendors in places the character can't get to yet sell. The game's data doesn't say where they are.
internal sealed class OutOfReach(Func<ulong?>? character = null)
{
    // The story may have opened the way by then.
    internal static readonly TimeSpan KeepFor = TimeSpan.FromHours(6);

    private readonly Func<ulong?> _character = character ?? (() => CharacterRun.CurrentId);
    private readonly Dictionary<(ulong Character, uint ItemId), DateTime> _until = [];

    public void Add(uint itemId, DateTime now) => _until[(_character() ?? 0, itemId)] = now + KeepFor;

    public bool Contains(uint itemId, DateTime now) => _until.TryGetValue((_character() ?? 0, itemId), out DateTime until) && now < until;
}
