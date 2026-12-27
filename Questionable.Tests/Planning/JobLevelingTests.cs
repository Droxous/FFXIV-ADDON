// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class JobLevelingTests
{
    [Theory]
    [InlineData(20, 15, true, "Dungeon")]
    [InlineData(20, null, true, "Fates")]
    [InlineData(20, null, false, "None")]
    [InlineData(70, 50, true, "Fates")]
    [InlineData(70, 50, false, "Dungeon")]
    public void Way_FitsTheLevel(int level, int? dungeon, bool fates, string expected) =>
        Assert.Equal(expected, JobLeveling.Choose(level, dungeon, fates).ToString());

    [Theory]
    // A fresh dungeon, whatever the numbers say.
    [InlineData(52, 50, 10.0, 20.0, "Dungeon")]
    // Each is tried before they are compared.
    [InlineData(55, 50, null, null, "Dungeon")]
    [InlineData(55, 50, 10.0, null, "Fates")]
    [InlineData(55, 50, 10.0, 20.0, "Fates")]
    [InlineData(55, 50, 20.0, 10.0, "Dungeon")]
    // Too old to try.
    [InlineData(70, 50, 20.0, 10.0, "Fates")]
    public void Faster_KeepsWhatBringsMore(int level, int dungeon, double? inDungeons, double? inFates, string expected) =>
        Assert.Equal(expected, JobLeveling.Faster(level, dungeon, canDoFates: true, inDungeons, inFates).ToString());
}
