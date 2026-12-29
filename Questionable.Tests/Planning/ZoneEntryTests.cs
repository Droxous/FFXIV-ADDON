// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class ZoneEntryTests
{
    [Fact]
    public void ThisZone_GoesFirst() =>
        Assert.Equal([145u, 130u, 141u], ZoneEntry.HereFirst([141, 145, 130, 141, 145], 145));
}
