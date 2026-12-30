namespace Questionable.Controller.Recovery;

// Whom the player used for a step of a quest, in place of what its route says.
internal sealed record ShownStep(EInteractionType WasType, uint? WasDataId, ShownPoint? WasAt, uint WasTerritoryId,
    uint DataId, ShownPoint At, uint TerritoryId)
{
    internal static bool IsManual(EInteractionType type) => type is EInteractionType.Instruction or EInteractionType.WaitForManualProgress;

    internal static bool CanCorrect(EInteractionType type) =>
        IsManual(type) || type is EInteractionType.Interact or EInteractionType.AcceptQuest or EInteractionType.CompleteQuest;

    // False: the route has changed since then.
    public bool Apply(QuestStep step)
    {
        if (step.InteractionType != WasType || step.DataId != WasDataId || step.TerritoryId != WasTerritoryId)
            return false;

        if (IsManual(WasType))
            step.InteractionType = EInteractionType.Interact;
        (step.DataId, step.Position, step.TerritoryId) = (DataId, At.At, TerritoryId);
        return true;
    }

    public void Undo(QuestStep step)
    {
        if (step.DataId == DataId)
            (step.InteractionType, step.DataId, step.Position, step.TerritoryId) = (WasType, WasDataId, WasAt?.At, WasTerritoryId);
    }
}
