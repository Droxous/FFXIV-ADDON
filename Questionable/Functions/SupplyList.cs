// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Questionable.Controller.Planning;

namespace Questionable.Functions;

// The day's supply and provisioning missions. The game only tells them at the Grand Company's officer, so they are remembered.
[RegisterSingleton]
internal sealed class SupplyList(ILogger<SupplyList> logger)
{
    internal sealed record Mission(Job Job, uint ItemId, int Count, bool IsOpen);

    private ulong? _character;
    private DateTime _until;
    private List<Mission> _missions = [];

    // Null: not read today.
    public IReadOnlyList<Mission>? Today => _character == CharacterRun.CurrentId && DateTime.Now < _until ? _missions : null;

    // Crafters are first in the officer's list, then the gatherers.
    internal static bool IsSupply(Job job) => job is >= Job.CRP and <= Job.CUL;

    // The place in the tab of the window.
    internal static int IndexOf(Job job) => (int)job - (int)(IsSupply(job) ? Job.CRP : Job.MIN);

    // Needs the officer's window.
    public unsafe bool Read()
    {
        AgentGrandCompanySupply* agent = AgentGrandCompanySupply.Instance();
        if (agent == null || agent->ItemArray == null)
            return false;

        List<Mission> missions = [];
        foreach (ref GrandCompanyItem item in agent->ItemArraySpan)
            if ((Job)item.ClassJobId is >= Job.CRP and <= Job.FSH and var job && item.ItemId != 0 && missions.TrueForAll(x => x.Job != job))
                missions.Add(new(job, item.ItemId % 500_000, item.NumRequestedShort, item.IsTurnInAvailable));
        if (missions.Count == 0)
            return false;

        if (!missions.SequenceEqual(_missions))
            logger.LogInformation("Supply missions: {Missions}", string.Join(", ", missions));
        _missions = missions;
        _character = CharacterRun.CurrentId;
        _until = GameResets.SupplyLocal;
        return true;
    }

    // Handed in, or the officer doesn't want it any more.
    public void Close(Job job) => _missions = [.. _missions.Select(x => x.Job == job ? x with { IsOpen = false } : x)];
}
