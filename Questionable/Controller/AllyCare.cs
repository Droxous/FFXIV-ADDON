// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Objects.SubKinds;
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using Questionable.Controller.Steps.Interactions;

namespace Questionable.Controller;

// Keeps the others alive in fights that are lost when one of them is defeated.
[RegisterSingleton]
internal sealed class AllyCare(
    CombatController combat,
    BossModIpc bossMod,
    QuestBattle.RetryCounter questBattles,
    IObjectTable objectTable,
    ITargetManager targetManager,
    ICondition condition,
    ILogger<AllyCare> logger)
{
    // Tanks learn it at level 15.
    private const uint Provoke = 7533;
    private const byte ProvokeLevel = 15;
    private const float ProvokeRange = 25;
    private const float Near = 30;
    // Someone who is gone was defeated if there was no more left than this.
    private const float AlmostDead = 0.15f;
    private static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(250);

    private readonly Dictionary<ulong, (string Name, float Health)> _victims = [];
    private readonly PickWatch _pickWatch = new();
    private DateTime _nextLook;
    private bool _fought;

    // Who was defeated in the last fight.
    public string? Fallen { get; private set; }

    public void Update()
    {
        bool questBattle = bossMod.HasQuestBattle;
        bool fights = condition[ConditionFlag.InCombat] && !condition[ConditionFlag.Unconscious] && (questBattle || combat.IsRunning);
        DateTime now = DateTime.Now;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        NoteFallen();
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
            Fallen = null;
            _victims.Clear();
        }

        List<IBattleNpc> threats = FindThreats(player, questBattle ? questBattles.Failures > 0 : combat.IsCareful);
        if (questBattle)
            Help(threats, player, now);
        else
            Taunt(threats, player);
    }

    // The enemies of everybody who needs help, those that are nearly defeated first.
    private List<IBattleNpc> FindThreats(IPlayerCharacter player, bool careful)
    {
        float own = Allies.HealthOf(player);
        List<IBattleNpc> threats = [];
        foreach (IBattleNpc enemy in objectTable.OfType<IBattleNpc>())
        {
            if (!enemy.IsTargetable || Vector3.Distance(enemy.Position, player.Position) > Near || Allies.VictimOf(enemy) is not { } ally)
                continue;

            float health = Allies.HealthOf(ally);
            _victims[ally.GameObjectId] = (ally.Name.ToString(), health);
            if (Allies.NeedHelp(health, own, careful))
                threats.Add(enemy);
        }

        threats.Sort((x, y) => x.CurrentHp.CompareTo(y.CurrentHp));
        return threats;
    }

    private void NoteFallen()
    {
        foreach ((ulong id, (string name, float health)) in _victims)
        {
            IGameObject? ally = objectTable.SearchById(id);
            if (ally is not ICharacter { IsDead: false, CurrentHp: > 0 } && (ally != null || health <= AlmostDead) && Fallen == null)
            {
                Fallen = name;
                logger.LogInformation("{Ally} was defeated", name);
            }
        }
    }

    // Boss Mod always fights the nearest enemy.
    private void Help(List<IBattleNpc> threats, IPlayerCharacter player, DateTime now)
    {
        IBattleNpc? pick = threats.Find(x => x.GameObjectId == targetManager.Target?.GameObjectId) ?? threats.FirstOrDefault();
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
