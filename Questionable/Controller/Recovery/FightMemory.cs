// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// What happened in the fights of quests, so the next try goes differently. Also helps the next character.
[RegisterSingleton]
internal sealed class FightMemory
{
    internal const int KillersKept = 5;
    private static readonly FightLesson Nothing = new();

    private readonly string? _file;
    private readonly ILogger<FightMemory> _logger;
    private Dictionary<string, FightLesson> _fights;
    private (ElementId Quest, int Sequence)? _fight;
    private bool _going;
    private bool _died;

    public FightMemory(IDalamudPluginInterface pluginInterface, ILogger<FightMemory> logger)
        : this(Path.Combine(pluginInterface.GetPluginConfigDirectory(), "fights.json"), logger)
    {
    }

    internal FightMemory(string? file, ILogger<FightMemory> logger)
    {
        _file = file;
        _logger = logger;
        _fights = JsonStore.Load<Dictionary<string, FightLesson>>(file, logger);
    }

    public IReadOnlyDictionary<string, FightLesson> Fights => _fights;

    // For the fight that is going on.
    public FightLesson Lesson => _going && _fight is { } fight ? Of(fight.Quest, fight.Sequence) : Nothing;

    public FightLesson Of(ElementId? quest, int sequence) => quest == null ? Nothing : _fights.GetValueOrDefault(KeyOf(quest, sequence)) ?? Nothing;

    // Null: a fight that has nothing to do with a quest.
    public void Enter(ElementId? quest, int sequence)
    {
        _going = quest != null;
        if (quest == null)
            return;

        _fight = (quest, sequence);
        _died = false;
        if (Lesson is { IsCareful: true } lesson)
            _logger.LogInformation("This fight was lost {Lost} times and won {Won} times: {Change}", lesson.Lost, lesson.Won, lesson.Change);
    }

    // Returns what changes. Null: not in the fight of a quest.
    public FightLesson? Died(IReadOnlyList<string> enemies, DateTime now)
    {
        if (!_going || _died)
            return null;

        // The fight is also lost then, which mustn't count twice.
        _died = true;
        return Change(x => x with { Deaths = x.Deaths + 1, Enemies = enemies, At = now });
    }

    public FightLesson? Lose(string? fallen, IReadOnlyList<uint> killers, DateTime now)
    {
        if (!_going || _died)
            return _going ? Lesson : null;

        return Change(x => fallen == null
            ? x with { Unclear = x.Unclear + 1, At = now }
            : x with { AllyLosses = x.AllyLosses + 1, Fallen = fallen, Killers = [.. killers.Union(x.Killers).Take(KillersKept)], At = now });
    }

    // Null: the quest is done or gone, or nobody is logged in.
    public void Observe(Func<ElementId, byte?> getSequence, DateTime now)
    {
        if (_fight is not { } fight || getSequence(fight.Quest) is var sequence && sequence == fight.Sequence)
            return;

        _going = true;
        if (sequence > fight.Sequence)
            Change(x => x with { Won = x.Won + 1, At = now });
        _fight = null;
        _going = false;
    }

    public void Clear()
    {
        _fights = [];
        JsonStore.Save(_file, _fights, _logger);
    }

    // The ones that were lost, for the problem report.
    public IReadOnlyList<string> Describe() =>
    [
        .. _fights.Where(x => x.Value.IsCareful).OrderByDescending(x => x.Value.At).Take(30).Select(x => string.Create(CultureInfo.InvariantCulture,
            $"fight {x.Key}: {x.Value.Won} won, {x.Value.Deaths} deaths ({string.Join(", ", x.Value.Enemies)}), {x.Value.AllyLosses} allies lost ({x.Value.Fallen ?? "-"} to {string.Join(", ", x.Value.Killers)}), {x.Value.Unclear} unclear")),
    ];

    private FightLesson Change(Func<FightLesson, FightLesson> change)
    {
        (ElementId quest, int sequence) = _fight!.Value;
        FightLesson lesson = _fights[KeyOf(quest, sequence)] = change(Lesson);
        JsonStore.Save(_file, _fights, _logger);
        return lesson;
    }

    private static string KeyOf(ElementId quest, int sequence) => string.Create(CultureInfo.InvariantCulture, $"{quest}/{sequence}");
}
