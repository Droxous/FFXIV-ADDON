// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

internal enum EStopCause
{
    Player,
    Finished,
    NothingLeft,
    Problem,
    // Trying the same thing again can't help.
    Hopeless,
}
