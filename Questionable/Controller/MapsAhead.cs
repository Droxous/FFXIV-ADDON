// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Model;
using Questionable.Model.Questing;

namespace Questionable.Controller;

// Has the navigation map of the next zones built while the character is still busy in this one.
[RegisterSingleton]
internal sealed class MapsAhead(
    QuestController questController,
    MappingTheRealmIpc mappingTheRealm,
    IClientState clientState,
    ICondition condition,
    ILogger<MapsAhead> logger)
{
    // Plans change, and every map takes minutes and disk space.
    internal const int MostZones = 3;
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(10);

    private readonly HashSet<uint> _asked = [];
    private DateTime _nextCheck;
    private Task<bool>? _building;
    private uint _zone;

    public void Update()
    {
        DateTime now = DateTime.Now;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckEvery;
        if (_building is { } building)
        {
            if (!building.IsCompleted)
                return;

            _building = null;
            if (building.IsCompletedSuccessfully)
                logger.LogDebug("Map of zone {Zone} built ahead: {Built}", _zone, building.Result);
            else
                logger.LogWarning(building.Exception, "Could not build the map of zone {Zone} ahead", _zone);
        }

        uint here = clientState.TerritoryType;
        if (!questController.IsRunning || here == 0 || condition[ConditionFlag.BoundByDuty] || condition[ConditionFlag.BetweenAreas] ||
            !mappingTheRealm.IsReady() || mappingTheRealm.IsMeshBuilding())
            return;

        QuestController.QuestProgress? current = questController.CurrentQuest;
        QuestController.QuestProgress? next = questController.NextQuest;
        IEnumerable<QuestStep> steps = current == null ? [] : Remaining(current.Quest.Root.QuestSequence, current.Sequence, current.Step);
        if (next != null && next != current)
            steps = steps.Concat(Remaining(next.Quest.Root.QuestSequence, 0, 0));

        _zone = Coming(steps, here).FirstOrDefault(x => !_asked.Contains(x));
        if (_zone == 0)
            return;

        // Whatever it answers, asking for the same zone again wouldn't help.
        _asked.Add(_zone);
        _building = mappingTheRealm.BuildZone(_zone);
    }

    internal static IEnumerable<QuestStep> Remaining(IEnumerable<QuestSequence> sequences, byte sequence, int step) =>
        sequences.Where(x => x.Sequence >= sequence).OrderBy(x => x.Sequence)
            .SelectMany(x => x.Steps.Skip(x.Sequence == sequence ? step : 0));

    // The next zones other than this one, in the order they're needed.
    internal static List<uint> Coming(IEnumerable<QuestStep> steps, uint here) =>
        [.. steps.SelectMany(x => (uint[])[x.TerritoryId, x.TargetTerritoryId ?? 0]).Where(x => x != 0 && x != here).Distinct().Take(MostZones)];
}
