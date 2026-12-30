namespace Questionable.Controller.Recovery;

// Measures how fast the game answers here, and keeps the fixed pauses after an interaction no longer than that needs.
[RegisterSingleton]
internal sealed class Pauses(Configuration configuration, ICondition condition)
{
    internal const int Needed = 10;
    private const int Kept = 40;
    // Room for an answer that is slower than all the others.
    private const double Reserve = 3;
    private static readonly TimeSpan Shortest = TimeSpan.FromSeconds(0.3);
    // Slower than this was something else, such as another player in the way.
    private static readonly TimeSpan Slowest = TimeSpan.FromSeconds(3);
    // The game refuses a lot right after a fight.
    private static readonly TimeSpan AfterFight = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan AfterTrouble = TimeSpan.FromMinutes(10);

    private readonly Queue<TimeSpan> _answers = new();
    private DateTime _fullUntil;
    private double _saved;

    // How long the game took to start an event after the interaction.
    public void Note(TimeSpan answer)
    {
        if (answer <= TimeSpan.Zero || answer > Slowest)
            return;

        _answers.Enqueue(answer);
        if (_answers.Count > Kept)
            _answers.Dequeue();
    }

    // Something had to be done again, perhaps because it came too early.
    public void NoteTrouble(DateTime now) => KeepFull(now + AfterTrouble);

    public TimeSpan Shorten(TimeSpan full, DateTime now)
    {
        if (condition[ConditionFlag.InCombat])
            KeepFull(now + AfterFight);
        if (!configuration.Recovery.ShortPauses || now < _fullUntil || _answers.Count < Needed)
            return full;

        TimeSpan enough = _answers.Max() * Reserve;
        TimeSpan pause = enough < Shortest ? Shortest : enough;
        if (pause >= full)
            return full;

        _saved += (full - pause).TotalSeconds;
        return pause;
    }

    // For the problem report.
    public string? Describe() => _answers.Count == 0
        ? null
        : string.Create(CultureInfo.InvariantCulture, $"Pauses: the game answers in {_answers.Average(x => x.TotalSeconds):0.00} s, {_answers.Max().TotalSeconds:0.00} s at most, {_saved:0} s saved");

    private void KeepFull(DateTime until) => _fullUntil = until > _fullUntil ? until : _fullUntil;
}
