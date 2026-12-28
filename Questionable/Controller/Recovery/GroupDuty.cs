// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.Controller.Recovery;

// Duties the player runs, usually with other people. Nothing may get in the way of that.
[RegisterSingleton]
internal sealed class GroupDuty(TerritoryData territoryData, QuestFunctions questFunctions, AutoDutyProvider autoDuty,
    GameGuiAdapter gameGui, IClientState clientState, ICondition condition)
{
    private readonly Dictionary<ElementId, (byte Sequence, TerritoryData.CfcData Duty)> _duties = [];

    public void Add(ElementId quest, byte sequence, uint cfcId)
    {
        if (territoryData.GetCfc(cfcId) is { } duty)
            _duties[quest] = (sequence, duty);
    }

    // The name of a duty that a quest still waits for.
    public string? Waiting => _duties
        .Where(x => questFunctions.IsQuestAccepted(x.Key) && questFunctions.GetQuestSequence(x.Key) == x.Value.Sequence)
        .Select(x => x.Value.Duty.Name)
        .FirstOrDefault();

    // The quest goes on before the duty has ended, so this doesn't ask for it.
    public bool IsPlaying =>
        condition.Any(ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95) &&
        _duties.Values.Any(x => x.Duty.TerritoryId == clientState.TerritoryType) &&
        !(autoDuty.HasOperation && autoDuty.Operation.TerritoryId == clientState.TerritoryType);

    // The game asks whether to go in, for less than a minute. AutoDuty answers that itself.
    public bool IsCalled => _duties.Count > 0 && !autoDuty.HasOperation && IsAsked() && Waiting != null;

    public bool Holds => IsPlaying || IsCalled;

    private unsafe bool IsAsked() =>
        gameGui.TryGetAddonByName("ContentsFinderConfirm", out AtkUnitBase* window) && window->IsVisible;
}
