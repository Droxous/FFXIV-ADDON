// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Windows;
using Xunit;

namespace Questionable.Tests.Windows;

public sealed class ServerBarStatusTests
{
    [Fact]
    public void LongStatus_IsShortened()
    {
        Assert.Equal("Plan: Quests", ServerBarStatus.Shorten("Plan: Quests"));
        string text = ServerBarStatus.Shorten(new string('a', 100));
        Assert.Equal(ServerBarStatus.MaxLength, text.Length);
        Assert.EndsWith("…", text, StringComparison.Ordinal);
    }
}
