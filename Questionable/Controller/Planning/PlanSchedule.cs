// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Planning;

// Starts the plan every day at a set time.
[RegisterSingleton]
internal sealed class PlanSchedule : IDisposable
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan TellBefore = TimeSpan.FromMinutes(1);
    // Something else can still be running then.
    private static readonly TimeSpan Late = TimeSpan.FromHours(3);

    private readonly Planner _planner;
    private readonly RunKeeper _runKeeper;
    private readonly CharacterRun _characterRun;
    private readonly RunLog _runLog;
    private readonly Configuration _configuration;
    private readonly IChatGui _chatGui;
    private readonly IFramework _framework;

    private (bool Reset, int Minute)? _setFor;
    private DateTime _nextCheck;
    private bool _told;

    public PlanSchedule(Planner planner, RunKeeper runKeeper, CharacterRun characterRun, RunLog runLog, Configuration configuration, IChatGui chatGui, IFramework framework)
    {
        _planner = planner;
        _runKeeper = runKeeper;
        _characterRun = characterRun;
        _runLog = runLog;
        _configuration = configuration;
        _chatGui = chatGui;
        _framework = framework;
        _framework.Update += Update;
    }

    // Null: not set.
    public DateTime? Next { get; private set; }

    public bool IsAboutToStart => _told;

    public void Dispose() => _framework.Update -= Update;

    // Leaves out the next start only.
    public void SkipNext()
    {
        if (Next is not { } next)
            return;

        SetNext(next > DateTime.Now ? next : DateTime.Now);
        _chatGui.Print(_LF("The plan starts next at {0}.", Next!.Value.ToString("g", CultureInfo.CurrentCulture)), CommandHandler.MessageTag, CommandHandler.TagColor);
    }

    internal static DateTime NextAfter(DateTime from, bool atReset, int minute)
    {
        if (atReset)
            // A few minutes later, so the game has the new allowances.
            return GameResets.NextDaily(from.AddMinutes(-5).ToUniversalTime()).ToLocalTime().AddMinutes(5);

        DateTime today = from.Date.AddMinutes(minute);
        return today > from ? today : today.AddDays(1);
    }

    private void SetNext(DateTime from)
    {
        Configuration.PlanConfiguration plan = _configuration.Plan;
        Next = NextAfter(from, plan.StartAtReset, plan.StartMinute);
        _told = false;
    }

    private void Update(IFramework framework)
    {
        DateTime now = DateTime.Now;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckEvery;
        Configuration.PlanConfiguration plan = _configuration.Plan;
        if (!plan.StartDaily)
        {
            Next = null;
            _setFor = null;
            _told = false;
            return;
        }

        (bool, int) wanted = (plan.StartAtReset, plan.StartMinute);
        if (_setFor != wanted)
        {
            _setFor = wanted;
            SetNext(now);
        }

        if (Next is not { } next)
            return;

        if (now - next > Late)
        {
            _runLog.Add(ERunEvent.Skipped, _L("The plan didn't start at its set time, because something else was going on"));
            SetNext(now);
            return;
        }

        if (next - now > TellBefore)
            return;

        // Between two characters of a list, nothing seems to run.
        if (!_planner.CanStart || _characterRun.IsActive)
        {
            _told = false;
            return;
        }

        if (!_runKeeper.CanResume)
            return;

        if (!_told)
        {
            _told = true;
            // Also after a late start, so there is time to say no.
            Next = next = next < now + TellBefore ? now + TellBefore : next;
            _chatGui.Print(_LF("The plan starts in {0} s. Type /tireless plan stop to leave it out this time.", (int)(next - now).TotalSeconds),
                CommandHandler.MessageTag, CommandHandler.TagColor);
            return;
        }

        if (now < next)
            return;

        SetNext(now);
        _planner.Start();
    }
}
