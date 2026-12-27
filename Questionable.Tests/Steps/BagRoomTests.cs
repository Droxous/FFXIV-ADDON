// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game;
using Questionable.Controller.Steps.Interactions;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class BagRoomTests
{
    private static BagRoom.Piece[] Pieces(InventoryType section, int count) =>
        [.. Enumerable.Range(0, count).Select(x => new BagRoom.Piece(InventoryType.Inventory1, (ushort)x, (uint)x + 1, section))];

    [Theory]
    [InlineData(BagRoom.KeepFree, 0)]
    [InlineData(BagRoom.KeepFree + 2, 2)]
    [InlineData(35, 4)]
    public void Chest_KeepsSomeRoom(int free, int expected) =>
        Assert.Equal(expected, BagRoom.Pick(Pieces(InventoryType.ArmoryHead, 4), _ => free).Count);

    [Fact]
    public void FullSection_DoesntStopOthers() => Assert.All(
        BagRoom.Pick([.. Pieces(InventoryType.ArmoryHead, 3), .. Pieces(InventoryType.ArmoryBody, 3)], x => x == InventoryType.ArmoryHead ? 0 : 20),
        x => Assert.Equal(InventoryType.ArmoryBody, x.Section));

    [Theory]
    [InlineData(true, 2, false, false)]
    [InlineData(false, 2, false, true)]
    [InlineData(false, 4, true, false)]
    [InlineData(false, 1, true, false)]
    public void SaleableAndRelics_Stay(bool isTradable, int rarity, bool isWeapon, bool expected) =>
        Assert.Equal(expected, BagRoom.MayMove(isTradable, rarity, isWeapon));
}
