// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class BattleGuideTests
{
    private static readonly BattleGuide.Enemy Vanguard = new(1, 0x881, true, 10);
    private static readonly BattleGuide.Enemy Soldier = new(2, 0x500, false, 5);
    private static readonly BattleGuide.Enemy Reactor = new(3, 0x883, false, 60);
    private static readonly BattleGuide.Enemy FarReactor = new(4, 0x883, false, 90);

    [Fact]
    public void ShieldReactors_ComeFirst() =>
        Assert.Equal(Reactor, BattleGuide.Pick([Vanguard, Soldier, FarReactor, Reactor], _ => false));

    [Fact]
    public void MarkedEnemy_ComesBeforeNearest() => Assert.Equal(Vanguard, BattleGuide.Pick([Soldier, Vanguard], _ => false));

    [Fact]
    public void Unreachable_IsLeftOut()
    {
        Assert.Equal(FarReactor, BattleGuide.Pick([Reactor, FarReactor], x => x == 3));
        Assert.Null(BattleGuide.Pick([Reactor with { Distance = 200 }], _ => false));
    }

    [Theory]
    [InlineData(4f, false, true)]
    [InlineData(2f, false, false)]
    [InlineData(9f, true, false)]
    [InlineData(20f, true, true)]
    public void Walk_StopsInReach(float gap, bool fights, bool expected) => Assert.Equal(expected, BattleGuide.NeedsWalk(gap, 3, fights));

    [Theory]
    [InlineData(false, true, 12)]
    [InlineData(true, false, 6)]
    [InlineData(true, true, 3)]
    public void Patience_ShorterInFights(bool inCombat, bool helped, int seconds) =>
        Assert.Equal(seconds, BattleGuide.Patience(inCombat, helped).TotalSeconds);
}
