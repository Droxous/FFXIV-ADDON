using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class FatePickTests
{
    private static readonly FatePick.Option Near = new(1, "Near", 50, 0, 600, Bonus: false, Distance: 50, Collects: false);

    private static ushort? Pick(params FatePick.Option[] options) => FatePick.Best(options, 50, _ => false)?.Id;

    [Fact]
    public void Nearest_IsPicked() => Assert.Equal((ushort)1, Pick(Near with { Id = 2, Distance = 400 }, Near));

    [Fact]
    public void Bonus_IsWorthADetour() => Assert.Equal((ushort)2, Pick(Near, Near with { Id = 2, Distance = 400, Bonus = true }));

    [Fact]
    public void FarBelow_IsWorthLess() => Assert.Equal((ushort)2, Pick(Near with { Level = 35 }, Near with { Id = 2, Distance = 900 }));

    [Fact]
    public void HighLevel_IsLeftOut() => Assert.Null(Pick(Near with { Level = 54 }));

    [Fact]
    public void Crafting_IsLeftOut() => Assert.Null(Pick(Near with { Crafts = true }));

    [Fact]
    public void Collecting_IsPicked() => Assert.Equal((ushort)1, Pick(Near with { Collects = true }));

    [Fact]
    public void CollectingLate_IsLeftOut() => Assert.Null(Pick(Near with { Collects = true, Progress = 65 }));

    [Fact]
    public void SameDistance_FightComesFirst() => Assert.Equal((ushort)2, Pick(Near with { Collects = true }, Near with { Id = 2 }));

    [Fact]
    public void EndingSoon_IsLeftOut() => Assert.Null(Pick(Near with { SecondsLeft = 60 }));

    [Fact]
    public void NearlyDoneFarAway_IsLeftOut() => Assert.Null(Pick(Near with { Progress = 80, Distance = 500 }));

    [Fact]
    public void Avoided_IsLeftOut() => Assert.Null(FatePick.Best([Near], 50, x => x == 1));
}
