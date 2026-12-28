// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Objects.SubKinds;
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace Questionable.Controller;

// Keeps the others alive in fights that are lost when one of them is defeated.
[RegisterSingleton]
internal sealed class AllyCare(
    CombatController combat,
    BossModIpc bossMod,
    FightMemory fightMemory,
    BattleGuide battleGuide,
    IObjectTable objectTable,
    ITargetManager targetManager,
    ICondition condition,
    ILogger<AllyCare> logger)
{
    // Tanks learn it at level 15.
    private const uint Provoke = 7533;
    private const byte ProvokeLevel = 15;
    private const float ProvokeRange = 25;
    // Someone who is gone was defeated if there was no more left than this.
    private const float AlmostDead = 0.15f;
    private static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(250);

    private readonly Dictionary<ulong, (string Name, float Health, HashSet<uint> Attackers)> _victims = [];
    private readonly PickWatch _pickWatch = new();
    private DateTime _nextLook;
    private bool _fought;

    // Who was defeated in the last fight.
    public string? Fallen { get; private set; }

    // Which kinds of enemies did it.
    public IReadOnlyList<uint> Killers { get; private set; } = [];

    public void Update()
    {
        bool questBattle = bossMod.HasQuestBattle;
        bool fights = condition[ConditionFlag.InCombat] && !condition[ConditionFlag.Unconscious] && (questBattle || combat.IsRunning);
        DateTime now = DateTime.Now;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        NoteFallen();
        if (battleGuide.Leads)
            return;

        if (!fights || objectTable[0] is not IPlayerCharacter player)
        {
            if (!condition[ConditionFlag.InCombat])
                _fought = false;
            bossMod.PickTargets(boss: true);
            return;
        }

        if (!_fought)
        {
            _fought = true;
            (Fallen, Killers) = (null, []);
            _victims.Clear();
        }

        List<IBattleNpc> threats = FindThreats(player, fightMemory.Lesson);
        if (questBattle)
            Help(threats, player, now);
        else
            Taunt(threats, player);
    }

    // The enemies of everybody who needs help, those that are nearly defeated first.
    private List<IBattleNpc> FindThreats(IPlayerCharacter player, FightLesson lesson)
    {
        float own = Allies.HealthOf(player);
        List<IBattleNpc> threats = [];
        Dictionary<ulong, HashSet<uint>> attackers = [];
        foreach (IBattleNpc enemy in objectTable.OfType<IBattleNpc>())
        {
            if (!enemy.IsTargetable || Vector3.Distance(enemy.Position, player.Position) > lesson.HelpsWithin || Allies.VictimOf(enemy) is not { } ally)
                continue;

            float health = Allies.HealthOf(ally);
            if (!attackers.TryGetValue(ally.GameObjectId, out HashSet<uint>? kinds))
                attackers[ally.GameObjectId] = kinds = [];
            kinds.Add(enemy.NameId);
            _victims[ally.GameObjectId] = (ally.Name.ToString(), health, kinds);
            if (Allies.NeedHelp(health, own, lesson))
                threats.Add(enemy);
        }

        return Order(threats, lesson.Killers, x => x.NameId, x => x.CurrentHp);
    }

    // What defeated someone the last time comes first.
    internal static List<T> Order<T>(IEnumerable<T> threats, IReadOnlyList<uint> killers, Func<T, uint> kind, Func<T, uint> health) =>
        [.. threats.OrderByDescending(x => killers.Contains(kind(x))).ThenBy(health)];

    private void NoteFallen()
    {
        foreach ((ulong id, (string name, float health, HashSet<uint> attackers)) in _victims)
        {
            IGameObject? ally = objectTable.SearchById(id);
            if (ally is not ICharacter { IsDead: false, CurrentHp: > 0 } && (ally != null || health <= AlmostDead) && Fallen == null)
            {
                (Fallen, Killers) = (name, [.. attackers]);
                logger.LogInformation("{Ally} was defeated by {Enemies}", name, string.Join(", ", attackers));
            }
        }
    }

    // Boss Mod always fights the nearest enemy.
    private void Help(List<IBattleNpc> threats, IPlayerCharacter player, DateTime now)
    {
        IReadOnlyList<uint> killers = fightMemory.Lesson.Killers;
        IBattleNpc? pick = threats.FirstOrDefault();
        // Going back and forth between enemies defeats none of them.
        if (threats.Find(x => x.GameObjectId == targetManager.Target?.GameObjectId) is { } current &&
            (killers.Contains(current.NameId) || !killers.Contains(pick!.NameId)))
            pick = current;
        if (!_pickWatch.MayFight(pick?.GameObjectId, pick?.CurrentHp ?? 0, now) || pick == null)
        {
            bossMod.PickTargets(boss: true);
            return;
        }

        if (!bossMod.PickTargets(boss: false) || targetManager.Target?.GameObjectId == pick.GameObjectId)
            return;

        logger.LogInformation("Helping {Ally} against {Enemy}, own health {Health:P0}", Allies.VictimOf(pick)?.Name, pick.Name, Allies.HealthOf(player));
        targetManager.Target = pick;
    }

    // In quest battles Boss Mod does it.
    private unsafe void Taunt(List<IBattleNpc> threats, IPlayerCharacter player)
    {
        if (player.Level < ProvokeLevel || !FightCare.IsTank((Job)player.ClassJob.RowId))
            return;

        ActionManager* actions = ActionManager.Instance();
        if (threats.Find(x => Vector3.Distance(x.Position, player.Position) <= ProvokeRange) is { } enemy &&
            actions->GetActionStatus(ActionType.Action, Provoke, enemy.GameObjectId) == 0 &&
            actions->UseAction(ActionType.Action, Provoke, enemy.GameObjectId))
            logger.LogInformation("Provoked {Enemy}", enemy.Name);
    }
}
