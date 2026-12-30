using Questionable.Controller.Steps.Activities;
using Questionable.External;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class JunkSaleTests
{
    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(20, 20, false)]
    [InlineData(20, 19, true)]
    public void FewSlots_StartASale(int below, int free, bool wanted) =>
        Assert.Equal(wanted, JunkSale.IsWanted(below, free));

    [Fact]
    public void Vendors_NeedOneOpenShop() =>
        Assert.Equal([1u], JunkSale.FindVendors([(1, [100]), (2, [100, 7]), (3, [101]), (4, [])], new HashSet<uint> { 100 }));

    [Theory]
    [InlineData(null, false)]
    [InlineData("{}", false)]
    [InlineData("{\"PracticeMode\":true,\"ConfirmRuns\":false}", false)]
    [InlineData("{\"PracticeMode\":false,\"ConfirmRuns\":true}", false)]
    [InlineData("{\"PracticeMode\":false", false)]
    [InlineData("[]", false)]
    [InlineData("{\"PracticeMode\":false,\"ConfirmRuns\":false}", true)]
    public void Settings_DecideOnSelling(string? settings, bool sells) =>
        Assert.Equal(sells, JunkAwayAccess.AllowsSelling(settings));
}
