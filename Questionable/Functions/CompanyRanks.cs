// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using Company = ECommons.ExcelServices.GrandCompany;

namespace Questionable.Functions;

// The rank in the character's Grand Company, and what the next one takes.
[RegisterSingleton]
internal sealed class CompanyRanks(IDataManager dataManager, HuntingLog log, QuestFunctions questFunctions, QuestData questData)
{
    internal enum ENeed
    {
        Nothing,
        Company,
        Seals,
        Log,
        Quest,
        Highest,
    }

    // Second Lieutenant. The officer gives no higher rank.
    internal const int LastRank = 9;

    internal sealed record Officer(uint TerritoryId, Vector3 Position, uint DataId);

    private static readonly Dictionary<Company, Officer> Officers = new()
    {
        [Company.Maelstrom] = new(128, new(94.02183f, 40.27537f, 74.475525f), 1002388),
        [Company.TwinAdder] = new(132, new(-68.678566f, -0.5015295f, -8.470145f), 1002394),
        [Company.ImmortalFlames] = new(130, new(-142.82619f, 4.0999994f, -106.31349f), 1002391),
    };

    public static unsafe byte Rank => PlayerState.Instance()->GetGrandCompanyRank();

    public static unsafe Officer? OwnOfficer =>
        Officers.GetValueOrDefault((Company)PlayerState.Instance()->GrandCompany);

    public static unsafe int Seals => (int)InventoryManager.Instance()->GetCompanySeals(PlayerState.Instance()->GrandCompany);

    // The row of a rank has the price of the next one, but the conditions for the rank itself.
    public int Price => (int)(dataManager.GetExcelSheet<GrandCompanyRank>().GetRowOrDefault(Rank)?.RequiredSeals ?? 0);

    public ENeed Missing()
    {
        if (OwnOfficer == null)
            return ENeed.Company;
        if (Rank is 0 or >= LastRank || dataManager.GetExcelSheet<GrandCompanyRank>().GetRowOrDefault(Rank + 1u) is not { } next)
            return ENeed.Highest;

        int logRanks = log.CompanyLog is { } own ? HuntingLog.RanksDone(own) : 0;
        return Missing(Seals, Price, logRanks, next.RequiredHuntingLogRank, QuestFor(next) is not { } quest || questFunctions.IsQuestComplete(quest));
    }

    internal static ENeed Missing(int seals, int price, int logRanks, int neededLogRanks, bool questDone) =>
        logRanks < neededLogRanks ? ENeed.Log
        : !questDone ? ENeed.Quest
        : seals < price ? ENeed.Seals
        : ENeed.Nothing;

    // The name of the quest that the next rank waits for.
    public string? QuestName => dataManager.GetExcelSheet<GrandCompanyRank>().GetRowOrDefault(Rank + 1u) is { } next && QuestFor(next) is { } quest
        ? questData.GetQuestInfo(quest).Name
        : null;

    private static unsafe QuestId? QuestFor(GrandCompanyRank row)
    {
        uint quest = (Company)PlayerState.Instance()->GrandCompany switch
        {
            Company.Maelstrom => row.QuestMaelstrom.RowId,
            Company.TwinAdder => row.QuestSerpents.RowId,
            _ => row.QuestFlames.RowId,
        };
        return quest == 0 ? null : QuestId.FromRowId(quest);
    }
}
