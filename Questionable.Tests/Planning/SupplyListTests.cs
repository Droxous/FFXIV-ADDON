// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Functions;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class SupplyListTests
{
    [Theory]
    [InlineData(Job.CRP, true, 0)]
    [InlineData(Job.CUL, true, 7)]
    [InlineData(Job.MIN, false, 0)]
    [InlineData(Job.FSH, false, 2)]
    public void Job_HasItsPlaceInTheTab(Job job, bool isSupply, int index)
    {
        Assert.Equal(isSupply, SupplyList.IsSupply(job));
        Assert.Equal(index, SupplyList.IndexOf(job));
    }
}
