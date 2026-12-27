// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Collections.Generic;
using System.Linq;
using Questionable.Controller.Steps.Interactions;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class ArmouryRoomTests
{
    private static readonly ArmouryRoom.Piece[] Pieces = [new(0, 10, 50), new(1, 11, 5), new(2, 12, 20), new(3, 13, 1)];

    private static IEnumerable<uint> Pick(int free, params uint[] inGearsets) =>
        ArmouryRoom.Pick(Pieces, inGearsets.ToHashSet(), free).Select(x => x.ItemId);

    [Fact]
    public void OldestPieces_GoFirst() => Assert.Equal([13u, 11u], Pick(30));

    [Fact]
    public void GearsetPieces_Stay() => Assert.Equal([12u], Pick(30, 10, 11, 13));

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public void ValuablePieces_StayWhenHandingIn(bool handsIn, int expected) =>
        Assert.Equal(expected, ArmouryRoom.Pick([new(0, 10, 50, Valuable: true), new(1, 11, 5)], new HashSet<uint>(), 30, handsIn).Count);

    [Theory]
    [InlineData(ArmouryRoom.KeepFree, 0)]
    [InlineData(ArmouryRoom.KeepFree + 1, 1)]
    [InlineData(0, 0)]
    public void FullBags_TakeNothing(int free, int expected) => Assert.Equal(expected, Pick(free).Count());
}
