// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Interactions;

namespace Questionable.Controller.Steps.Movement;

// The White Wolf Gate opens after "Broadening Horizons", and the gates before it once every shard of Gridania is attuned.
internal static class GridaniaGates
{
    private static readonly EAetheryteLocation[] Shards =
    [
        EAetheryteLocation.Gridania,
        EAetheryteLocation.GridaniaArcher,
        EAetheryteLocation.GridaniaLeatherworker,
        EAetheryteLocation.GridaniaLancer,
        EAetheryteLocation.GridaniaConjurer,
        EAetheryteLocation.GridaniaBotanist,
        EAetheryteLocation.GridaniaAmphitheatre,
    ];

    internal static IReadOnlyList<EAetheryteLocation> Missing(ElementId questId, Func<EAetheryteLocation, bool> isUnlocked) =>
        !QuestFunctions.WhiteWolfGateQuests.Contains(questId.Value) || isUnlocked(EAetheryteLocation.GridaniaWhiteWolfGate) ||
        isUnlocked(EAetheryteLocation.GridaniaBlueBadgerGate)
            ? []
            : [.. Shards.Where(x => !isUnlocked(x))];

    internal sealed class Factory(AetheryteData aetheryteData, AetheryteFunctions aetheryteFunctions, ILogger<Factory> logger) : ITaskFactory
    {
        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            IReadOnlyList<EAetheryteLocation> missing = Missing(quest.Id, aetheryteFunctions.IsAetheryteUnlocked);
            if (missing.Count > 0)
                logger.LogInformation("Quest {QuestId} needs the White Wolf Gate, attuning to {Shards} first", quest.Id, string.Join(", ", missing));

            foreach (EAetheryteLocation shard in missing)
            {
                yield return new Travel.Task(aetheryteData.TerritoryIds[shard], aetheryteData.Locations[shard], (uint)shard);
                yield return new MountStep.UnmountTask();
                yield return shard == EAetheryteLocation.Gridania ? new Aetheryte.Attune(shard, null) : new AethernetShard.Attune(shard);
            }
        }
    }
}
