namespace Questionable.Controller.Recovery;

internal sealed record RunStop(string Reason, string? Detail, ElementId? Quest, byte Sequence, bool Finished, bool ByPlayer, bool NeedsPlayer,
    bool Single = false, bool Redo = false, string? Where = null, int Step = 0,
    (ElementId Quest, bool Redo)? Next = null);
