using ECommons.ExcelServices;
using Questionable.Controller;
using Questionable.Controller.Recovery;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;
using Questionable.Data;
using Xunit;
using EHeal = Questionable.Controller.FightCare.EHeal;

namespace Questionable.Tests.Steps;

public sealed class FightCareTests
{
    [Theory]
    [InlineData(Job.DRG, 41, 0.9f, 3, false, new EHeal[0])]
    [InlineData(Job.DRG, 41, 0.6f, 3, false, new[] { EHeal.Bloodbath })]
    [InlineData(Job.LNC, 10, 0.4f, 1, false, new[] { EHeal.SecondWind })]
    [InlineData(Job.DRG, 41, 0.3f, 3, false, new[] { EHeal.Bloodbath, EHeal.SecondWind, EHeal.Potion })]
    [InlineData(Job.PLD, 41, 0.75f, 3, false, new[] { EHeal.Rampart })]
    [InlineData(Job.PLD, 41, 0.75f, 1, false, new EHeal[0])]
    [InlineData(Job.PLD, 41, 0.4f, 1, false, new[] { EHeal.Rampart, EHeal.Sentinel })]
    [InlineData(Job.WAR, 41, 0.4f, 1, false, new[] { EHeal.Rampart, EHeal.Thrill, EHeal.Vengeance })]
    [InlineData(Job.GLA, 30, 0.4f, 1, false, new[] { EHeal.Rampart })]
    [InlineData(Job.THM, 30, 0.5f, 1, false, new[] { EHeal.Manaward })]
    [InlineData(Job.BLM, 41, 0.3f, 1, false, new[] { EHeal.Manaward, EHeal.Potion })]
    [InlineData(Job.DRG, 41, 0.3f, 1, true, new[] { EHeal.Potion })]
    internal void LowHealth_PicksHeals(Job job, int level, float health, int attackers, bool questBattle, EHeal[] expected) =>
        Assert.Equal(expected, FightCare.Wanted(health, attackers, job, level, questBattle));

    [Theory]
    [InlineData(0.7f, false, null)]
    [InlineData(0.6f, false, true)]
    [InlineData(0.6f, true, null)]
    [InlineData(0.9f, true, null)]
    [InlineData(1f, true, false)]
    public void Chocobo_HealsUntilHealthy(float health, bool heals, bool? expected) =>
        Assert.Equal(expected, FightCare.HealerWanted(health, heals));

    [Fact]
    public void LostBefore_HealsEarlier()
    {
        Assert.Empty(FightCare.Wanted(0.5f, 1, Job.BLM, 41, questBattle: true));
        Assert.Equal([EHeal.Potion], FightCare.Wanted(0.5f, 1, Job.BLM, 41, questBattle: true, new FightLesson(Deaths: 1).HealsEarlier));
    }

    [Theory]
    [InlineData(0.32f, 160u, 2000u, 160u)]
    [InlineData(0.2f, 8800u, 2000u, 400u)]
    public void Potion_LimitedByShareAndMost(float share, uint most, uint maxHealth, uint expected) =>
        Assert.Equal(expected, PotionData.Restored(new(4551, share, most), maxHealth));

    [Fact]
    public void Defeat_SaysHowItWent() =>
        Assert.Equal("Defeated as DRG level 41 after 38 s. Enemies: Ixal (40), Ixal (41). Too far away to attack for 30 s.",
            FightCare.Describe(new("DRG", 41, ["Ixal (40)", "Ixal (41)"], 38, 30)));

    [Theory]
    [InlineData(0.8f, false, 0, false)]
    [InlineData(0.6f, false, 0, true)]
    [InlineData(0.9f, true, 10, true)]
    [InlineData(0.96f, true, 10, false)]
    [InlineData(0.5f, true, 41, false)]
    public void Rest_UntilHealthy(float health, bool resting, int seconds, bool expected) =>
        Assert.Equal(expected, Rest.IsNeeded(health, resting, TimeSpan.FromSeconds(seconds), new FightLesson().RestsBelow));

    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 3)]
    [InlineData(3, 25)]
    [InlineData(4, 25)]
    public void Reach_DependsOnRole(byte role, float expected) => Assert.Equal(expected, CombatController.ReachOf(role));
}
