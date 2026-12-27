// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Data;

// Quests that unlock a levemete ask for one levequest of their own, which is in no list.
internal static class TrialLeves
{
    // From the parameters of the quests in the game's data.
    private static readonly Dictionary<ushort, uint> Leves = new()
    {
        [14] = 635,
        [15] = 648,
        [16] = 642,
        [17] = 655,
        [18] = 661,
        [220] = 546,
        [221] = 573,
        [443] = 596,
        [444] = 622,
        [687] = 566,
        [688] = 588,
        [692] = 616,
        [693] = 556,
        [694] = 580,
        [695] = 603,
        [696] = 629,
    };

    internal static IReadOnlyCollection<uint> All => Leves.Values;

    internal static uint? Of(ElementId? quest) =>
        quest is QuestId id && Leves.TryGetValue(id.Value, out uint leve) ? leve : null;

    // The part of the quest that asks for the levequest.
    internal static bool IsStep(ElementId quest, QuestStep step) =>
        step.InteractionType == EInteractionType.Instruction && Of(quest) != null;
}
