// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.IO.Compression;
using Questionable.PathData;
using Questionable.Tests.TestData;
using Xunit;

namespace Questionable.Tests.PathData;

public sealed class BuiltInPathsTests
{
    [Fact]
    public void Plugin_ShipsEveryQuestPath()
    {
        using ZipArchive archive = PathDataBundle.OpenBuiltIn()!;
        List<string> shipped = [.. archive.Entries.Where(x => x.Name.Length > 0).Select(x => x.FullName).Order(StringComparer.Ordinal)];
        List<string> expected = [.. typeof(EmbeddedQuest).Assembly.GetManifestResourceNames()
            .Where(x => x.StartsWith(PathDataBundle.QuestPathPrefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

        Assert.True(expected.Count > 4000);
        Assert.Equal(expected, shipped);
    }
}
