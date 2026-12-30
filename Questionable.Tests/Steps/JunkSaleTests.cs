using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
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
    [InlineData(-1, 0, "UseCommand")]
    [InlineData(0, 0, "Watch")]
    [InlineData(1, 0, "Finish")]
    [InlineData(2, 60, "AskAgain")]
    [InlineData(2, 300, "GiveUp")]
    [InlineData(3, 59, "AskAgain")]
    [InlineData(3, 60, "GiveUp")]
    [InlineData(4, 0, "AskAgain")]
    [InlineData(5, 0, "GiveUp")]
    public void Answer_DecidesWhatsNext(int answer, int seconds, string next) =>
        Assert.Equal(next, JunkSale.After((JunkAwayAccess.EAnswer)answer, TimeSpan.FromSeconds(seconds)).ToString());

    [Theory]
    [InlineData(-1, null)]
    [InlineData(0, null)]
    [InlineData(1, 10)]
    [InlineData(2, null)]
    [InlineData(3, null)]
    [InlineData(5, 60)]
    public void NothingToSell_SkipsTheTrip(int answer, int? minutes) =>
        Assert.Equal(minutes, (int?)JunkSale.SkipFor((JunkAwayAccess.EAnswer)answer)?.TotalMinutes);

    [Theory]
    [InlineData(1, 10, true)]
    [InlineData(3, 10, false)]
    [InlineData(1, 3, false)]
    public void MissingPrices_WaitAWhile(int asks, int free, bool waits) =>
        Assert.Equal(waits, JunkSale.SkipFor(JunkAwayAccess.EAnswer.NotReady, asks, free) != null);

    [Theory]
    [InlineData(2, 5, 5, true)]
    [InlineData(0, 5, 6, true)]
    [InlineData(0, 5, 5, false)]
    public void Sale_CountsWhatWasSold(int sold, int before, int after, bool helped) =>
        Assert.Equal(helped, JunkSale.Helped(sold, before, after));

    [Fact]
    public void Preview_AsksJunkAway()
    {
        var plugins = Substitute.For<IDalamudPluginInterface>();
        var preview = Substitute.For<ICallGateSubscriber<(int, int, string)>>();
        plugins.GetIpcSubscriber<(int, int, string)>("JunkAway.PreviewSale").Returns(preview);
        var access = new JunkAwayAccess(plugins, NullLogger<JunkAwayAccess>.Instance);

        preview.InvokeFunc().Returns((1, 0, "Nothing"));
        Assert.Equal((JunkAwayAccess.EAnswer.NothingToSell, "Nothing"), access.Preview());
        preview.InvokeFunc().Throws(new IpcNotReadyError("JunkAway.PreviewSale"));
        Assert.Equal(JunkAwayAccess.EAnswer.Missing, access.Preview().Answer);
    }

    [Fact]
    public void OldJunkAway_IsMissing()
    {
        var plugins = Substitute.For<IDalamudPluginInterface>();
        var sell = Substitute.For<ICallGateSubscriber<(int, string)>>();
        plugins.GetIpcSubscriber<(int, string)>("JunkAway.Sell").Returns(sell);
        var access = new JunkAwayAccess(plugins, NullLogger<JunkAwayAccess>.Instance);

        sell.InvokeFunc().Returns((3, "Loading"));
        Assert.Equal((JunkAwayAccess.EAnswer.NotReady, "Loading"), access.Sell());
        sell.InvokeFunc().Throws(new IpcNotReadyError("JunkAway.Sell"));
        Assert.Equal(JunkAwayAccess.EAnswer.Missing, access.Sell().Answer);
    }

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
