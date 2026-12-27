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
}
