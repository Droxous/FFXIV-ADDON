// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class NightCheckTests
{
    private static readonly NightCheck.Facts Fine = new("", KeepsRunning: true, SkipsQuests: true, LogsBackIn: true, NeedsDungeons: true,
        HasAutoDuty: true, FreeSlots: 80, DeliversGear: false, Gil: 1_000_000, Blocked: [], Advice: []);

    [Fact]
    public void NothingWrong_FindsNothing() => Assert.Empty(NightCheck.Find(Fine));

    [Fact]
    public void EachProblem_IsNamed()
    {
        Assert.Contains("TextAdvance", Assert.Single(NightCheck.Find(Fine with { MissingPlugins = "TextAdvance" })), StringComparison.Ordinal);
        Assert.Single(NightCheck.Find(Fine with { HasAutoDuty = false }));
        Assert.Single(NightCheck.Find(Fine with { KeepsRunning = false, SkipsQuests = false }));
        Assert.Single(NightCheck.Find(Fine with { SkipsQuests = false }));
        Assert.Single(NightCheck.Find(Fine with { LogsBackIn = false }));
        Assert.Single(NightCheck.Find(Fine with { FreeSlots = 3 }));
        Assert.Single(NightCheck.Find(Fine with { Gil = 5 }));
        Assert.Single(NightCheck.Find(Fine with { Advice = ["Update it"] }));
        Assert.Equal("FATEs: no aetheryte", Assert.Single(NightCheck.Find(Fine with { Blocked = [("FATEs", "no aetheryte")] })));
    }

    [Fact]
    public void NotNeeded_IsNotMentioned()
    {
        Assert.Empty(NightCheck.Find(Fine with { HasAutoDuty = false, NeedsDungeons = false }));
        Assert.Empty(NightCheck.Find(Fine with { FreeSlots = 3, DeliversGear = true }));
    }
}
