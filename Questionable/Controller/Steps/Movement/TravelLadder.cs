using MovementOptions = Questionable.External.MappingTheRealmIpc.MovementOptions;

namespace Questionable.Controller.Steps.Movement;

// The ways to reach a place, tried in order after MappingTheRealm gives up on one.
internal sealed class TravelLadder(ETravelTry? remembered)
{
    internal sealed record Limits(bool HasId, bool HasPosition, bool InZone, bool MayTeleport, bool MayFly, bool AtTeleport = false,
        bool Planning = false);

    private static readonly ETravelTry[] Order =
    [
        ETravelTry.Normal, ETravelTry.NoJumps, ETravelTry.Again, ETravelTry.NoTeleport, ETravelTry.OnGround,
        ETravelTry.OtherTarget, ETravelTry.NoShortcuts, ETravelTry.Nearby, ETravelTry.FromAetheryte,
    ];

    private readonly HashSet<ETravelTry> _tried = [remembered ?? ETravelTry.Normal];

    public ETravelTry Current { get; private set; } = remembered ?? ETravelTry.Normal;

    public int Tries => _tried.Count;

    public bool Next(Limits limits)
    {
        foreach (ETravelTry way in Order)
        {
            if (!Fits(way, limits) || !_tried.Add(way))
                continue;
            Current = way;
            return true;
        }

        return false;
    }

    internal static bool Fits(ETravelTry way, Limits limits) => way switch
    {
        // Without a route after a long search, much the same search would only take as long again (494).
        ETravelTry.NoJumps or ETravelTry.Again => !limits.Planning,
        // Without one the way can be long, so only when the teleport itself failed.
        ETravelTry.NoTeleport => limits is { MayTeleport: true, AtTeleport: true },
        ETravelTry.OnGround => limits.MayFly,
        ETravelTry.OtherTarget => limits.HasId && limits.HasPosition,
        ETravelTry.NoShortcuts => limits.MayTeleport,
        ETravelTry.Nearby => limits.HasPosition,
        ETravelTry.FromAetheryte => limits is { MayTeleport: true, InZone: true },
        _ => true,
    };

    // The spot is only worth remembering when the usual way didn't work.
    internal static bool WorthLearning(ETravelTry way) =>
        way is ETravelTry.NoJumps or ETravelTry.OnGround or ETravelTry.OtherTarget or ETravelTry.NoShortcuts or ETravelTry.Nearby;

    internal static TimeSpan WaitBefore(ETravelTry way) => TimeSpan.FromSeconds(way == ETravelTry.Again ? 4 : 1.5);

    internal static MovementOptions? Apply(ETravelTry way, MovementOptions? options) => way switch
    {
        ETravelTry.NoJumps => (options ?? new()) with { UseJumps = false },
        ETravelTry.NoTeleport => (options ?? new()) with { UseAetherytes = false },
        ETravelTry.OnGround => (options ?? new()) with { UseFlight = false },
        ETravelTry.NoShortcuts => (options ?? new()) with { UseAethernet = false, UseWarps = false, UseChocoboPorter = false },
        _ => options,
    };
}
