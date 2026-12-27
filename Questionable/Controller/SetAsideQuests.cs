namespace Questionable.Controller;

internal static class SetAsideQuests
{
    private static readonly Dictionary<ElementId, byte> Quests = [];
    private static readonly HashSet<ElementId> FailedQuests = [];
    private static readonly HashSet<ElementId> TooHighQuests = [];

    public static IReadOnlyDictionary<ElementId, byte> All => Quests;

    // The ones that hit a problem rather than wait on a duty; they get another try.
    public static IReadOnlySet<ElementId> Failed => FailedQuests;

    // The ones that need a higher level first.
    public static IReadOnlySet<ElementId> TooHigh => TooHighQuests;

    // A duty that waits for the player.
    public static bool HasDuties => Quests.Count > FailedQuests.Count + TooHighQuests.Count;

    public static void Add(ElementId questId, byte sequence)
    {
        Quests[questId] = sequence;
        FailedQuests.Remove(questId);
        TooHighQuests.Remove(questId);
    }

    public static void AddTooHigh(ElementId questId, byte sequence)
    {
        Add(questId, sequence);
        TooHighQuests.Add(questId);
    }

    public static void AddFailed(ElementId questId, byte sequence)
    {
        Quests[questId] = sequence;
        TooHighQuests.Remove(questId);
        FailedQuests.Add(questId);
    }

    public static bool Remove(ElementId questId)
    {
        FailedQuests.Remove(questId);
        TooHighQuests.Remove(questId);
        return Quests.Remove(questId);
    }

    public static void Clear()
    {
        Quests.Clear();
        FailedQuests.Clear();
        TooHighQuests.Clear();
    }

    public static void ReleaseTooHigh(Func<ElementId, bool> isStillTooHigh)
    {
        foreach (ElementId questId in TooHighQuests.Where(x => !isStillTooHigh(x)).ToList())
            Remove(questId);
    }

    public static void ReleaseFailed()
    {
        foreach (ElementId questId in FailedQuests.ToList())
            Remove(questId);
    }

    public static int Prune(Func<ElementId, byte> sequenceOf)
    {
        foreach (ElementId questId in Quests.Where(x => sequenceOf(x.Key) != x.Value).Select(x => x.Key).ToList())
            Remove(questId);
        return Quests.Count;
    }

    public static bool Contains(ElementId? questId, byte sequence) =>
        questId != null && Quests.TryGetValue(questId, out byte setAt) && setAt == sequence;
}
