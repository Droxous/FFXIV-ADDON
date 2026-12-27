// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class MapsAheadTests
{
    private static QuestSequence Sequence(byte number, params QuestStep[] steps) => new() { Sequence = number, Steps = [.. steps] };
    private static QuestStep Step(ushort zone, ushort? target = null) => new() { TerritoryId = zone, TargetTerritoryId = target };

    [Fact]
    public void Remaining_StartsAtTheStep()
    {
        QuestSequence[] sequences = [Sequence(255, Step(5)), Sequence(0, Step(1)), Sequence(1, Step(2), Step(3), Step(4))];
        Assert.Equal([3, 4, 5], MapsAhead.Remaining(sequences, 1, 1).Select(x => (int)x.TerritoryId));
        Assert.Equal([5], MapsAhead.Remaining(sequences, 1, 9).Select(x => (int)x.TerritoryId));
    }

    [Fact]
    public void Coming_NamesOtherZonesInOrder()
    {
        Assert.Equal([140u, 141u], MapsAhead.Coming([Step(130), Step(130, 140), Step(140), Step(141), Step(130)], 130));
        Assert.Equal(MapsAhead.MostZones, MapsAhead.Coming([Step(1), Step(2), Step(3), Step(4), Step(5)], 9).Count);
        Assert.Empty(MapsAhead.Coming([Step(130), Step(0)], 130));
    }
}
