// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Activities;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class FateDeliveryTests
{
    private static EFateWork Next(int carried = 0, int progress = 20, long seconds = 600, bool handedIn = false, bool inCombat = false, bool item = false) =>
        FateDelivery.Next(carried, progress, seconds, handedIn, inCombat, item);

    [Fact]
    public void NothingAround_Fights() => Assert.Equal(EFateWork.Fight, Next());

    [Fact]
    public void ItemNearby_IsPickedUp() => Assert.Equal(EFateWork.PickUp, Next(carried: 9, item: true));

    [Fact]
    public void Attacked_FightsBeforePickup() => Assert.Equal(EFateWork.Fight, Next(item: true, inCombat: true));

    [Fact]
    public void FullBatch_IsHandedIn() => Assert.Equal(EFateWork.HandIn, Next(carried: 10, item: true, inCombat: true));

    [Theory]
    [InlineData(100, 600)]
    [InlineData(40, 30)]
    public void LastCall_HandsInTheRest(int progress, long seconds) =>
        Assert.Equal(EFateWork.HandIn, Next(carried: 1, progress, seconds, handedIn: true));

    [Fact]
    public void OverAndHandedIn_Waits() => Assert.Equal(EFateWork.Wait, Next(progress: 100, handedIn: true, item: true));

    [Fact]
    public void OverWithoutHandIn_Collects() => Assert.Equal(EFateWork.PickUp, Next(progress: 100, item: true));
}
