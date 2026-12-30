using Questionable.Controller.Steps.Movement;
using Xunit;
using MovementOptions = Questionable.External.MappingTheRealmIpc.MovementOptions;

namespace Questionable.Tests.Steps;

public sealed class TravelLadderTests
{
    private static readonly TravelLadder.Limits Free = new(HasId: true, HasPosition: true, InZone: true, MayTeleport: true, MayFly: true,
        AtTeleport: true);

    private static List<ETravelTry> Climb(TravelLadder.Limits limits, ETravelTry? remembered = null)
    {
        TravelLadder ladder = new(remembered);
        List<ETravelTry> tries = [ladder.Current];
        while (ladder.Next(limits))
            tries.Add(ladder.Current);
        return tries;
    }

    [Fact]
    public void Free_TriesEveryWayOnce() =>
        Assert.Equal(Enum.GetValues<ETravelTry>().Except([ETravelTry.Shown]), Climb(Free));

    [Fact]
    public void QuestMount_NeverFliesOrTeleports() =>
        Assert.Equal([ETravelTry.Normal, ETravelTry.NoJumps, ETravelTry.Again, ETravelTry.OtherTarget, ETravelTry.Nearby],
            Climb(Free with { MayTeleport = false, MayFly = false }));

    [Fact]
    public void WorkingTeleport_IsKept() =>
        Assert.DoesNotContain(ETravelTry.NoTeleport, Climb(Free with { AtTeleport = false }));

    [Fact]
    public void NoTeleport_IsNotRemembered()
    {
        Assert.False(TravelLadder.Apply(ETravelTry.NoTeleport, null)!.UseAetherytes);
        Assert.False(TravelLadder.WorthLearning(ETravelTry.NoTeleport));
    }

    [Fact]
    public void OtherZone_NoAetheryteRestart() =>
        Assert.DoesNotContain(ETravelTry.FromAetheryte, Climb(Free with { InZone = false }));

    [Fact]
    public void NoPosition_NoNearbySpot()
    {
        List<ETravelTry> tries = Climb(Free with { HasPosition = false });
        Assert.DoesNotContain(ETravelTry.Nearby, tries);
        Assert.DoesNotContain(ETravelTry.OtherTarget, tries);
    }

    [Fact]
    public void Remembered_GoesFirstThenNormal()
    {
        List<ETravelTry> tries = Climb(Free, ETravelTry.Nearby);
        Assert.Equal([ETravelTry.Nearby, ETravelTry.Normal], tries.Take(2));
        Assert.Equal(tries.Count, tries.Distinct().Count());
    }

    [Fact]
    public void LongPlanning_GoesOnGroundNext()
    {
        TravelLadder ladder = new(null);
        TravelLadder.Limits limits = new(HasId: true, HasPosition: true, InZone: true, MayTeleport: true, MayFly: true, Planning: true);
        List<ETravelTry> ways = [];
        while (ladder.Next(limits))
            ways.Add(ladder.Current);
        Assert.Equal([ETravelTry.OnGround, ETravelTry.OtherTarget, ETravelTry.NoShortcuts, ETravelTry.Nearby, ETravelTry.FromAetheryte], ways);
    }

    [Theory]
    [InlineData("Planning", true)]
    [InlineData("Pathfinding", true)]
    [InlineData("Flying", false)]
    [InlineData("WaitingForMesh", false)]
    [InlineData(null, false)]
    public void Planning_IsTold(string? status, bool expected) => Assert.Equal(expected, Travel.Executor.IsPlanning(status));

    [Fact]
    public void Apply_KeepsOtherOptions()
    {
        MovementOptions options = new() { StayInZone = true };
        MovementOptions? ground = TravelLadder.Apply(ETravelTry.OnGround, options);
        Assert.False(ground!.UseFlight);
        Assert.True(ground.StayInZone);
        Assert.False(TravelLadder.Apply(ETravelTry.NoJumps, options)!.UseJumps);
        Assert.False(TravelLadder.Apply(ETravelTry.NoShortcuts, null)!.UseAethernet);
        Assert.Same(options, TravelLadder.Apply(ETravelTry.Again, options));
    }

    [Theory]
    [InlineData(30f, false, true)]
    [InlineData(12f, false, false)]
    [InlineData(30f, true, false)]
    public void FarOff_OnlyWithoutEscort(float gap, bool escort, bool expected) =>
        Assert.Equal(expected, Travel.Executor.IsFarOff(new Travel.Task(153, System.Numerics.Vector3.Zero, 5, 3), escort, gap));
}
