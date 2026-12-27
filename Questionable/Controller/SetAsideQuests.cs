namespace Questionable.Controller;

internal static class SetAsideQuests
{
    private static readonly Dictionary<ElementId, byte> Quests = [];
    private static readonly HashSet<ElementId> FailedQuests = [];

    public static IReadOnlyDictionary<ElementId, byte> All => Quests;

    // The ones that hit a problem rather than wait on a duty; they get another try.
    public static IReadOnlySet<ElementId> Failed => FailedQuests;

    public static void Add(ElementId questId, byte sequence)
    {
        Quests[questId] = sequence;
        FailedQuests.Remove(questId);
    }

    public static void AddFailed(ElementId questId, byte sequence)
    {
        Quests[questId] = sequence;
        FailedQuests.Add(questId);
    }

    public static bool Remove(ElementId questId)
    {
        FailedQuests.Remove(questId);
        return Quests.Remove(questId);
    }

    public static void Clear()
    {
        Quests.Clear();
        FailedQuests.Clear();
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
