using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using BattleNpcSubKind = Dalamud.Game.ClientState.Objects.Enums.BattleNpcSubKind;

namespace Questionable.Controller;

[RegisterSingleton]
internal sealed class CombatController : IDisposable
{
    public enum EStatus
    {
        NotStarted,
        InCombat,
        Moving,
        Complete
    }

    private const float MaxTargetRange = 55f;
    private const float MaxNameplateRange = 50f;
    private static readonly TimeSpan NoTargetGrace = TimeSpan.FromSeconds(10);
    // Above what any enemy that doesn't fight gets.
    private const int EnmityPriority = 125;
    private const int AttackerPriority = 150;
    // Attacks someone who needs help.
    private const int ThreatPriority = 300;
    internal static readonly TimeSpan CountWait = TimeSpan.FromSeconds(1.5);
    private const int MostLeftOut = 5;
    private static readonly TimeSpan DistanceEvery = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan AmbushWait = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan SpawnWait = TimeSpan.FromSeconds(4);
    private readonly ChatFunctions _chatFunctions;
    private readonly GameFunctions _gameFunctions;
    private readonly IClientState _clientState;

    private readonly List<ICombatModule> _modules;
    private readonly ICondition _condition;
    private readonly ILogger<CombatController> _logger;
    private readonly MovementController _movementController;
    private readonly IObjectTable _objectTable;
    private readonly QuestFunctions _questFunctions;
    private readonly IFramework _framework;
    private readonly ITargetManager _targetManager;
    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly FightMemory _fightMemory;

    private CurrentFight? _currentFight;
    private ICombatModule? _pendingCleanup;
    private bool _cleanupFailureLogged;
    private ulong? _lastTargetId;
    private DateTime? _diedAt;
    private List<byte>? _previousQuestVariables;
    private bool _wasInCombat;
    private DateTime? _noTargetSince;
    private bool _noTargetLogged;
    private readonly FightWatch _fightWatch = new();
    private readonly ReachWatch _reachWatch = new();
    private readonly RestWatch _restWatch = new();
    private readonly LeftOutEnemies _leftOut = new();
    private readonly LossWatch _lossWatch = new();
    private readonly KindWatch _kindWatch = new();
    private IList<QuestWorkValue?>? _settled;

    public CombatController(
        IEnumerable<ICombatModule> combatModules,
        MovementController movementController,
        ITargetManager targetManager,
        IObjectTable objectTable,
        ICondition condition,
        IClientState clientState,
        QuestFunctions questFunctions,
        ChatFunctions chatFunctions,
        GameFunctions gameFunctions,
        IFramework framework,
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        FightMemory fightMemory,
        ILogger<CombatController> logger)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _fightMemory = fightMemory;
        _modules = [.. combatModules];
        _movementController = movementController;
        _targetManager = targetManager;
        _objectTable = objectTable;
        _condition = condition;
        _clientState = clientState;
        _questFunctions = questFunctions;
        _chatFunctions = chatFunctions;
        _gameFunctions = gameFunctions;
        _framework = framework;
        _logger = logger;

        _clientState.TerritoryChanged += OnTerritoryChanged;
    }

    public bool IsRunning => _currentFight != null;
    // Walking to the enemies and waiting afterwards aren't part of it.
    public bool IsFighting => IsRunning && _condition[ConditionFlag.InCombat];
    public bool IsOutOfReach => _reachWatch.IsOut;
    public bool IsResting => _currentFight != null && _restWatch.IsResting;
    // Only once the fight is over.
    public bool WasLost => _lossWatch.IsLost;
    // The quest wants none of this step's enemies anymore, although its flags say otherwise.
    internal bool IsSettled(IList<QuestWorkValue?> flags) => ReferenceEquals(_settled, flags);
    public bool HasEnemy => _targetManager.Target is IBattleNpc { IsDead: false };

    private static readonly Dictionary<ECombatModule, (string Name, string InternalName)> CombatPlugins = new()
    {
        [ECombatModule.BossMod] = ("Boss Mod", "BossMod"),
        [ECombatModule.WrathCombo] = ("Wrath Combo", WrathComboModule.PluginName),
    };

    internal static LocalText CantFightMessage =>
        _LE("This step is a fight, but you're on a crafter or gatherer. Switch to a combat job, then press Start.");

    internal static bool CantFight(Job job) => job is >= Job.CRP and <= Job.FSH;

    internal static LocalText NoModuleMessage(ECombatModule picked) => CombatPlugins.TryGetValue(picked, out var plugin)
        ? _LE("{0} is the combat plugin, but it didn't take this fight. Check that it's installed and loaded on the Plugins page.", plugin.Name)
        : _LE("No combat plugin is set up for this fight. Pick one on the Basics page.");

    private void LogNoModule()
    {
        ECombatModule picked = _configuration.General.CombatModule;
        if (!CombatPlugins.TryGetValue(picked, out var plugin))
            return;

        string internalName = picked == ECombatModule.BossMod
            ? BossModIpc.FindLoaded(_pluginInterface.InstalledPlugins) ?? plugin.InternalName
            : WrathComboModule.IsInstalled(_pluginInterface.InstalledPlugins) ? plugin.InternalName : Brand.CombatPlugin;
        IExposedPlugin? installed = _pluginInterface.InstalledPlugins.FirstOrDefault(x => x.InternalName == internalName);
        _logger.LogWarning("Combat plugin {Plugin} didn't take the fight: installed {Installed}, loaded {Loaded}, version {Version}",
            internalName, installed != null, installed?.IsLoaded == true, installed?.Version);
    }
    public bool HasPendingCleanup => _pendingCleanup != null;
    private LocalText? _block;
    public string? BlockReason => _block?.Shown;

    public void Dispose()
    {
        _clientState.TerritoryChanged -= OnTerritoryChanged;
        IpcInvoke.TryOnFrameworkThread(_framework, () => Stop("Dispose"), _logger);
    }

    public bool Start(CombatData combatData)
    {
        Stop("Starting combat");
        if (HasPendingCleanup)
            throw new TaskException(_block!.Value);
        if (combatData.SpawnType == EEnemySpawnType.FinishCombatIfAny && !_condition[ConditionFlag.InCombat])
            return false;
        if (_objectTable[0] is IPlayerCharacter player && CantFight((Job)player.ClassJob.RowId))
            throw new NeedsPlayerException(CantFightMessage);

        ICombatModule? combatModule = null;
        if (combatData.CombatItemUse != null)
            combatModule = _modules.OfType<ItemUseModule>().FirstOrDefault(x => x.CanHandleFight(combatData));
        // Combat plugins only use job skills, and those don't work from the armor (2639).
        combatModule ??= _modules.OfType<MagitekArmorModule>().FirstOrDefault(x => x.CanHandleFight(combatData));
        combatModule ??= _modules.FirstOrDefault(x => x.CanHandleFight(combatData));
        if (combatModule == null)
        {
            LogNoModule();
            throw new NeedsPlayerException(NoModuleMessage(_configuration.General.CombatModule));
        }
        _logger.LogInformation("Combat module: {CombatModule}", combatModule);

        // Record cleanup first: a throwing start can still hold resources.
        _pendingCleanup = combatModule;
        try
        {
            if (!combatModule.Start(combatData))
                throw new TaskException(_LE("{0} refused to start the fight.", combatModule.Name));

            _currentFight = new()
            {
                Module = combatModule,
                Data = combatData,
                StartedAt = DateTime.Now,
                LastDistanceCheck = DateTime.Now,
                Search = combatData.SearchFrom is { } spot ? new(spot) : null,
            };
            _wasInCombat =
                combatData.SpawnType is EEnemySpawnType.QuestInterruption or EEnemySpawnType.FinishCombatIfAny;
            _noTargetSince = null;
            _noTargetLogged = false;
            _fightWatch.Begin();
            _reachWatch.Begin();
            _restWatch.Begin();
            _lossWatch.Begin();
            _kindWatch.Begin();
            _settled = null;
            ResetTracking();
            _pendingCleanup = null;
            return true;
        }
        catch
        {
            Stop("Combat startup failed");
            throw;
        }
    }

    internal bool WalksOn => _fightWatch.WalksOn(DateTime.Now);

    public EStatus Update()
    {
        if (HasPendingCleanup)
            throw new TaskException(_block ?? _LE("Waiting for combat cleanup."));
        if (_currentFight == null)
            return EStatus.Complete;

        try
        {
            _currentFight.Module.VerifyActive();
            return UpdateCurrentFight();
        }
        catch (Exception e)
        {
            Stop("Combat interrupted");
            if (e is TaskException)
                throw;
            throw new TaskException(_LE("Combat provider failed; quest execution stopped."), e);
        }
    }

    private EStatus UpdateCurrentFight()
    {
        if (_currentFight == null)
            return EStatus.Complete;
        CountKillOfLastTarget();
        NoteEnemies();
        if (WantsNoMore(_currentFight))
        {
            _movementController.Stop();
            _settled = _currentFight.Data.CompletionQuestVariablesFlags;
            return EStatus.Complete;
        }

        if (LookAround(_currentFight))
            return EStatus.Moving;

        // Fights the quest itself asks for can have long phases where nothing gets hurt.
        if (_currentFight.Data.ElementId == null && _currentFight.Data.SpawnType is EEnemySpawnType.QuestInterruption or EEnemySpawnType.FinishCombatIfAny &&
            _condition[ConditionFlag.InCombat] &&
            _fightWatch.IsHopeless(_targetManager.Target?.GameObjectId, (_targetManager.Target as IBattleNpc)?.CurrentHp ?? 0, DateTime.Now))
        {
            _logger.LogWarning("Nothing was hurt for {Seconds} s, walking on instead; target: {Target}",
                (int)FightWatch.Limit.TotalSeconds, _targetManager.Target?.Name.ToString() ?? "none");
            _movementController.Stop();
            return EStatus.Complete;
        }

        if (_movementController.IsPathRunning ||
            _movementController.StartedAt > DateTime.Now.AddSeconds(-1))
            return EStatus.Moving;

        // Combat plugins never attack from a mount (1121).
        if (_currentFight.Rode && _condition[ConditionFlag.Mounted])
        {
            if (EzThrottler.Throttle("Combat.GetOff", 1000))
                _gameFunctions.Unmount();
            return EStatus.Moving;
        }

        EKill kill = JudgeKill();
        if (kill == EKill.Last && !_condition[ConditionFlag.InCombat])
            return EStatus.Complete;

        if (Rests(_currentFight))
            return EStatus.Moving;

        // Whoever attacks is fought in any case, but nobody new until it's clear that the quest needs more kills.
        bool attackersOnly = kill != EKill.None || _currentFight.Data.AttackersOnly;
        IGameObject? target = _targetManager.Target;
        if (target != null)
        {
            int currentTargetPriority = GetKillPriority(target).Priority;
            IGameObject? nextTarget = FindNextTarget(attackersOnly);
            int nextTargetPriority = nextTarget != null ? GetKillPriority(nextTarget).Priority : 0;

            if (nextTarget == null)
                SetTarget(target: null);
            else if (!nextTarget.Equals(target) && (nextTargetPriority > currentTargetPriority || currentTargetPriority == 0))
                SetTarget(nextTarget);
            // Another enemy may be nearer, but this one is fought to the end.
            else if (!ClosesIn(target) && !IsMovingOrShouldMove(target))
                _currentFight!.Module.Update(target);
        }
        else
        {
            IGameObject? nextTarget = FindNextTarget(attackersOnly);
            if (nextTarget is { IsDead: false })
            {
                SetTarget(nextTarget);
                _noTargetSince = null;
            }
            else if (_condition[ConditionFlag.InCombat])
                LogNoTarget();
        }

        if (_condition[ConditionFlag.InCombat])
        {
            _wasInCombat = true;
            return EStatus.InCombat;
        }

        if (kill == EKill.NotCounted)
            return EStatus.InCombat;

        if (_wasInCombat)
            return EStatus.Complete;

        if (NobodyComes(_currentFight.Data.SpawnType, _targetManager.Target != null, DateTime.Now - _currentFight.StartedAt, IsCounted(_currentFight.Data)))
        {
            _logger.LogInformation("Nothing attacked here, so there is no fight");
            return EStatus.Complete;
        }

        return EStatus.InCombat;
    }

    // Only where the enemies stand around and wait. Nobody has to start the next fight half dead.
    private bool Rests(CurrentFight fight)
    {
        CombatData data = fight.Data;
        bool mayRest = IsFreeHunt(data) && !_condition[ConditionFlag.InCombat] &&
                       (!_wasInCombat || QuestWorkUtils.HasCompletionFlags(data.CompletionQuestVariablesFlags) && !IsQuestSatisfied(data)) &&
                       FindNextTarget(attackersOnly: false) != null;
        float health = _objectTable[0] is ICharacter { MaxHp: > 0 } player ? Allies.HealthOf(player) : 1;
        bool rested = _restWatch.IsResting;
        if (!_restWatch.Needs(health, mayRest, _fightMemory.Lesson is { Deaths: > 0 } lesson ? lesson.RestsBelow : RestWatch.Low, DateTime.Now))
            return false;

        if (!rested)
            _logger.LogInformation("Resting before the next enemy, health is at {Health:P0}", health);
        SetTarget(target: null);
        return true;
    }

    private bool IsQuestSatisfied(CombatData data) =>
        data.ElementId is { } quest && _questFunctions.GetQuestProgressInfo(quest) is { } progress &&
        (progress.Sequence != data.Sequence || QuestWorkUtils.Matches(data.CompletionQuestVariablesFlags, progress));

    private static bool IsFreeHunt(CombatData data) => data is { SpawnType: EEnemySpawnType.OverworldEnemies, Leve: null, FateId: 0 };

    // The way to this enemy didn't work. True: there is another one to fight.
    internal bool LeaveOut()
    {
        if (_currentFight is not { WalksTo: { } enemy } fight || !IsFreeHunt(fight.Data))
            return false;

        fight.WalksTo = null;
        // The place is the problem then, and going around in circles wouldn't help.
        if (fight.LeftOut >= MostLeftOut)
        {
            _leftOut.Clear();
            return false;
        }

        _leftOut.Add(enemy, DateTime.Now);
        if (FindNextTarget(attackersOnly: false) == null)
        {
            _leftOut.Remove(enemy);
            return false;
        }

        fight.LeftOut++;
        _logger.LogInformation("Couldn't get to {Enemy:X8}, leaving it out for a while", enemy);
        if (_targetManager.Target?.GameObjectId == enemy)
            SetTarget(target: null);
        return true;
    }

    private void NoteEnemies()
    {
        if (!EzThrottler.Throttle("Combat.NoteEnemies", 200))
            return;

        foreach (IBattleNpc enemy in _objectTable.OfType<IBattleNpc>())
            if (enemy.IsDead || _condition[ConditionFlag.InCombat] && GetRawKillPriority(enemy).Priority > 0)
                _lossWatch.See(enemy.GameObjectId, enemy.IsDead);
    }

    private static IEnumerable<uint> KindsOf(CombatData data) => data.ComplexCombatDatas.Count > 0
        ? Enumerable.Range(0, data.ComplexCombatDatas.Count).Select(x => (uint)x)
        : data.KillEnemyDataIds;

    // Otherwise it runs from one far away enemy to the next, and wants none of them once it's there (286).
    private unsafe bool WantsNoMore(CurrentFight fight)
    {
        CombatData data = fight.Data;
        if (data.SpawnType != EEnemySpawnType.OverworldEnemies || data.ElementId is not { } quest || _objectTable[0] is not { } player ||
            !EzThrottler.Throttle("Combat.NoteKinds", 200))
            return false;

        foreach (IBattleNpc enemy in _objectTable.OfType<IBattleNpc>())
        {
            if (enemy.IsDead || !enemy.IsTargetable || Vector3.Distance(enemy.Position, player.Position) > KindWatch.Range ||
                KindOf(data, enemy) is not { } kind)
                continue;

            if (_kindWatch.See(kind, enemy.GameObjectId, ((GameObject*)enemy.Address)->NamePlateIconId != 0, DateTime.Now))
                _logger.LogInformation("{Enemy} has no quest marker anymore, so the quest needs no more of them", enemy.Name);
        }

        if (_condition[ConditionFlag.InCombat] || !QuestWorkUtils.HasCompletionFlags(data.CompletionQuestVariablesFlags) ||
            !IsAllDone(KindsOf(data), x => _kindWatch.IsDone(x) || data.CompletedComplexDatas.Contains((int)x),
                _questFunctions.GetQuestProgressInfo(quest) is { } progress && progress.Sequence == data.Sequence ? progress.Variables : null))
            return false;

        _logger.LogWarning("The quest wants none of this step's enemies anymore, but its flags don't match: {Variables}",
            string.Join(" ", _questFunctions.GetQuestProgressInfo(quest)?.Variables ?? []));
        return true;
    }

    // Before the first kill counted, a missing marker says nothing.
    internal static bool IsAllDone(IEnumerable<uint> kinds, Func<uint, bool> isDone, IReadOnlyList<byte>? variables) =>
        variables?.Any(x => x != 0) == true && kinds.ToList() is { Count: > 0 } all && all.All(isDone);

    private static uint? KindOf(CombatData data, IBattleNpc enemy)
    {
        uint baseId = GameFunctions.GetBaseId(enemy);
        if (data.ComplexCombatDatas.Count == 0)
            return data.KillEnemyDataIds.Contains(baseId) ? baseId : null;

        int index = data.ComplexCombatDatas.FindIndex(x => !x.IgnoreQuestMarker && x.DataId == baseId && (x.NameId == null || x.NameId == enemy.NameId));
        return index < 0 ? null : (uint)index;
    }

    internal enum EKill
    {
        // Nothing has just been killed, or the quest needs more.
        None,
        // The quest hasn't counted the kill yet.
        NotCounted,
        // The quest needs no more of them.
        Last,
    }

    private EKill JudgeKill()
    {
        if (_currentFight is not { Data: { SpawnType: EEnemySpawnType.OverworldEnemies, ElementId: { } elementId } data })
            return EKill.None;

        IGameObject? target = _targetManager.Target;
        if (target != null)
            _lastTargetId = target.GameObjectId;
        if (_lastTargetId is not { } lastTargetId)
            return EKill.None;

        IGameObject? enemy = target ?? _objectTable.FirstOrDefault(x => x.GameObjectId == lastTargetId);
        if (enemy is not { IsDead: true })
        {
            _diedAt = null;
            if (enemy == null)
                _lastTargetId = null;
            return EKill.None;
        }

        _diedAt ??= DateTime.Now;
        QuestProgressInfo? progress = _questFunctions.GetQuestProgressInfo(elementId);
        bool needsNoMore = progress != null && (progress.Sequence != data.Sequence ||
            QuestWorkUtils.HasCompletionFlags(data.CompletionQuestVariablesFlags) && QuestWorkUtils.Matches(data.CompletionQuestVariablesFlags, progress));
        bool counted = progress == null || _previousQuestVariables == null || !progress.Variables.SequenceEqual(_previousQuestVariables);
        EKill kill = JudgeKill(needsNoMore, counted, DateTime.Now - _diedAt.Value);
        if (kill == EKill.None && counted && target == null)
            ResetTracking();
        return kill;
    }

    // Not every kill counts, and its corpse stays for a long time.
    internal static EKill JudgeKill(bool needsNoMore, bool counted, TimeSpan dead) =>
        needsNoMore ? EKill.Last : counted || dead > CountWait ? EKill.None : EKill.NotCounted;

    internal bool IsLookingAround => _currentFight?.Search is { IsWalking: true };

    private bool LookAround(CurrentFight fight)
    {
        if (fight.Search is not { } search)
            return false;
        if (search.IsWalking)
        {
            if (_movementController.IsPathRunning && !_condition[ConditionFlag.InCombat] &&
                (!EzThrottler.Throttle("Combat.LookAround", 250) || FindNextTarget(attackersOnly: false) == null))
                return true;

            search.IsWalking = false;
            if (_movementController.IsPathRunning)
                _movementController.Stop();
        }

        bool alone = !_condition[ConditionFlag.InCombat] && !_movementController.IsPathRunning &&
                     FindNextTarget(attackersOnly: false) == null;
        if (search.Next(alone, DateTime.Now) is not { } place)
            return false;

        _logger.LogInformation("None of the enemies are here, looking around at {Place}", place);
        search.IsWalking = true;
        _movementController.NavigateTo(EMovementType.Combat, dataId: null, place, new()
        {
            StopDistance = 10,
            VerticalStopDistance = float.MaxValue,
        });
        return true;
    }

    // An ambush that starts while still riding in is fought as an interruption and never comes back (939).
    // Only some of the objects a quest lists bring an enemy (1235).
    internal static bool NobodyComes(EEnemySpawnType spawnType, bool hasTarget, TimeSpan waited, bool counted) =>
        !hasTarget && (counted ? waited >= SpawnWait : spawnType == EEnemySpawnType.AutoOnEnterArea && waited >= AmbushWait);

    private bool IsCounted(CombatData data) =>
        data.ElementId is { } id && _questFunctions.GetQuestProgressInfo(id) is { } progress &&
        QuestWorkUtils.Matches(data.CompletionQuestVariablesFlags, progress);

    // A fight that never picks a target leaves no trace otherwise (5220).
    private void LogNoTarget()
    {
        _noTargetSince ??= DateTime.Now;
        if (_noTargetLogged || DateTime.Now - _noTargetSince < NoTargetGrace || _currentFight == null)
            return;

        _noTargetLogged = true;
        Vector3 own = _objectTable[0]?.Position ?? Vector3.Zero;
        List<string> nearby = [.. _objectTable.OfType<IBattleNpc>()
            .Where(x => Vector3.Distance(x.Position, own) < MaxTargetRange)
            .Select(x => Describe(x, own))];
        IEnumerable<uint> wanted = _currentFight.Data.KillEnemyDataIds
            .Concat(_currentFight.Data.ComplexCombatDatas.Select(x => x.DataId));
        _logger.LogWarning("In combat for {Seconds} s with nothing to target; wanted {Wanted}; nearby: {Nearby}",
            (int)NoTargetGrace.TotalSeconds, string.Join(",", wanted), nearby.Count > 0 ? string.Join("; ", nearby) : "none");
    }

    private unsafe string Describe(IBattleNpc npc, Vector3 own)
    {
        GameObject* gameObject = (GameObject*)npc.Address;
        (int priority, string reason) = GetKillPriority(npc);
        return string.Create(CultureInfo.InvariantCulture,
            $"{npc.Name} base {GameFunctions.GetBaseId(npc)} kind {npc.BattleNpcKind} marker {gameObject->NamePlateIconId} fate {gameObject->FateId} targetable {npc.IsTargetable} on me {npc.TargetObjectId == _objectTable[0]?.GameObjectId} {Vector3.Distance(npc.Position, own):0} y: {priority} {reason}");
    }

    private IGameObject? FindNextTarget(bool attackersOnly)
    {
        if (_currentFight == null)
            return null;

        List<ComplexCombatData> complexCombatData = _currentFight.Data.ComplexCombatDatas;
        if (complexCombatData.Count > 0)
        {
            for (int i = 0; i < complexCombatData.Count; ++i)
            {
                if (_currentFight.Data.CompletedComplexDatas.Contains(i))
                    continue;

                ComplexCombatData condition = complexCombatData[i];
                if (condition.RewardItemId != null && condition.RewardItemCount != null)
                {
                    unsafe
                    {
                        InventoryManager* inventoryManager = InventoryManager.Instance();
                        if (inventoryManager->GetInventoryItemCount(condition.RewardItemId.Value) >=
                            condition.RewardItemCount.Value)
                        {
                            _logger.LogInformation(
                                "Complex combat condition fulfilled: itemCount({ItemId}) >= {ItemCount}",
                                condition.RewardItemId, condition.RewardItemCount);
                            _currentFight.Data.CompletedComplexDatas.Add(i);
                            continue;
                        }
                    }
                }

                if (QuestWorkUtils.HasCompletionFlags(condition.CompletionQuestVariablesFlags) &&
                    _currentFight.Data.ElementId is QuestId questId)
                {
                    QuestProgressInfo? questWork = _questFunctions.GetQuestProgressInfo(questId);
                    if (questWork != null &&
                        QuestWorkUtils.Matches(condition.CompletionQuestVariablesFlags, questWork))
                    {
                        _logger.LogInformation("Complex combat condition fulfilled: QuestWork matches");
                        _currentFight.Data.CompletedComplexDatas.Add(i);
                    }
                }
            }
        }

        Vector3? playerPosition = _objectTable[0]?.Position;
        if (playerPosition == null)
            return null;

        return _objectTable.Select(x => new
        {
            GameObject = x,
            GetKillPriority(x).Priority,
            Distance = Vector3.Distance(x.Position, playerPosition.Value)
        })
            .Where(x => x.Priority > (attackersOnly ? EnmityPriority - 1 : 0))
            .OrderByDescending(x => x.Priority >= ThreatPriority)
            .ThenByDescending(x => x.Priority >= EnmityPriority)
            .ThenBy(x => x.Distance)
            .ThenByDescending(x => x.Priority)
            .Select(x => x.GameObject)
            .FirstOrDefault();
    }

    public unsafe (int Priority, string Reason) GetKillPriority(IGameObject gameObject)
    {
        (int? rawPriority, string reason) = GetRawKillPriority(gameObject);
        if (rawPriority == null)
            return (0, reason);

        if (gameObject is IBattleNpc battleNpc && battleNpc.StatusFlags.HasFlag(StatusFlags.InCombat))
        {
            // Guards fight all kinds of enemies around the world.
            if (_currentFight?.Data.SpawnType != EEnemySpawnType.OverworldEnemies &&
                (rawPriority > 0 || ((GameObject*)gameObject.Address)->NamePlateIconId != 0) &&
                Allies.VictimOf(gameObject) is { } ally && _objectTable[0] is ICharacter player)
                return Allies.NeedHelp(Allies.HealthOf(ally), Allies.HealthOf(player), _fightMemory.Lesson)
                    ? (rawPriority.Value + ThreatPriority, reason + "/" + "Threat")
                    : (rawPriority.Value + EnmityPriority, reason + "/" + "Attacks an ally");

            if (gameObject.TargetObjectId == _objectTable[0]?.GameObjectId)
                return (rawPriority.Value + AttackerPriority, reason + "/" + "Targeted");

            Hater haters = UIState.Instance()->Hater;
            for (int i = 0; i < haters.HaterCount; ++i)
            {
                HaterInfo hater = haters.Haters[i];
                if (hater.EntityId == gameObject.GameObjectId)
                    return (rawPriority.Value + EnmityPriority, reason + "/" + "Enmity");
            }
        }

        return (rawPriority.Value, reason);
    }

    private unsafe (int? Priority, string Reason) GetRawKillPriority(IGameObject gameObject)
    {
        if (_currentFight == null)
            return (null, "Not Fighting");

        if (gameObject is IBattleNpc battleNpc)
        {
            if (!_currentFight.Module.CanAttack(battleNpc))
                return (null, "Can't attack");

            if (battleNpc.IsDead)
                return (null, "Dead");

            if (!battleNpc.IsTargetable)
                return (null, "Untargetable");

            // Whoever attacks is near enough to fight back.
            if (IsFreeHunt(_currentFight.Data) && gameObject.TargetObjectId != _objectTable[0]?.GameObjectId &&
                _leftOut.Contains(gameObject.GameObjectId, DateTime.Now))
                return (null, "Out of reach");

            List<ComplexCombatData> complexCombatData = _currentFight.Data.ComplexCombatDatas;
            GameObject* gameObjectStruct = (GameObject*)gameObject.Address;
            if (gameObjectStruct->FateId != 0 &&
                gameObject.TargetObjectId != _objectTable[0]?.GameObjectId &&
                _currentFight.Data.SpawnType != EEnemySpawnType.FateEnemies)
                return (null, "FATE mob");

            if (_currentFight.Data.FateId is not 0 and var fateId)
                return !CanBeAttacked(gameObjectStruct) ? (null, "Not an enemy")
                    : gameObjectStruct->FateId == fateId ? (90, "FATE")
                    : gameObject.TargetObjectId == _objectTable[0]?.GameObjectId ? (80, "Attacks the player")
                    : (null, "Not in the FATE");

            if (_currentFight.Data.Leve is { } leve)
                return !CanBeAttacked(gameObjectStruct) ? (null, "Not an enemy")
                    : gameObject.TargetObjectId == _objectTable[0]?.GameObjectId ? (80, "Attacks the player")
                    : leve.LeftOut.Contains(gameObject.GameObjectId) ? (null, "Left out")
                    : LeveFunctions.IsEnemy(gameObject, leve.Entry) ? (90, "Leve")
                    : (null, "Not in the leve");

            // The same enemy also roams outside the FATE, where kills don't count.
            if (_currentFight.Data.SpawnType == EEnemySpawnType.FateEnemies && gameObjectStruct->FateId == 0)
                return (0, "Not in FATE");


            Vector3 ownPosition = _objectTable[0]?.Position ?? Vector3.Zero;
            bool expectQuestMarker;
            if (_currentFight.Data.SpawnType == EEnemySpawnType.FinishCombatIfAny)
                expectQuestMarker = false;
            else if (_currentFight.Data.SpawnType == EEnemySpawnType.OverworldEnemies &&
                     Vector3.Distance(ownPosition, battleNpc.Position) >= MaxNameplateRange)
                expectQuestMarker = false;
            else
                expectQuestMarker = true;

            if (complexCombatData.Count > 0)
            {
                for (int i = 0; i < complexCombatData.Count; ++i)
                {
                    if (_currentFight.Data.CompletedComplexDatas.Contains(i))
                        continue;

                    if ((expectQuestMarker || _kindWatch.IsDone((uint)i)) &&
                        !complexCombatData[i].IgnoreQuestMarker &&
                        gameObjectStruct->NamePlateIconId == 0)
                        continue;

                    if (complexCombatData[i].DataId == GameFunctions.GetBaseId(battleNpc) &&
                        (complexCombatData[i].NameId == null || complexCombatData[i].NameId == battleNpc.NameId))
                    {
                        return (100, "CCD");
                    }
                }
            }
            else
            {
                if ((!expectQuestMarker && !_kindWatch.IsDone(GameFunctions.GetBaseId(battleNpc)) || gameObjectStruct->NamePlateIconId != 0 || _currentFight.Data.SpawnType == EEnemySpawnType.FateEnemies) &&
                    _currentFight.Data.KillEnemyDataIds.Contains(GameFunctions.GetBaseId(battleNpc)))
                {
                    if (_currentFight.Data.SpawnType == EEnemySpawnType.FateEnemies && !PlayerState.Instance()->IsLevelSynced && EzThrottler.Throttle("lsync", miliseconds: 1000))
                        _chatFunctions.ExecuteCommand("/lsync");
                    return (90, "KED");
                }
            }

            if (battleNpc.BattleNpcKind is BattleNpcSubKind.BNpcPart or BattleNpcSubKind.Combatant)
            {
                if (gameObjectStruct->NamePlateIconId is 60093 or 60732)
                    return (null, "FATE NPC");

                return (0, "Not part of quest");
            }

            return (null, "Wrong BattleNpcKind");
        }

        return (null, "Not BattleNpc");
    }

    // Also false for the people a FATE wants protected.
    internal static unsafe bool CanBeAttacked(GameObject* gameObject)
    {
        const uint anyAttack = 142;
        return ActionManager.CanUseActionOnTarget(anyAttack, gameObject);
    }

    private void CountKillOfLastTarget()
    {
        if (_currentFight?.LastTargetId is not { } lastTargetId)
            return;

        if (_objectTable.FirstOrDefault(x => x.GameObjectId == lastTargetId) is not IBattleNpc { IsDead: true } battleNpc ||
            !_currentFight.CountedKills.Add(lastTargetId))
            return;

        _currentFight.LeftOut = 0;

        List<ComplexCombatData> complexCombatData = _currentFight.Data.ComplexCombatDatas;
        for (int i = 0; i < complexCombatData.Count; ++i)
        {
            ComplexCombatData condition = complexCombatData[i];
            if (!condition.IgnoreQuestMarker || condition.MinimumKillCount is not { } minimumKillCount ||
                _currentFight.Data.CompletedComplexDatas.Contains(i))
                continue;

            if (condition.DataId != GameFunctions.GetBaseId(battleNpc) ||
                (condition.NameId != null && condition.NameId != battleNpc.NameId))
                continue;

            int kills = _currentFight.KillCounts.GetValueOrDefault(i) + 1;
            _currentFight.KillCounts[i] = kills;
            _logger.LogInformation("Killed {DataId} ({Kills}/{MinimumKillCount})", condition.DataId, kills,
                minimumKillCount);
            if (kills >= minimumKillCount)
            {
                _logger.LogInformation("Complex combat condition fulfilled: killed {Kills}x {DataId}", kills,
                    condition.DataId);
                _currentFight.Data.CompletedComplexDatas.Add(i);
            }

            return;
        }
    }

    private void SetTarget(IGameObject? target)
    {
        if (target == null)
        {
            if (_targetManager.Target != null)
            {
                _logger.LogInformation("Clearing target");
                _targetManager.Target = null;
            }

            return;
        }

        Vector3? playerPosition = _objectTable[0]?.Position;
        if (playerPosition == null)
            return;

        float distance = Vector3.Distance(playerPosition.Value, target.Position);
        if (distance > MaxTargetRange)
        {
            _logger.LogInformation("Moving to target, distance: {Distance:N2}", distance);
            MoveToTarget(target);
        }
        else
        {
            _logger.LogInformation("Setting target to {TargetName} ({TargetId:X8})", target.Name.ToString(),
                target.GameObjectId);
            _targetManager.Target = target;
            if (_currentFight != null)
                _currentFight.LastTargetId = target.GameObjectId;
            MoveToTarget(target);
        }
    }

    private bool IsMovingOrShouldMove(IGameObject gameObject)
    {
        if (_movementController.IsPathRunning)
            return true;

        if (DateTime.Now > _currentFight!.LastDistanceCheck + DistanceEvery)
        {
            MoveToTarget(gameObject);
            _currentFight!.LastDistanceCheck = DateTime.Now;
            return _movementController.IsPathRunning;
        }

        return false;
    }

    // Melee fighters otherwise only throw things (939).
    private bool ClosesIn(IGameObject target)
    {
        if (_currentFight is not { Module.MovesPlayer: true } fight || _objectTable[0] is not IPlayerCharacter player || _condition[ConditionFlag.Mounted])
            return false;

        float distance = Vector3.Distance(player.Position, target.Position);
        float size = player.HitboxRadius + target.HitboxRadius;
        float reach = ReachOf(player.ClassJob.ValueNullable?.Role ?? 0);
        if (!ModuleWalks(movesPlayer: true, fight.Data.SpawnType == EEnemySpawnType.FateEnemies, distance) ||
            !_reachWatch.NeedsWalk(target.GameObjectId, distance - size, reach, player.IsCasting || MayDodge(player.Position), DateTime.Now))
        {
            if (!_reachWatch.GaveUp || target.TargetObjectId == player.GameObjectId || _movementController.IsPathRunning)
                return false;
            fight.WalksTo = target.GameObjectId;
            return LeaveOut();
        }

        fight.WalksTo = target.GameObjectId;
        _logger.LogInformation("The combat plugin stays {Distance:0.0} yalms away from {Target}, walking up to it", distance - size, target.Name);
        try
        {
            _movementController.NavigateTo(EMovementType.Combat, dataId: null, target.Position, new()
            {
                StopDistance = reach - 0.5f + size,
                VerticalStopDistance = float.MaxValue,
                TargetId = target.GameObjectId,
                Optional = true,
            });
        }
        catch (MovementController.PathfindingException e)
        {
            _logger.LogWarning(e, "Couldn't walk up to the enemy");
            return false;
        }

        return true;
    }

    // Tanks and melee need to stand beside the enemy.
    internal static float ReachOf(byte role) => role is 3 or 4 ? 25 : 3;

    // The combat plugin stays out of an area on purpose while something is cast at it.
    private bool MayDodge(Vector3 position) => _objectTable.OfType<IBattleNpc>().Any(x =>
        x.IsCasting && x.StatusFlags.HasFlag(StatusFlags.InCombat) && Vector3.Distance(x.Position, position) < ModuleRange(fate: false) &&
        Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(x.CastActionId) is { CastType: > 1 });

    // Boss Mod only plans 30y around the player (1122), but all of a FATE, where a route of ours fights its movement and fails (1204).
    internal static float ModuleRange(bool fate) => fate ? MaxTargetRange : 30f;

    internal static bool ModuleWalks(bool movesPlayer, bool fate, float distance) => movesPlayer && distance <= ModuleRange(fate);

    // Already mounted here means a quest's own mount, which must stay.
    internal static bool MayRide(bool inCombat, bool mounted, bool mountBlocked) => !inCombat && !mounted && !mountBlocked;

    private void MoveToTarget(IGameObject gameObject)
    {
        IGameObject? player = _objectTable[0];
        if (player == null)
            return;

        float hitboxOffset = player.HitboxRadius + gameObject.HitboxRadius;
        float actualDistance = Vector3.Distance(player.Position, gameObject.Position);
        bool movesPlayer = _currentFight?.Module.MovesPlayer == true;
        bool fate = _currentFight?.Data.SpawnType == EEnemySpawnType.FateEnemies;
        if (ModuleWalks(movesPlayer, fate, actualDistance))
            return;

        bool inArmor = _currentFight?.Module is MagitekArmorModule;
        float maxDistance = movesPlayer ? ModuleRange(fate) - 5f
            : inArmor || ((IPlayerCharacter)player).ClassJob.ValueNullable?.Role is 3 or 4 ? 20f : 2.9f;
        bool outOfRange = actualDistance - hitboxOffset >= maxDistance;
        bool isInLineOfSight = IsInLineOfSight(gameObject);
        if (outOfRange || !isInLineOfSight)
        {
            if (!outOfRange && !isInLineOfSight)
                maxDistance = Math.Min(maxDistance, actualDistance) / 2;

            MovementController.NavigationOptions options = new()
            {
                StopDistance = maxDistance + hitboxOffset - 0.25f,
                VerticalStopDistance = float.MaxValue,
                MayRide = MayRide(_condition[ConditionFlag.InCombat], _condition[ConditionFlag.Mounted], _gameFunctions.IsMountOrSprintBlocked()),
                MayLand = !_condition.Any(ConditionFlag.Swimming, ConditionFlag.Diving),
                TargetId = inArmor ? null : gameObject.GameObjectId,
            };
            if (_currentFight != null)
            {
                _currentFight.Rode |= options.MayRide;
                _currentFight.WalksTo = gameObject.GameObjectId;
            }

            _logger.LogInformation("Moving to {TargetName} ({DataId}) to attack", gameObject.Name,
                GameFunctions.GetBaseId(gameObject));
            try
            {
                // A combat route gets off the armor.
                _movementController.NavigateTo(inArmor ? EMovementType.Quest : EMovementType.Combat, dataId: null, gameObject.Position, options);
            }
            catch (MovementController.PathfindingException e) when (LeaveOut())
            {
                _logger.LogDebug(e, "No way to the enemy, another one is next");
            }
        }
    }

    internal unsafe bool IsInLineOfSight(IGameObject target)
    {
        Vector3 sourcePos = _objectTable[0]!.Position;
        sourcePos.Y += 2;

        Vector3 targetPos = target.Position;
        targetPos.Y += 2;

        Vector3 direction = targetPos - sourcePos;
        float distance = direction.Length();

        direction = Vector3.Normalize(direction);

        Vector3 origin = new(sourcePos.X, sourcePos.Y, sourcePos.Z);
        Vector3 rayDirection = new(direction.X, direction.Y, direction.Z);

        RaycastHit hit;
        int* flags = stackalloc int[] { 0x4000, 0, 0x4000, 0 };
        bool isBlocked =
            Framework.Instance()->BGCollisionModule->RaycastMaterialFilter(&hit, &origin, &rayDirection, distance,
                1, flags);

        return !isBlocked;
    }

    private void ResetTracking()
    {
        _lastTargetId = null;
        _diedAt = null;
        _previousQuestVariables = _currentFight!.Data.ElementId != null
            ? _questFunctions.GetQuestProgressInfo(_currentFight.Data.ElementId)?.Variables
            : null;
    }

    public void Stop(string label)
    {
        using IDisposable? scope = _logger.BeginScope(label);
        CurrentFight? fight = _currentFight;
        _currentFight = null;
        _wasInCombat = false;
        if (fight != null)
        {
            _logger.LogInformation("Stopping current fight");
            _pendingCleanup = fight.Module;
        }
        RetryCleanup();
    }

    public void RetryCleanup()
    {
        if (_pendingCleanup == null)
            return;

        try
        {
            if (_pendingCleanup.Stop())
            {
                _pendingCleanup = null;
                _cleanupFailureLogged = false;
                _block = null;
                return;
            }
            _block = _LE("Waiting for {0} to give back combat control.", _pendingCleanup.Name);
        }
        catch (Exception e)
        {
            _block = _LE("Combat cleanup failed: {0}", e.Message);
            if (!_cleanupFailureLogged)
            {
                _logger.LogWarning(e, "Could not release combat control; keeping cleanup for retry");
                _cleanupFailureLogged = true;
            }
        }
    }

    private void OnTerritoryChanged(uint territoryId) => Stop("TerritoryChanged");

    private sealed class CurrentFight
    {
        public required ICombatModule Module { get; init; }
        public required CombatData Data { get; init; }
        public required DateTime StartedAt { get; init; }
        public required DateTime LastDistanceCheck { get; set; }
        public ulong? LastTargetId { get; set; }
        public ulong? WalksTo { get; set; }
        // Enemies nobody got to since the last kill.
        public int LeftOut { get; set; }
        public bool Rode { get; set; }
        public EnemySearch? Search { get; init; }
        public HashSet<ulong> CountedKills { get; } = [];
        public Dictionary<int, int> KillCounts { get; } = [];
    }

    // LeftOut: nobody gets to them.
    public sealed record LeveEnemies(ushort Entry, IReadOnlySet<ulong> LeftOut);

    public sealed class CombatData
    {
        public required ElementId? ElementId { get; init; }
        public required int Sequence { get; init; }
        public required IList<QuestWorkValue?> CompletionQuestVariablesFlags { get; init; }
        public required EEnemySpawnType SpawnType { get; init; }
        public required List<uint> KillEnemyDataIds { get; init; }
        public required List<ComplexCombatData> ComplexCombatDatas { get; init; }
        public required CombatItemUse? CombatItemUse { get; init; }
        // Any enemy of this FATE.
        public ushort FateId { get; init; }
        // Any enemy of this leve.
        public LeveEnemies? Leve { get; init; }
        // Where to look around when nobody is there.
        public Vector3? SearchFrom { get; init; }
        // Fights back, but starts nothing new.
        public bool AttackersOnly { get; set; }

        public HashSet<int> CompletedComplexDatas { get; } = [];
    }
}
