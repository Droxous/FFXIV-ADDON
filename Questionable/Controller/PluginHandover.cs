// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller;

// Turns one plugin off and then another on that answers the same calls.
internal sealed class PluginHandover(string off, string on, DateTime startedAt)
{
    internal enum EStep
    {
        Wait,
        TurnOff,
        TurnOn,
        Done,
        Failed,
    }

    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);
    // One that is still cleaning up takes the calls away from the other.
    internal static readonly TimeSpan CleanUp = TimeSpan.FromSeconds(3);
    // Other plugins only look every second or so.
    internal static readonly TimeSpan Settle = TimeSpan.FromSeconds(4);

    private bool _askedOff;
    private bool _askedOn;
    private DateTime? _offSince;
    private DateTime? _answersSince;

    public string Off => off;
    public string On => on;

    public EStep Next(bool offLoaded, bool onLoaded, bool answers, DateTime now)
    {
        if (now - startedAt > Limit)
            return EStep.Failed;

        if (offLoaded)
        {
            _offSince = null;
            return Once(ref _askedOff, EStep.TurnOff);
        }

        _offSince ??= now;
        if (!onLoaded)
        {
            _answersSince = null;
            return now - _offSince < CleanUp ? EStep.Wait : Once(ref _askedOn, EStep.TurnOn);
        }

        if (!answers)
        {
            _answersSince = null;
            return EStep.Wait;
        }

        _answersSince ??= now;
        return now - _answersSince < Settle ? EStep.Wait : EStep.Done;
    }

    private static EStep Once(ref bool asked, EStep step)
    {
        if (asked)
            return EStep.Wait;

        asked = true;
        return step;
    }
}
