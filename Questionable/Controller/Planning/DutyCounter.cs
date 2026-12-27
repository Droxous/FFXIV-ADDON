// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Planning;

// Duties the game itself called complete, whatever another plugin says about them.
[RegisterSingleton]
internal sealed class DutyCounter : IDisposable
{
    private readonly IDutyState _dutyState;
    private readonly IDutyState.DutyCompletedDelegate _completed;

    public DutyCounter(IDutyState dutyState)
    {
        _dutyState = dutyState;
        _completed = _ => Finished++;
        _dutyState.DutyCompleted += _completed;
    }

    public int Finished { get; private set; }

    public Func<string?> Proof()
    {
        int before = Finished;
        return GoalRound.Need(() => Finished > before, _L("the duty wasn't completed"));
    }

    public void Dispose() => _dutyState.DutyCompleted -= _completed;
}
