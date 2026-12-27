// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Data;

// Society quests that want proof of a FATE. The quests only name it in their texts.
internal static class SocietyFates
{
    // Item: what the FATE gives for the quest.
    internal sealed record Fate(ushort Id, string Name, uint ItemId);

    private static readonly Dictionary<ushort, Fate> Fates = new()
    {
        [1245] = new(557, "Quenching the Flame", 7001),
        [1264] = new(691, "A Wrench in the Works", 7002),
        [1284] = new(692, "What a Boar", 7003),
        [1336] = new(586, "The Miner in the Mirror", 7797),
        [1364] = new(597, "Full Metal Alchemist", 7802),
        [1372] = new(700, "Making the Rounds", 7803),
        [1379] = new(572, "Sharknado", 7798),
        [1396] = new(574, "Tail of a Whale", 7804),
        [1409] = new(575, "Watch Your Tongue", 7805),
    };

    internal static IReadOnlyDictionary<ushort, Fate> All => Fates;

    internal static Fate? Of(ElementId? quest) => quest is QuestId id ? Fates.GetValueOrDefault(id.Value) : null;

    internal static bool IsStep(ElementId quest, QuestStep step) =>
        step is { InteractionType: EInteractionType.Combat, EnemySpawnType: EEnemySpawnType.FateEnemies, Position: not null } && Of(quest) != null;
}
