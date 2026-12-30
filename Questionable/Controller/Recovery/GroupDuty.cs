using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.Controller.Recovery;

// Duties the player runs, usually with other people. Nothing may get in the way of that.
[RegisterSingleton]
internal sealed class GroupDuty(TerritoryData territoryData, QuestFunctions questFunctions, AutoDutyProvider autoDuty,
    GameGuiAdapter gameGui, IClientState clientState, ICondition condition, Configuration configuration)
{
    // Going in again and again would bother other players.
    private readonly HashSet<uint> _failed = [];
    private static readonly TimeSpan RefusedFor = TimeSpan.FromHours(1);
    private readonly Dictionary<uint, DateTime> _refused = [];
    private readonly Dictionary<ElementId, (byte Sequence, TerritoryData.CfcData Duty)> _duties = [];

    public void Add(ElementId quest, byte sequence, uint cfcId)
    {
        if (territoryData.GetCfc(cfcId) is { } duty)
            _duties[quest] = (sequence, duty);
    }

    // Only when the player allowed it. Whoever leaves a duty early or loses it there gets it back to do by hand.
    public bool MayQueue(uint cfcId) => configuration.Duties.QueueWithPlayers && autoDuty.TakesPlayers && !_failed.Contains(cfcId) && !IsRefused(cfcId);

    public void Failed(uint cfcId) => _failed.Add(cfcId);

    // It never got in, which can work later.
    public void Refused(uint cfcId) => _refused[cfcId] = DateTime.Now + RefusedFor;

    internal bool IsRefused(uint cfcId) => _refused.TryGetValue(cfcId, out DateTime until) && DateTime.Now < until;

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
