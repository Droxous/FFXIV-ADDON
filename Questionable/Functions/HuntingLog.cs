// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using GrandCompany = Lumina.Excel.Sheets.GrandCompany;
using Job = ECommons.ExcelServices.Job;

namespace Questionable.Functions;

// Reads the hunting logs of the classes and Grand Companies.
[RegisterSingleton]
internal sealed class HuntingLog
{
    private const int TasksPerRank = 10;
    private const int LogCount = 12;
    private const uint ClassRows = 10_000;
    private const uint CompanyRows = 1_000_000;

    // Kills: the log wants this many.
    internal sealed record Entry(byte Log, byte Rank, byte Number, byte Slot, uint NameId, string Name, int Kills);

    private readonly ExcelSheet<MonsterNote> _notes;
    private readonly ExcelSheet<ClassJob> _jobs;
    private readonly ExcelSheet<GrandCompany> _companies;
    private readonly Lazy<HashSet<uint>> _names;

    public HuntingLog(IDataManager dataManager)
    {
        _notes = dataManager.GetExcelSheet<MonsterNote>();
        _jobs = dataManager.GetExcelSheet<ClassJob>();
        _companies = dataManager.GetExcelSheet<GrandCompany>();
        _names = new(() => [.. dataManager.GetExcelSheet<MonsterNoteTarget>().Select(x => x.BNpcName.RowId).Where(x => x != 0)]);
    }

    public bool IsWanted(uint nameId) => _names.Value.Contains(nameId);

    // Null: classes that came later have no log.
    public byte? LogOf(Job job) => ToLog(_jobs.GetRowOrDefault((uint)job)?.MonsterNote.RowId);

    public unsafe byte? CompanyLog
    {
        get
        {
            byte company = PlayerState.Instance()->GrandCompany;
            return company == 0 ? null : ToLog(_companies.GetRowOrDefault(company)?.MonsterNote.RowId);
        }
    }

    private static byte? ToLog(uint? row) => row is { } log and < LogCount ? (byte)log : null;

    // How many ranks of the log are done.
    public static unsafe int RanksDone(byte log) => MonsterNoteManager.Instance()->RankData[log].Rank;

    public bool IsDone(byte log) => Entries(log, (byte)RanksDone(log)).Count == 0;

    public List<Entry> Open(byte log) => [.. Entries(log, (byte)RanksDone(log)).Where(x => KillsLeft(x) > 0)];

    public static unsafe int KillsLeft(Entry entry)
    {
        ref MonsterNoteRankInfo log = ref MonsterNoteManager.Instance()->RankData[entry.Log];
        return log.Rank != entry.Rank ? 0 : Math.Max(0, entry.Kills - log.RankData[entry.Number].Counts[entry.Slot]);
    }

    private List<Entry> Entries(byte log, byte rank)
    {
        if (FirstRow(log) is not { } first)
            return [];

        List<Entry> entries = [];
        for (byte number = 0; number < TasksPerRank; number++)
        {
            if (_notes.GetRowOrDefault(RowOf(first, rank, number)) is not { } note)
                continue;

            for (byte slot = 0; slot < note.MonsterNoteTarget.Count; slot++)
                if (note.MonsterNoteTarget[slot] is { RowId: > 0, ValueNullable: { } target } && note.Count[slot] > 0)
                    entries.Add(new(log, rank, number, slot, target.BNpcName.RowId,
                        target.BNpcName.ValueNullable?.Singular.ExtractText() ?? "?", (int)note.Count[slot]));
        }

        return entries;
    }

    internal static uint RowOf(uint first, byte rank, byte number) => first + rank * (uint)TasksPerRank + number + 1;

    // The log of a class is numbered after the class, that of a job is the same.
    private uint? FirstRow(byte log)
    {
        foreach (ClassJob job in _jobs)
            if (job.RowId > 0 && ToLog(job.MonsterNote.RowId) == log)
                return (job.ClassJobParent.RowId is > 0 and var parent ? parent : job.RowId) * ClassRows;
        foreach (GrandCompany company in _companies)
            if (company.RowId > 0 && ToLog(company.MonsterNote.RowId) == log)
                return company.RowId * CompanyRows;
        return null;
    }
}
