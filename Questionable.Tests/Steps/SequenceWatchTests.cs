// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Recovery;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class SequenceWatchTests
{
    private readonly SequenceWatch _watch = new();
    private DateTime _now = new(2026, 1, 1);

    private int SecondsUntilStuck(bool finished, bool paused = false, int most = 2000)
    {
        for (int i = 0; i < most; i++)
        {
            _now = _now.AddSeconds(1);
            if (_watch.Update((new QuestId(1), 2), finished, paused, _now))
                return i;
        }

        return -1;
    }

    [Fact]
    public void SamePart_EndsAfterLimit() => Assert.Equal((int)SequenceWatch.Limit.TotalSeconds, SecondsUntilStuck(finished: false));

    [Fact]
    public void FinishedPart_EndsSooner() => Assert.Equal((int)SequenceWatch.FinishedLimit.TotalSeconds, SecondsUntilStuck(finished: true));

    [Fact]
    public void Fights_DontCount() => Assert.Equal(-1, SecondsUntilStuck(finished: false, paused: true));

    [Fact]
    public void NextPart_StartsOver()
    {
        Assert.Equal(-1, SecondsUntilStuck(finished: false, most: 700));
        _watch.Update((new QuestId(1), 3), finished: false, paused: false, _now);
        Assert.Equal(-1, SecondsUntilStuck(finished: false, most: 700));
    }
}
