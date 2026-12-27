// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

internal sealed record RunStop(string Reason, string? Detail, ElementId? Quest, byte Sequence, bool Finished, bool ByPlayer, bool NeedsPlayer,
    bool Single = false, bool Redo = false, string? Where = null);
