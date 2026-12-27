// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Text.Json;
using ECommons.ExcelServices;
using Lumina.Excel.Sheets;

namespace Questionable.Data;

// Levequests: who offers them, what they want and who takes it.
[RegisterSingleton]
internal sealed class LeveBook(IDataManager dataManager)
{
    // Amount: for one hand-in. HandIns: how often one allowance can be used.
    internal sealed record Leve(uint Id, string Name, Job Job, int Level, long Exp, uint ItemId, int Amount, int HandIns, Client Client,
        Fight? Fight = null)
    {
        // The game doesn't tell fighters apart.
        public bool IsFor(Job job) => Fight == null ? Job == job : !CombatController.CantFight(job);

        // They go wrong more easily than a plain fight.
        public bool IsDelicate => Fight is { Friend: not 0 } or { Calm.Count: > 0 };

        // Whoever is much stronger kills the ones that are only to be weakened.
        public bool IsTooWeakFor(int level) => Fight is { Calm.Count: > 0 } && level > Level + CalmGap;
    }

    // What to do in a leve for fighters. Entry: tells its enemies from others.
    // Things: to pick up, look at or stand by. Calm: whom to calm down, and from how many percent of their health. Friend: whom to lead somewhere.
    internal sealed record Fight(uint TerritoryId, Vector3 Start, ushort Entry, IReadOnlySet<uint> Things, IReadOnlyDictionary<uint, int> Calm, uint Friend);

    // Takes the goods, or gives the reward for gathering.
    internal sealed record Client(uint DataId, uint TerritoryId, Vector3 Position);

    // QuestId: has to be finished before leves are offered here.
    internal sealed record Levemete(uint DataId, uint TerritoryId, Vector3 Position, ushort QuestId, HashSet<uint> Leves);

    internal sealed record Spot(uint DataId, Vector3 Position);

    internal sealed record Route(uint TerritoryId, IReadOnlyList<Spot> Spots);

    internal sealed record Contents(IReadOnlyList<Levemete> Levemetes, IReadOnlyDictionary<uint, Route> Routes);

    private const uint FirstCrafter = 5;
    private const int CalmGap = 10;
    // Things have ids of their own, above those of any enemy.
    internal const uint FirstThing = 2000000;
    // Where a patrol has to stand, and where the last enemy of a Necrologos leve is called.
    internal const uint PatrolSpot = 2001104;
    private const uint CallingSpot = 2000707;
    private const uint CalmRule = 5;
    private const uint LeadRule = 9;

    private readonly Lazy<Contents> _contents = new(Read);

    private readonly Lazy<Dictionary<uint, Leve>> _leves = new(() =>
    {
        var crafts = dataManager.GetExcelSheet<CraftLeve>();
        Dictionary<uint, Leve> leves = [];
        foreach (Lumina.Excel.Sheets.Leve row in dataManager.GetExcelSheet<Lumina.Excel.Sheets.Leve>())
        {
            // Large-scale leves use ten allowances at once.
            if (JobOf(row.LeveAssignmentType.RowId) is not { } job || row.AllowanceCost != 1 || row.ClassJobLevel == 0 ||
                row.LevelLevemete.ValueNullable is not { } client)
                continue;

            if (job == Job.ADV)
            {
                if (FightOf(row) is { } fight)
                    leves[row.RowId] = new(row.RowId, row.Name.ExtractText(), job, row.ClassJobLevel, row.ExpReward, 0, 0, 1,
                        new(client.Object.RowId, client.Territory.RowId, new(client.X, client.Y, client.Z)), fight);
                continue;
            }

            CraftLeve? craft = job is Job.MIN or Job.BTN ? null : crafts.GetRowOrDefault(row.DataId.RowId);
            if (craft == null && job is not (Job.MIN or Job.BTN))
                continue;

            leves[row.RowId] = new(row.RowId, row.Name.ExtractText(), job, row.ClassJobLevel, row.ExpReward,
                craft?.Item[0].RowId ?? 0, craft?.ItemCount.Take(3).Sum(x => x) ?? 0, (craft?.Repeats ?? 0) + 1,
                new(client.Object.RowId, client.Territory.RowId, new(client.X, client.Y, client.Z)));
        }

        return leves;
    });

    public IReadOnlyList<Levemete> Levemetes => _contents.Value.Levemetes;

    public Leve? Find(uint id) => _leves.Value.GetValueOrDefault(id);

    public Route? RouteOf(uint id) => _contents.Value.Routes.GetValueOrDefault(id);

    private static Fight? FightOf(Lumina.Excel.Sheets.Leve row)
    {
        if (!row.DataId.TryGetValue(out BattleLeve battle) || row.LevelStart.ValueNullable is not { } start)
            return null;

        List<(uint Id, int Wanted, int Percent)> parts =
            [.. battle.LeveData.Select(x => (x.BaseID.RowId, (int)x.ToDoNumberInvolved, (int)x.ToDoParam[3])).Where(x => x.RowId != 0)];
        return new(start.Territory.RowId, new(start.X, start.Y, start.Z), (ushort)battle.RowId,
            ThingsOf(parts.Select(x => x.Id)), CalmOf(battle.Rule.RowId, parts), battle.Rule.RowId == LeadRule ? parts[0].Id : 0);
    }

    internal static HashSet<uint> ThingsOf(IEnumerable<uint> parts) => [.. parts.Where(x => x >= FirstThing), PatrolSpot, CallingSpot];

    internal static Dictionary<uint, int> CalmOf(uint rule, IEnumerable<(uint Id, int Wanted, int Percent)> parts) =>
        rule != CalmRule ? [] : parts.Where(x => x is { Wanted: > 0, Percent: > 0 }).DistinctBy(x => x.Id).ToDictionary(x => x.Id, x => x.Percent);

    // The rows are battle, Miner, Botanist, Fisher and then the crafters in the order of their jobs.
    internal static Job? JobOf(uint assignmentType) => assignmentType switch
    {
        1 => Job.ADV,
        2 => Job.MIN,
        3 => Job.BTN,
        4 => Job.FSH,
        >= FirstCrafter and < FirstCrafter + 8 => (Job)((uint)Job.CRP + assignmentType - FirstCrafter),
        _ => null,
    };

    internal static Contents Read()
    {
        using Stream stream = typeof(LeveBook).Assembly.GetManifestResourceStream("Questionable.Data.Leves.json")!;
        using JsonDocument document = JsonDocument.Parse(stream);
        return new(
            [
                .. document.RootElement.GetProperty("levemetes").EnumerateArray().Select(x => new Levemete(
                    x.GetProperty("npc").GetUInt32(), x.GetProperty("territory").GetUInt32(), Position(x.GetProperty("position"), 0),
                    x.GetProperty("quest").GetUInt16(), Ids(x.GetProperty("leves").GetString()!))),
            ],
            document.RootElement.GetProperty("routes").EnumerateObject().ToDictionary(
                x => uint.Parse(x.Name, CultureInfo.InvariantCulture),
                x => new Route(x.Value.GetProperty("territory").GetUInt32(),
                    [.. x.Value.GetProperty("nodes").EnumerateArray().Select(y => new Spot(y[0].GetUInt32(), Position(y, 1)))])));
    }

    private static Vector3 Position(JsonElement array, int from) =>
        new(array[from].GetSingle(), array[from + 1].GetSingle(), array[from + 2].GetSingle());

    // "3,7-9" is 3, 7, 8 and 9.
    internal static HashSet<uint> Ids(string ranges)
    {
        HashSet<uint> ids = [];
        foreach (string range in ranges.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] ends = range.Split('-');
            uint last = uint.Parse(ends[^1], CultureInfo.InvariantCulture);
            for (uint id = uint.Parse(ends[0], CultureInfo.InvariantCulture); id <= last; id++)
                ids.Add(id);
        }

        return ids;
    }
}
