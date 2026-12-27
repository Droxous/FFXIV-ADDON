// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace Questionable.Functions;

// The Wondrous Tails journal of the week.
[RegisterSingleton]
internal sealed class BingoBook(IDataManager dataManager, GameFunctions gameFunctions)
{
    internal const int Slots = 16;
    // So many the journal takes.
    internal const int Full = 9;
    private const uint OneDuty = 0;
    private const uint OneLevel = 1;
    private const uint Levels = 2;
    private const uint LevelingLevels = 5;
    private const uint TwoLevels = 6;
    private const uint Trials = 7;

    // Meanings of the numbers depend on the kind.
    internal readonly record struct Order(uint Kind, uint Data, uint Other);

    public static unsafe bool HasBook
    {
        get
        {
            PlayerState* player = PlayerState.Instance();
            return player != null && player->HasWeeklyBingoJournal && !player->IsWeeklyBingoExpired();
        }
    }

    public static unsafe int Stickers => PlayerState.Instance()->WeeklyBingoNumPlacedStickers;

    // Duties that are done but have no sticker yet.
    public static IReadOnlyList<int> Claimable => Find(PlayerState.WeeklyBingoTaskStatus.Claimable);

    private static unsafe List<int> Find(PlayerState.WeeklyBingoTaskStatus status) =>
        [.. Enumerable.Range(0, Slots).Where(x => PlayerState.Instance()->GetWeeklyBingoTaskStatus(x) == status)];

    // What the duties that are still open ask for.
    public unsafe List<Order> Open()
    {
        List<Order> orders = [];
        foreach (int slot in Find(PlayerState.WeeklyBingoTaskStatus.Open))
            if (dataManager.GetExcelSheet<WeeklyBingoOrderData>().GetRowOrDefault(PlayerState.Instance()->WeeklyBingoOrderData[slot]) is { RowId: > 0 } row)
                orders.Add(new(row.Type, row.Data.RowId, row.Unknown2));
        return orders;
    }

    public bool Counts(Order order, TerritoryData.CfcData duty) =>
        Counts(order, duty, gameFunctions.CfcToContentId.GetValueOrDefault(duty.Id));

    internal static bool Counts(Order order, TerritoryData.CfcData duty, uint contentId)
    {
        int level = duty.RequiredLevel;
        bool isDungeon = duty.ContentType == EContentType.Dungeons;
        return order.Kind switch
        {
            OneDuty => contentId != 0 && contentId == order.Data,
            OneLevel => isDungeon && level == order.Data,
            Levels => isDungeon && level >= order.Other && level <= order.Data,
            // Those at the highest level of an expansion are asked for separately.
            LevelingLevels => isDungeon && level >= order.Other && level <= order.Data && (level < 50 || level % 10 != 0),
            TwoLevels => isDungeon && (level == order.Data || level == order.Other),
            Trials => duty.ContentType == EContentType.Trials && level >= order.Other && level <= order.Data,
            _ => false,
        };
    }
}
