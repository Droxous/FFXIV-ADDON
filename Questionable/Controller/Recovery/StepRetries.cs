// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// How often a failed step is tried again before the run is stopped.
internal sealed class StepRetries
{
    private static readonly TimeSpan[] Waits = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30)];

    private (ElementId Quest, byte Sequence, int Step)? _step;

    public static int Max => Waits.Length;

    public int Tries { get; private set; }

    public TimeSpan? Next((ElementId Quest, byte Sequence, int Step) step, int? most = null)
    {
        if (_step != step)
        {
            _step = step;
            Tries = 0;
        }

        return Tries < Math.Min(most ?? Max, Max) ? Waits[Tries++] : null;
    }

    public void Reset()
    {
        _step = null;
        Tries = 0;
    }
}
