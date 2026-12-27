// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;
using EAutomationType = Questionable.Controller.QuestController.EAutomationType;

using System.Text.Json;

namespace Questionable.Controller.Recovery;

// Counts what a session got done. A session goes on until nothing has run for a while.
[RegisterSingleton]
internal sealed class RunSummary : IDisposable
{
    internal sealed record Totals(int Quests, int Fates, int Duties, int Deaths, long Gil, IReadOnlyList<(string Job, int From, int To)> Levels)
    {
        public bool Any => Quests + Fates + Duties + Deaths > 0 || Levels.Count > 0;
    }

    internal sealed record Result(DateTime From, DateTime To, Totals Totals, TimeSpan Lost, int Problems, TimeUse.Spent? Spent = null);

    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SessionEnd = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan SampleEvery = TimeSpan.FromSeconds(1);
    // Slower than walking.
    private const float MovingSpeed = 1.5f;
    // What comes right after a fight has to wait for the game, so it is counted apart.
    private static readonly TimeSpan AfterFight = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan ReadEvery = TimeSpan.FromSeconds(5);

    private readonly QuestController _questController;
    private readonly FateHunt _fateHunt;
    private readonly IQuestGameState _gameState;
    private readonly IDataManager _dataManager;
    private readonly DutyCounter _dutyCounter;
    private readonly IClientState _clientState;
    private readonly ICondition _condition;
    private readonly IObjectTable _objectTable;
    private readonly GameFunctions _gameFunctions;
    private readonly TimeUse _timeUse = new();
    private readonly IFramework _framework;
    private readonly RunLog _runLog;
    private readonly PhoneAlert _phoneAlert;
    private readonly Configuration _configuration;
    private readonly RunKeeper _runKeeper;
    private readonly string _file;
    private readonly ILogger<RunSummary> _logger;

    private DateTime? _startedAt;
    private DateTime _activeAt;
    private DateTime _toldAt;
    private DateTime _nextRead;
    private DateTime _sampledAt;
    private Vector3 _sampledPosition;
    private DateTime _foughtAt;
    private bool _wasGoing;
    private ulong? _character;
    private short[] _levels = [];
    private long _gil;
    private int _fates;
    private int _quests;
    private int _duties;
    private int _deaths;
    private bool _dead;
    private Totals? _totals;
    private TimeSpan _lost;
    private DateTime _savedAt;

    public RunSummary(QuestController questController, FateHunt fateHunt, IQuestGameState gameState, IDataManager dataManager,
        DutyCounter dutyCounter, IClientState clientState, ICondition condition, IObjectTable objectTable, GameFunctions gameFunctions, IFramework framework, RunLog runLog, PhoneAlert phoneAlert, Configuration configuration,
        RunKeeper runKeeper, IDalamudPluginInterface pluginInterface, ILogger<RunSummary> logger)
    {
        _runKeeper = runKeeper;
        _file = Path.Combine(pluginInterface.GetPluginConfigDirectory(), "last-run.json");
        _logger = logger;
        Latest = Load();
        _questController = questController;
        _fateHunt = fateHunt;
        _gameState = gameState;
        _dataManager = dataManager;
        _dutyCounter = dutyCounter;
        _clientState = clientState;
        _condition = condition;
        _objectTable = objectTable;
        _gameFunctions = gameFunctions;
        _framework = framework;
        _runLog = runLog;
        _phoneAlert = phoneAlert;
        _configuration = configuration;

        _phoneAlert.Summary = () => Text;
        _questController.QuestCompleted += OnQuestCompleted;
        _framework.Update += Update;
    }

    // While a plan waits for its next goal, nothing runs, but it is the same session.
    internal Func<bool>? HasPlan { get; set; }

    // The run that is going, or the last one that got something done or had problems.
    internal Result? Latest { get; private set; }

    public string? Text => _totals is { Any: true } totals ? Describe(totals, _activeAt - (_startedAt ?? _activeAt)) : null;

    public void Dispose()
    {
        Save();
        _phoneAlert.Summary = null;
        _questController.QuestCompleted -= OnQuestCompleted;
        _framework.Update -= Update;
    }

    private void OnQuestCompleted(object? sender, QuestCompletedEventArgs e) => _quests++;

    private void Update(IFramework framework)
    {
        bool dead = _condition[ConditionFlag.Unconscious];
        if (dead && !_dead && _startedAt != null)
            _deaths++;
        _dead = dead;

        DateTime now = DateTime.Now;
        if (_startedAt != null && _wasGoing && now - _sampledAt >= SampleEvery)
            Sample(now);
        if (now < _nextRead)
            return;

        _nextRead = now + ReadEvery;
        ulong? character = _clientState.IsLoggedIn ? CharacterRun.CurrentId : null;
        // Logging in again can take hours when the servers are down.
        if (character == null && _startedAt != null && (HasPlan?.Invoke() == true || _runKeeper.IsWaiting))
        {
            _activeAt = now;
            _lost += ReadEvery;
            return;
        }

        // Each character gets its own totals. A lost connection doesn't end them.
        if (_startedAt != null && (character is { } id && id != _character || now - _activeAt > SessionEnd))
            End();

        if (character == null)
            return;

        bool active = _questController.AutomationType != EAutomationType.Manual || _questController.IsRunning || HasPlan?.Invoke() == true;
        if (active)
            _activeAt = now;
        if (_startedAt == null)
        {
            if (active)
                Begin(now, character.Value);
            return;
        }

        // Reads are this far apart.
        if (_runKeeper.IsWaiting || _questController.IsRecovering)
            _lost += ReadEvery;
        // One more read after the end, for what came with the last quest.
        bool goesOn = active || _runKeeper.IsWaiting;
        bool wasGoing = _wasGoing;
        _wasGoing = goesOn;
        if (!goesOn && !wasGoing)
            return;

        _totals = Read();
        int problems = _runLog.ProblemsSince(_startedAt.Value);
        if (_totals.Any || problems > 0)
            Latest = new(_startedAt.Value, now, _totals, _lost, problems, _timeUse.Total);
        if (now - _savedAt >= SaveEvery)
        {
            _savedAt = now;
            Save();
        }

        int hours = _configuration.Notifications is { Enabled: true, PhoneProgressHours: var set } ? set : 0;
        if (hours <= 0 || now - _toldAt < TimeSpan.FromHours(hours))
            return;

        _toldAt = now;
        _ = _phoneAlert.Send(_L("Still going"), always: true);
    }

    private void Sample(DateTime now)
    {
        Vector3 position = _objectTable[0]?.Position ?? _sampledPosition;
        double seconds = (now - _sampledAt).TotalSeconds;
        bool moves = Vector3.Distance(position, _sampledPosition) > MovingSpeed * seconds;
        (_sampledAt, _sampledPosition) = (now, position);

        ITask? task = _questController.TaskQueue.CurrentTaskExecutor?.CurrentTask;
        bool casts = _condition[ConditionFlag.Casting] || _condition[ConditionFlag.MountOrOrnamentTransition];
        if (_condition[ConditionFlag.InCombat])
            _foughtAt = now;
        _timeUse.Add(now, new(
            Retries: !_clientState.IsLoggedIn || _runKeeper.IsWaiting || _questController.IsRecovering,
            InDuty: _condition[ConditionFlag.BoundByDuty],
            Loads: _condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51],
            Fights: _condition[ConditionFlag.InCombat],
            // Mounting and teleporting are a part of the way.
            Moves: moves || casts && task is Steps.Movement.Travel.Task,
            Busy: _gameFunctions.IsOccupied() || _condition[ConditionFlag.Gathering] || _condition[ConditionFlag.Fishing]),
            now - _foughtAt < AfterFight ? StepName(task) + " after a fight" : StepName(task), task);
    }

    // Without what it's about, so the same steps add up.
    private static string StepName(ITask? task) =>
        task?.GetType() is not { } type ? "between steps" : type.DeclaringType is { } outer ? $"{outer.Name}.{type.Name}" : type.Name;

    private void Begin(DateTime now, ulong character)
    {
        _startedAt = _toldAt = now;
        _character = character;
        _levels = [.. _gameState.ClassJobLevels];
        _gil = Gil();
        _fates = _fateHunt.Finished;
        _duties = _dutyCounter.Finished;
        _quests = _deaths = 0;
        _lost = TimeSpan.Zero;
        _timeUse.Clear();
        _wasGoing = true;
        _savedAt = now;
        _totals = null;
    }

    private void End()
    {
        if (Text is { } text)
            _runLog.Add(ERunEvent.Done, text);
        _startedAt = null;
        Save();
    }

    private Result? Load()
    {
        try
        {
            return File.Exists(_file) ? JsonSerializer.Deserialize<Result>(File.ReadAllText(_file), Json) : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't read the last run");
            return null;
        }
    }

    private void Save()
    {
        if (Latest == null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(Latest, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't save the last run");
        }
    }

    private Totals Read() => new(_quests, _fateHunt.Finished - _fates, _dutyCounter.Finished - _duties, _deaths, Gil() - _gil, Gained(_levels, _gameState.ClassJobLevels, JobName));

    internal static List<(string Job, int From, int To)> Gained(IReadOnlyList<short> before, IReadOnlyList<short> after, Func<int, string> name)
    {
        List<(string, int, int)> gained = [];
        for (int i = 0; i < Math.Min(before.Count, after.Count); i++)
            if (after[i] > before[i])
                gained.Add((name(i), before[i], after[i]));
        return gained;
    }

    internal static string Describe(Totals totals, TimeSpan time)
    {
        List<string> parts = [_LF("{0} h {1} min", (int)time.TotalHours, time.Minutes)];
        if (totals.Quests > 0)
            parts.Add(_LF("{0} quests", totals.Quests));
        if (totals.Duties > 0)
            parts.Add(_LF("{0} duties", totals.Duties));
        if (totals.Fates > 0)
            parts.Add(_LF("{0} FATEs", totals.Fates));
        parts.AddRange(totals.Levels.Select(x => _LF("{0} {1} to {2}", x.Job, x.From, x.To)));
        if (totals.Gil != 0)
            parts.Add(_LF("{0} gil", totals.Gil.ToString("+#,0;-#,0", CultureInfo.CurrentCulture)));
        if (totals.Deaths > 0)
            parts.Add(_LF("{0} deaths", totals.Deaths));
        return string.Join(", ", parts);
    }

    // A class and its job share a level; the job has the higher number.
    private string JobName(int index) =>
        _dataManager.GetExcelSheet<ClassJob>().LastOrDefault(x => x.ExpArrayIndex == index && !x.Abbreviation.IsEmpty)
            .Abbreviation.ExtractText();

    private static unsafe long Gil() => InventoryManager.Instance() is var inventory && inventory != null ? inventory->GetGil() : 0;
}
