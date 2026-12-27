// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Planning;

// Plans where to look for an enemy in a zone.
[RegisterSingleton]
internal sealed class MobRoutes(MobSightings sightings, MobSpots spots, QuestRegistry questRegistry, IObjectTable objectTable)
{
    private const float SameSpot = 60;

    // Area: where the map shows the name of the place the enemy should be at.
    public HuntRoute Create(uint territoryId, uint nameId, Vector2? area)
    {
        // Quest steps show which places in a zone can be reached.
        List<Vector3> zone =
        [
            .. questRegistry.AllQuests.SelectMany(x => x.AllSteps())
                .Where(x => x.Step.TerritoryId == territoryId && x.Step.Position != null)
                .Select(x => x.Step.Position!.Value),
        ];
        Vector3 from = objectTable[0]?.Position ?? Vector3.Zero;
        List<Vector3> known = Merge(sightings.Get(territoryId, nameId),
            spots.Of(nameId, territoryId).Select(x => x.Y is { } y ? new(x.X, y, x.Z) : OnGround(x.X, x.Z, zone)));
        if (area is { } name)
        {
            Vector3 center = OnGround(name.X, name.Y, zone);
            zone.Insert(0, center);
            if (known.Count == 0)
                from = center;
        }

        return HuntRoute.Create(known, from, zone);
    }

    // To the nearest place it is known at, as the crow flies.
    public float Distance(uint territoryId, uint nameId, Vector2? area = null)
    {
        Vector3 from = objectTable[0]?.Position ?? Vector3.Zero;
        IEnumerable<Vector3> known = sightings.Get(territoryId, nameId).Concat(spots.Of(nameId, territoryId).Select(x => new Vector3(x.X, 0, x.Z)));
        if (area is { } name)
            known = known.Append(new(name.X, 0, name.Y));
        return known.Select(x => HuntRoute.Flat(x, from)).DefaultIfEmpty(float.MaxValue).Min();
    }

    // Seen by the player counts more than what others noted.
    internal static List<Vector3> Merge(IEnumerable<Vector3> seen, IEnumerable<Vector3> listed)
    {
        List<Vector3> all = [.. seen];
        foreach (Vector3 spot in listed)
            if (all.TrueForAll(x => HuntRoute.Flat(x, spot) >= SameSpot))
                all.Add(spot);
        return all;
    }

    // About as high as the nearest place that is known.
    internal static Vector3 OnGround(float x, float z, IReadOnlyCollection<Vector3> zone)
    {
        Vector3 flat = new(x, 0, z);
        return zone.Count == 0 ? flat : flat with { Y = zone.MinBy(y => HuntRoute.Flat(y, flat)).Y };
    }
}
