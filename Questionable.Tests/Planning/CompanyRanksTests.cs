// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Functions;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class CompanyRanksTests
{
    [Fact]
    public void Missing_NamesTheFirstNeed()
    {
        Assert.Equal(CompanyRanks.ENeed.Nothing, CompanyRanks.Missing(5000, 5000, 1, 1, questDone: true));
        Assert.Equal(CompanyRanks.ENeed.Seals, CompanyRanks.Missing(4999, 5000, 1, 1, questDone: true));
        Assert.Equal(CompanyRanks.ENeed.Quest, CompanyRanks.Missing(0, 5000, 1, 1, questDone: false));
        Assert.Equal(CompanyRanks.ENeed.Log, CompanyRanks.Missing(0, 5000, 0, 1, questDone: false));
    }
}
