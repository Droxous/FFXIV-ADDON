// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace Questionable.Controller;

// Boss Mod has no plan for some quest battles, or can't find the way to the next part. Then this picks an enemy and walks there.
[RegisterSingleton]
internal sealed class BattleGuide(
    BossModIpc bossMod,
    MovementController movementController,
    IObjectTable objectTable,
    ITargetManager targetManager,
    ICondition condition,
    RunLog runLog,
    ILogger<BattleGuide> logger)
{
    internal sealed record Enemy(ulong Id, uint Kind, bool IsMarked, float Distance);

    // Protect the others around them: the shield reactors in 'Escape from Castrum Centri' (521).
    private static readonly uint[] KillFirst = [0x883];
    private static readonly HashSet<uint> Unhurtable =
    [
        325, 328, 394, 529, 656, 671, 775, 776, 895, 969, 981, 1570, 1697, 1829, 3039, 3052, 3054, 4175, 4275, 4410, 4539, 4875,
    ];

    private const int GlobalCooldown = 57;
    private const float SightRange = 120;
    // Boss Mod moves for a dodge, which is no reason to walk back at once.
    private const float DodgeRoom = 10;
    private static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan WalkEvery = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan WalkLimit = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan HurtLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LeaveOutFor = TimeSpan.FromSeconds(30);

    private readonly StallWatch _stall = new();
    private readonly Dictionary<ulong, DateTime> _leftOut = [];
    private DateTime _nextLook;
    private DateTime _nextWalk;
    private DateTime _since;
    private ulong? _enemy;
    private uint _health;
    private bool _fights;
    private bool _helped;

    public bool Leads => _enemy != null;

    public void Update()
    {
        DateTime now = DateTime.Now;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        // While Boss Mod still has to be stopped, the player has taken over.
        if (!bossMod.HasQuestBattle || bossMod.HasPendingCleanup || !IsInDuty || IsBusy || objectTable[0] is not IPlayerCharacter player)
        {
            Release();
            if (!bossMod.HasQuestBattle)
            {
                _helped = false;
                _leftOut.Clear();
            }

            return;
        }

        if (_enemy is { } id)
        {
            Lead(id, player, now);
            return;
        }

        (ulong, uint) target = targetManager.Target is IBattleNpc current ? (current.GameObjectId, current.CurrentHp) : default;
        if (!_stall.Update(player.Position, target, player.IsCasting || IsAttacking(), Patience(condition[ConditionFlag.InCombat], _helped), now) ||
            Pick(FindEnemies(player), x => _leftOut.TryGetValue(x, out DateTime until) && now < until) is not { } pick)
            return;

        _enemy = pick.Id;
        _fights = false;
        _since = now;
        _nextWalk = DateTime.MinValue;
        logger.LogInformation("Nothing happens in the quest battle, going for enemy {Kind:X} at {Distance:0} yalms", pick.Kind, pick.Distance);
        if (_helped)
            return;

        _helped = true;
        runLog.Add(ERunEvent.Retry, _LF("Boss Mod stood still in the quest battle, going for '{0}'", objectTable.SearchById(pick.Id)?.Name.ToString() ?? "?"));
    }

    // Outside of a fight, waiting can be part of the story.
    internal static TimeSpan Patience(bool inCombat, bool helped) => TimeSpan.FromSeconds(!inCombat ? 12 : helped ? 3 : 6);

    // What has a quest marker has to be defeated.
    internal static Enemy? Pick(IEnumerable<Enemy> enemies, Func<ulong, bool> isLeftOut) =>
        enemies.Where(x => x.Distance <= SightRange && !isLeftOut(x.Id)).OrderByDescending(x => KillFirst.Contains(x.Kind))
            .ThenByDescending(x => x.IsMarked).ThenBy(x => x.Distance).FirstOrDefault();

    internal static bool NeedsWalk(float gap, float reach, bool fights) => gap > reach + (fights ? DodgeRoom : 0);

    private bool IsInDuty => condition.Any(ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95);

    private bool IsBusy => condition.Any(ConditionFlag.Unconscious, ConditionFlag.OccupiedInEvent, ConditionFlag.OccupiedInQuestEvent,
        ConditionFlag.OccupiedInCutSceneEvent, ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78,
        ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51);

    private static unsafe bool IsAttacking() => ActionManager.Instance()->GetRecastGroupDetail(GlobalCooldown)->IsActive;

    private unsafe IEnumerable<Enemy> FindEnemies(IPlayerCharacter player)
    {
        List<Enemy> found = [];
        foreach (IBattleNpc enemy in objectTable.OfType<IBattleNpc>())
            if (IsFair(enemy) && CombatController.CanBeAttacked((GameObject*)enemy.Address))
                found.Add(new(enemy.GameObjectId, GameFunctions.GetBaseId(enemy), ((GameObject*)enemy.Address)->NamePlateIconId != 0,
                    Vector3.Distance(enemy.Position, player.Position)));
        return found;
    }

    private static bool IsFair(IBattleNpc enemy) =>
        enemy is { IsDead: false, IsTargetable: true, CurrentHp: > 0 } && !enemy.StatusList.Any(x => Unhurtable.Contains(x.StatusId));

    private void Lead(ulong id, IPlayerCharacter player, DateTime now)
    {
        if (objectTable.SearchById(id) is not IBattleNpc enemy || !IsFair(enemy))
        {
            Release();
            return;
        }

        if (targetManager.Target?.GameObjectId != id)
            targetManager.Target = enemy;

        float size = player.HitboxRadius + enemy.HitboxRadius;
        float reach = CombatController.ReachOf(player.ClassJob.ValueNullable?.Role ?? 0);
        bool fights = !NeedsWalk(Vector3.Distance(player.Position, enemy.Position) - size, reach, _fights);
        if (fights != _fights || enemy.CurrentHp < _health)
            _since = now;
        (_fights, _health) = (fights, enemy.CurrentHp);
        if (now - _since > (fights ? HurtLimit : WalkLimit))
        {
            logger.LogInformation("Couldn't {What} {Enemy}, trying another one", fights ? "hurt" : "reach", enemy.Name);
            _leftOut[id] = now + LeaveOutFor;
            Release();
            return;
        }

        bossMod.Guide(fights ? BossModIpc.EGuide.Fight : BossModIpc.EGuide.Walk);
        if (fights)
            movementController.Stop();
        else if (!movementController.IsPathRunning && now >= _nextWalk)
        {
            _nextWalk = now + WalkEvery;
            Walk(enemy, reach - 0.5f + size);
        }
    }

    private void Walk(IBattleNpc enemy, float distance)
    {
        try
        {
            movementController.NavigateTo(EMovementType.Combat, dataId: null, enemy.Position, new()
            {
                StopDistance = distance,
                VerticalStopDistance = float.MaxValue,
                TargetId = enemy.GameObjectId,
                Optional = true,
            });
        }
        catch (MovementController.PathfindingException e)
        {
            logger.LogWarning(e, "Couldn't walk to the enemy");
        }
    }

    private void Release()
    {
        _stall.Reset();
        if (_enemy == null)
            return;

        _enemy = null;
        movementController.Stop();
        if (bossMod.HasQuestBattle)
            bossMod.Guide(BossModIpc.EGuide.Off);
    }
}
