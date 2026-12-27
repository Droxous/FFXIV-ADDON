// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Saved by name in run-log.json.
internal enum ERunEvent
{
    Started,
    Problem,
    Retry,
    Rerouted,
    Skipped,
    Waiting,
    Resumed,
    Done,
    Stopped,
}
