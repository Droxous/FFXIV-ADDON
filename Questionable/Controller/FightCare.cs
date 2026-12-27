// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Objects.SubKinds;
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;

namespace Questionable.Controller;

// Keeps the player alive in fights, and writes down what went on when that wasn't enough.
[RegisterSingleton]
internal sealed class FightCare(
    CombatController combat,
    BossModIpc bossMod,
    FightMemory fightMemory,
    RunLog runLog,
    Configuration configuration,
    IObjectTable objectTable,
    ICondition condition,
    IDataManager dataManager,
    ILogger<FightCare> logger)
{
    internal enum EHeal
    {
        Rampart,
        Bloodbath,
        SecondWind,
        Potion,
    }

    internal sealed record Fight(string Job, int Level, IReadOnlyList<string> Enemies, int Seconds, int FarSeconds);

    // The item action of everything that gives back health at once.
    private const uint RestoresHealth = 847;
    private const uint HighQuality = 1_000_000;
    private static readonly TimeSpan HealEvery = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);
    // Death ends the fight a moment before it shows.
    private static readonly TimeSpan JustNow = TimeSpan.FromSeconds(5);

    private List<(uint Item, float Share, uint Most)>? _potions;
    private DateTime _nextHeal;
    private DateTime _nextLook;
    private DateTime _seenAt;
    private Fight? _fight;
    private bool _dead;

    public void Update()
    {
        DateTime now = DateTime.Now;
        bool dead = condition[ConditionFlag.Unconscious];
        if (dead && !_dead && _fight is { } lost && now - _seenAt < JustNow)
            runLog.Add(ERunEvent.Retry, $"{Describe(lost)} {fightMemory.Died(lost.Enemies, now)?.Change}".TrimEnd());
        _dead = dead;

        if (dead || !condition[ConditionFlag.InCombat] || !combat.IsRunning && !bossMod.HasQuestBattle ||
            objectTable[0] is not IPlayerCharacter { MaxHp: > 0 } player)
        {
            if (now - _seenAt > JustNow)
                _fight = null;
            return;
        }

        if (now < _nextLook && now < _nextHeal)
            return;

        List<IBattleNpc> attackers = [.. objectTable.OfType<IBattleNpc>().Where(x => !x.IsDead && x.TargetObjectId == player.GameObjectId)];
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            Look(player, attackers, now);
        }

        if (now < _nextHeal)
            return;

        _nextHeal = now + HealEvery;
        float health = (float)player.CurrentHp / player.MaxHp;
        foreach (EHeal heal in Wanted(health, attackers.Count, (Job)player.ClassJob.RowId, player.Level, bossMod.HasQuestBattle, fightMemory.Lesson.HealsEarlier))
            if (Use(heal, player.MaxHp))
            {
                logger.LogInformation("Used {Heal} at {Health:P0} health with {Count} attackers", heal, health, attackers.Count);
                return;
            }
    }

    private void Look(IPlayerCharacter player, List<IBattleNpc> attackers, DateTime now)
    {
        _seenAt = now;
        IEnumerable<string> names = attackers.Select(x => string.Create(CultureInfo.InvariantCulture, $"{x.Name} ({x.Level})"));
        Fight before = _fight ?? new(string.Empty, 0, [], 0, 0);
        _fight = new(((Job)player.ClassJob.RowId).ToString(), player.Level, [.. before.Enemies.Union(names)],
            before.Seconds + 1, before.FarSeconds + (combat is { IsRunning: true, IsOutOfReach: true } ? 1 : 0));
    }

    internal static string Describe(Fight fight)
    {
        string text = _LF("Defeated as {0} level {1} after {2} s. Enemies: {3}.", fight.Job, fight.Level, fight.Seconds,
            fight.Enemies.Count > 0 ? string.Join(", ", fight.Enemies) : "?");
        return fight.FarSeconds == 0 ? text : text + " " + _LF("Too far away to attack for {0} s.", fight.FarSeconds);
    }

    // The ones that cost nothing first. In quest battles Boss Mod uses the skills itself.
    // Earlier: how much earlier than usual, for fights that were lost before.
    internal static List<EHeal> Wanted(float health, int attackers, Job job, int level, bool questBattle, float earlier = 0)
    {
        health -= earlier;
        List<EHeal> wanted = [];
        if (!questBattle)
        {
            if (level >= 8 && IsTank(job) && (health <= 0.6f || attackers >= 2 && health <= 0.8f))
                wanted.Add(EHeal.Rampart);
            if (level >= 12 && IsMelee(job) && health <= 0.7f)
                wanted.Add(EHeal.Bloodbath);
            if (level >= 8 && (IsMelee(job) || IsShooter(job)) && health <= 0.5f)
                wanted.Add(EHeal.SecondWind);
        }

        if (health <= 0.35f)
            wanted.Add(EHeal.Potion);
        return wanted;
    }

    internal static bool IsTank(Job job) => job is Job.GLA or Job.PLD or Job.MRD or Job.WAR or Job.DRK or Job.GNB;

    private static bool IsMelee(Job job) =>
        job is Job.PGL or Job.MNK or Job.LNC or Job.DRG or Job.ROG or Job.NIN or Job.SAM or Job.RPR or Job.VPR;

    private static bool IsShooter(Job job) => job is Job.ARC or Job.BRD or Job.MCH or Job.DNC;

    private unsafe bool Use(EHeal heal, uint maxHealth)
    {
        ActionManager* actions = ActionManager.Instance();
        if (heal == EHeal.Potion)
        {
            if (!configuration.General.UsePotions || BestPotion(maxHealth) is not { } item || actions->GetActionStatus(ActionType.Item, item) != 0)
                return false;
            // The bag and slot aren't given, so the game looks for the item itself.
            return actions->UseAction(ActionType.Item, item, extraParam: 65535);
        }

        uint skill = heal switch
        {
            EHeal.Rampart => 7531,
            EHeal.Bloodbath => 7542,
            _ => 7541,
        };
        return actions->GetActionStatus(ActionType.Action, skill) == 0 && actions->UseAction(ActionType.Action, skill);
    }

    private uint? BestPotion(uint maxHealth)
    {
        _potions ??= FindPotions();
        return _potions.Where(x => Inventory.Count(x.Item % HighQuality, x.Item > HighQuality ? EItemQuality.HQ : EItemQuality.NQ, armoury: false) > 0)
            .OrderByDescending(x => Restored(x.Share, x.Most, maxHealth)).Select(x => (uint?)x.Item).FirstOrDefault();
    }

    // A share of all health, but never more than the potion's limit.
    internal static uint Restored(float share, uint most, uint maxHealth) => Math.Min((uint)(maxHealth * share), most);

    private List<(uint Item, float Share, uint Most)> FindPotions()
    {
        List<(uint, float, uint)> found = [];
        foreach (Item item in dataManager.GetExcelSheet<Item>())
            if (item.ItemAction.ValueNullable is { } action && action.Action.RowId == RestoresHealth)
            {
                found.Add((item.RowId, action.Data[0] / 100f, action.Data[1]));
                if (item.CanBeHq)
                    found.Add((item.RowId + HighQuality, action.DataHQ[0] / 100f, action.DataHQ[1]));
            }

        return found;
    }
}
