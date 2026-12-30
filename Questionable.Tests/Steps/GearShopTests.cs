using Questionable.Controller.Steps.Shared;
using Questionable.Model.Common;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class GearShopTests
{
    private static readonly GearShop.Offer Spear = new(1, 0, 115, 21494);
    private static readonly GearShop.Offer OldSpear = new(2, 0, 90, 8000);
    private static readonly GearShop.Offer Mail = new(3, 3, 115, 21312);
    private static readonly GearShop.Offer Gloves = new(4, 4, 115, 15301);

    private static uint[] Pick(int worn, long gil, bool urgent = false, int most = 4) =>
        [.. GearShop.Pick([Gloves, Mail, OldSpear, Spear], x => x == 3 ? worn - 20 : worn, gil, urgent, most).Select(x => x.ItemId)];

    [Fact]
    public void Weapon_ComesFirst() => Assert.Equal([1u, 3u, 4u], Pick(50, 100_000));

    [Fact]
    public void LittleGil_BuysCheaperOne()
    {
        Assert.Equal([2u], Pick(50, 10_000));
        Assert.Empty(Pick(50, 5_000));
        Assert.Equal([1u, 4u], Pick(50, 37_000));
    }

    [Fact]
    public void NoRoom_BuysLess()
    {
        Assert.Equal([1u], Pick(50, 100_000, most: 1));
        Assert.Empty(Pick(50, 100_000, most: -1));
    }

    [Theory]
    [InlineData(30, 26, false, false)]
    [InlineData(30, 25, false, true)]
    [InlineData(273, 255, false, false)]
    [InlineData(273, 255, true, true)]
    [InlineData(255, 255, true, false)]
    public void SmallGain_OnlyWhenUrgent(int offered, int worn, bool urgent, bool expected) =>
        Assert.Equal(expected, GearShop.IsWorthIt(offered, worn, urgent));

    [Theory]
    [InlineData(13u, 13u, true)]
    [InlineData(1u, 13u, false)]
    [InlineData(2u, 13u, false)]
    [InlineData(2u, 1u, true)]
    [InlineData(6u, 13u, false)]
    [InlineData(12u, 13u, true)]
    [InlineData(15u, 13u, false)]
    [InlineData(17u, 1u, false)]
    public void Piece_FitsWeapon(uint category, uint weapon, bool expected) => Assert.Equal(expected, GearShop.Fits(category, weapon));

    [Fact]
    public void Rings_SecondBestCounts()
    {
        Assert.Equal(20, GearShop.BestLevel(11, [40, 20]));
        Assert.Equal(30, GearShop.BestLevel(11, [40, 0, 30]));
        Assert.Equal(0, GearShop.BestLevel(11, [40]));
    }

    [Theory]
    [InlineData(11, 0, 1)]
    [InlineData(11, 1, 2)]
    [InlineData(11, 2, 2)]
    [InlineData(3, 1, 1)]
    public void SecondRing_IsBoughtToo(int slot, int owned, int wanted) => Assert.Equal(wanted, GearShop.Wanted(slot, owned));

    [Fact]
    public void ChestPiece_IsNotBoughtAgain() => Assert.Equal(115, GearShop.BestLevel(3, [50, 115]));

    [Theory]
    [InlineData(55, null)]
    [InlineData(139, EAetheryteLocation.Ishgard)]
    [InlineData(273, EAetheryteLocation.Kugane)]
    [InlineData(415, EAetheryteLocation.Crystarium)]
    [InlineData(545, EAetheryteLocation.OldSharlayan)]
    [InlineData(675, EAetheryteLocation.Tuliyollal)]
    public void Vendors_NeedTheirRegion(int itemLevel, EAetheryteLocation? town) =>
        Assert.Equal(town, GearShop.Towns(itemLevel).Cast<EAetheryteLocation?>().FirstOrDefault());

    [Theory]
    [InlineData(1, null)]
    [InlineData(50, EAetheryteLocation.MorDhona)]
    [InlineData(69, EAetheryteLocation.Idyllshire)]
    [InlineData(100, EAetheryteLocation.SolutionNine)]
    public void ExchangeGear_NeedsItsTown(int level, EAetheryteLocation? town) =>
        Assert.Equal(town, GearShop.ExchangeTown(level));

    [Theory]
    [InlineData(false, false, true, new uint[] { 28 })]
    [InlineData(false, false, false, new uint[0])]
    [InlineData(true, false, false, new uint[] { 20 })]
    [InlineData(true, true, true, new uint[] { 20, 28 })]
    [InlineData(true, false, true, new uint[] { 20, 28, 27, 10307, 26533, 48, 49 })]
    public void SavedCurrencies_OnlyForTheStory(bool urgent, bool saves, bool allowed, uint[] expected) =>
        Assert.Equal(expected, GearShop.AfterGil(urgent, saves, allowed,
            [(1, 2), (20, 1), (27, 3), (28, 7), (29, 4), (48, 7), (49, 7), (10307, 3), (26533, 3), (33913, 6)]));

    [Theory]
    [InlineData(1, 9, 1u, 9u, true)]
    [InlineData(1, 8, 1u, 9u, false)]
    [InlineData(1, 9, 3u, 9u, false)]
    [InlineData(0, 0, 0u, 0u, false)]
    public void SealGear_NeedsCompanyAndRank(byte company, byte rank, uint itemCompany, uint neededRank, bool expected) =>
        Assert.Equal(expected, GearShop.IsForRank(company, rank, itemCompany, neededRank));
}
