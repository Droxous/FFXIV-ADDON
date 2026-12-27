// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Data;

// Class quests of crafters that want a crafted piece with materia in it. Their routes only say so in words.
internal static class MeldQuests
{
    internal const uint AnyMateria = 0;

    // Waking the Spirit
    internal static readonly QuestId Unlock = new(639);

    private static readonly Dictionary<ushort, uint> Wanted = new()
    {
        [66] = 5696, // Gatherer's Grasp Materia III
        [137] = AnyMateria,
        [142] = AnyMateria,
        [278] = AnyMateria,
        [284] = 5666, // Heavens' Eye Materia III
        [296] = AnyMateria,
        [302] = 5676, // Savage Might Materia III
        [539] = 5671, // Savage Aim Materia III
        [582] = AnyMateria,
        [591] = AnyMateria,
        [615] = AnyMateria,
        [650] = 5721, // Quicktongue Materia III
        [658] = 5631, // Piety Materia III
    };

    internal static IReadOnlyCollection<ushort> All => Wanted.Keys;

    // The materia's item, or AnyMateria.
    internal static uint? Of(ElementId? quest) =>
        quest is QuestId id && Wanted.TryGetValue(id.Value, out uint materia) ? materia : null;

    internal static bool IsStep(ElementId quest, QuestStep step) =>
        step.InteractionType == EInteractionType.WaitForManualProgress && Of(quest) != null;

    // What was crafted last before it gets the materia.
    internal static QuestStep? GearFor(QuestSequence sequence, QuestStep step) =>
        sequence.Steps.TakeWhile(x => x != step).LastOrDefault(x => x is { InteractionType: EInteractionType.Craft, ItemId: not null });
}
