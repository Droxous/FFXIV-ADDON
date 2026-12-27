// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using Framework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;

namespace Questionable.Functions;

// The spots of the sightseeing log, when they can be recorded, and which ones the character has.
[RegisterSingleton]
internal sealed class SightseeingLog(IDataManager dataManager, QuestFunctions questFunctions)
{
    // From and To are minutes of the day in the game. Both 0: at any time.
    internal sealed record Vista(int Index, string Name, uint TerritoryId, Vector3 Position, int MinLevel, EEmote Emote, int From, int To)
    {
        public bool IsTimed => NeedsWeather || From != To;
        public bool NeedsWeather => Index < FirstWithoutWeather;
    }

    internal const int FirstWithoutWeather = 80;
    // The rest of the first log only opens after these.
    internal const int Beginners = 20;
    // An hour in the game.
    internal static readonly TimeSpan Hour = TimeSpan.FromSeconds(175);
    internal const int HoursAhead = 24;
    internal const byte ClearOrFair = 100;

    private const uint FirstRow = 2162688;
    private const uint FirstQuest = 65698;
    private const uint HeavenswardQuest = 67643;

    // The weather each spot of the first log needs, by its row in the game's list.
    internal static readonly byte[] Weathers =
    [
        100, 100, 7, 100, 3, 100, 4, 100, 3, 100, 100, 100, 100, 100, 3, 100, 4, 7, 3, 100,
        100, 100, 7, 100, 7, 100, 6, 100, 100, 100, 100, 10, 100, 3, 100, 7, 100, 7, 7, 100,
        100, 100, 9, 10, 100, 4, 100, 100, 100, 3, 100, 100, 11, 100, 100, 100, 8, 4, 100, 14,
        100, 14, 100, 100, 100, 3, 4, 100, 4, 16, 100, 100, 16, 100, 100, 100, 17, 100, 100, 100,
    ];

    private readonly Lazy<List<Vista>> _all = new(() => Read(dataManager));
    private readonly Lazy<List<(int From, int To, uint Quest)>> _parts = new(() => ReadParts(dataManager));

    public IReadOnlyList<Vista> All => _all.Value;

    public static unsafe bool IsDone(Vista vista) => PlayerState.Instance()->IsAdventureComplete((uint)vista.Index);

    // The quest that opens its part of the log. Null: it's open, or it opens with the spots before it.
    public string? MissingQuest(Vista vista)
    {
        uint quest = _parts.Value.FirstOrDefault(x => vista.Index >= x.From && vista.Index <= x.To).Quest;
        return quest == 0 || questFunctions.IsQuestComplete(new QuestId((ushort)(quest - 0x10000)))
            ? null
            : dataManager.GetExcelSheet<Lumina.Excel.Sheets.Quest>().GetRowOrDefault(quest)?.Name.ExtractText() ?? "?";
    }

    public bool WaitsForBeginners(Vista vista) => vista.Index is >= Beginners and < FirstWithoutWeather && All.Any(x => x.Index < Beginners && !IsDone(x));

    public static unsafe bool KnowsEmote(Vista vista) => UIState.Instance()->IsEmoteUnlocked((ushort)vista.Emote);

    // Hours: that many of the game's hours from now.
    public static unsafe bool IsOpen(Vista vista, int hours = 0)
    {
        if (!vista.IsTimed)
            return true;
        if (!IsInTime(vista.From, vista.To, MinuteOfDay(Framework.GetServerTime() + hours * (long)Hour.TotalSeconds)))
            return false;

        if (!vista.NeedsWeather)
            return true;

        WeatherManager* weather = WeatherManager.Instance();
        return weather != null && Suits(Weathers[vista.Index], weather->GetWeatherForHour((ushort)vista.TerritoryId, hours));
    }

    // Null: not within the next day of the game.
    public static int? OpensIn(Vista vista)
    {
        for (int hours = 0; hours <= HoursAhead; hours++)
            if (IsOpen(vista, hours))
                return hours;
        return null;
    }

    internal static bool Suits(byte wanted, byte weather) => wanted == ClearOrFair ? weather is 1 or 2 : weather == wanted;

    internal static int MinuteOfDay(long unixSeconds) => (int)(unixSeconds * 144 / 7 / 60 % 1440);

    // Some go on past midnight.
    internal static bool IsInTime(int from, int to, int minute) =>
        from == to || (from < to ? minute >= from && minute < to : minute >= from || minute < to);

    // 1159 is the last minute before noon.
    internal static (int From, int To) ToMinutes(int from, int to) =>
        from == 0 && to == 0 ? (0, 0) : (from / 100 * 60 + from % 100, (to / 100 * 60 + to % 100 + 1) % 1440);

    private static List<Vista> Read(IDataManager dataManager)
    {
        List<Vista> all = [];
        foreach (Adventure row in dataManager.GetExcelSheet<Adventure>())
        {
            if (row.RowId < FirstRow || row.Level.ValueNullable is not { } place || place.Territory.RowId == 0 || row.Emote.RowId == 0)
                continue;

            (int from, int to) = ToMinutes(row.MinTime, row.MaxTime);
            all.Add(new((int)(row.RowId - FirstRow), row.Name.ExtractText(), place.Territory.RowId, new(place.X, place.Y, place.Z),
                row.MinLevel, (EEmote)row.Emote.RowId, from, to));
        }

        return all;
    }

    // The game only lists the quests from Stormblood on.
    private static List<(int From, int To, uint Quest)> ReadParts(IDataManager dataManager)
    {
        List<(int From, int To, uint Quest)> later =
        [
            .. dataManager.GetExcelSheet<AdventureExPhase>().Where(x => x.Quest.RowId != 0)
                .Select(x => ((int)(x.AdventureBegin.RowId - FirstRow), (int)(x.AdventureEnd.RowId - FirstRow), x.Quest.RowId)),
        ];
        int last = later.Count == 0 ? int.MaxValue : later.Min(x => x.From) - 1;
        return [(0, FirstWithoutWeather - 1, FirstQuest), (FirstWithoutWeather, last, HeavenswardQuest), .. later];
    }
}
