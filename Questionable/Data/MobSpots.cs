// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Text.Json;

namespace Questionable.Data;

// Where hunted enemies live, because the game's data doesn't say it. The places are from FFXIV Teamcraft and Hunty.
[RegisterSingleton]
internal sealed class MobSpots
{
    // Y is null where only the place on the map is known. Level 0: not known.
    internal sealed record Spot(uint TerritoryId, float X, float? Y, float Z, int Level);

    private readonly Lazy<(ILookup<uint, Spot> Spots, IReadOnlyDictionary<uint, uint> Duties)> _data = new(Read);

    public IEnumerable<Spot> Of(uint nameId) => _data.Value.Spots[nameId];

    public IEnumerable<Spot> Of(uint nameId, uint territoryId) => Of(nameId).Where(x => x.TerritoryId == territoryId);

    // The zone of the dungeon, for enemies that live nowhere else.
    public uint? DungeonOf(uint nameId) => _data.Value.Duties.TryGetValue(nameId, out uint territoryId) ? territoryId : null;

    internal static (ILookup<uint, Spot> Spots, IReadOnlyDictionary<uint, uint> Duties) Read()
    {
        using Stream stream = typeof(MobSpots).Assembly.GetManifestResourceStream("Questionable.Data.MobSpots.json")!;
        using JsonDocument document = JsonDocument.Parse(stream);
        return (
            document.RootElement.GetProperty("Spots").EnumerateObject()
                .SelectMany(x => x.Value.EnumerateArray().Select(y => (Name: Id(x.Name), Spot: ToSpot(y))))
                .ToLookup(x => x.Name, x => x.Spot),
            document.RootElement.GetProperty("Duties").EnumerateObject().ToDictionary(x => Id(x.Name), x => x.Value.GetUInt32()));
    }

    private static uint Id(string text) => uint.Parse(text, CultureInfo.InvariantCulture);

    private static Spot ToSpot(JsonElement array) => new(array[0].GetUInt32(), array[1].GetSingle(),
        array[2].ValueKind == JsonValueKind.Null ? null : array[2].GetSingle(), array[3].GetSingle(), array[4].GetInt32());
}
