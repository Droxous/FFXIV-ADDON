using Dalamud.Game.ClientState.Objects.SubKinds;
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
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
    PotionData potions,
    ILogger<FightCare> logger)
{
    internal enum EHeal
    {
        Rampart,
        Thrill,
        Vengeance,
        Sentinel,
        ShadowWall,
        Nebula,
        Manaward,
        Bloodbath,
        SecondWind,
        Potion,
    }

    internal sealed record Fight(string Job, int Level, IReadOnlyList<string> Enemies, int Seconds, int FarSeconds);

    private static readonly TimeSpan HealEvery = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);
    // Death ends the fight a moment before it shows.
    private static readonly TimeSpan JustNow = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan AskEvery = TimeSpan.FromSeconds(5);
    private const byte FreeStance = 4;
    private const byte AttackerStance = 6;
    private const byte HealerStance = 7;

    private DateTime _nextAsk;
    private byte? _stanceBefore;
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
            if (!dead && _stanceBefore != null)
                GuideChocobo(1, now);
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
        if (!bossMod.HasQuestBattle)
            GuideChocobo(health - fightMemory.Lesson.HealsEarlier, now);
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
            if (level >= 30 && job is (Job.MRD or Job.WAR) && health <= 0.5f)
                wanted.Add(EHeal.Thrill);
            if (level >= 38 && health <= 0.45f && BigGuardOf(job) is { } guard)
                wanted.Add(guard);
            if (level >= 30 && job is (Job.THM or Job.BLM) && health <= 0.6f)
                wanted.Add(EHeal.Manaward);
            if (level >= 12 && IsMelee(job) && health <= 0.7f)
                wanted.Add(EHeal.Bloodbath);
            if (level >= 8 && (IsMelee(job) || IsShooter(job)) && health <= 0.5f)
                wanted.Add(EHeal.SecondWind);
        }

        if (health <= 0.35f)
            wanted.Add(EHeal.Potion);
        return wanted;
    }

    private static EHeal? BigGuardOf(Job job) => job switch
    {
        Job.MRD or Job.WAR => EHeal.Vengeance,
        Job.GLA or Job.PLD => EHeal.Sentinel,
        Job.DRK => EHeal.ShadowWall,
        Job.GNB => EHeal.Nebula,
        _ => null,
    };

    internal static bool IsTank(Job job) => job is Job.GLA or Job.PLD or Job.MRD or Job.WAR or Job.DRK or Job.GNB;

    private static bool IsMelee(Job job) =>
        job is Job.PGL or Job.MNK or Job.LNC or Job.DRG or Job.ROG or Job.NIN or Job.SAM or Job.RPR or Job.VPR;

    private static bool IsShooter(Job job) => job is Job.ARC or Job.BRD or Job.MCH or Job.DNC;

    // It heals when health is low, and goes back to what it did before once that's over.
    internal static bool? HealerWanted(float health, bool heals) => (health, heals) switch
    {
        ( <= 0.6f, false) => true,
        ( >= 0.95f, true) => false,
        _ => null,
    };

    private unsafe void GuideChocobo(float health, DateTime now)
    {
        if (HealerWanted(health, _stanceBefore != null) is not { } wanted || now < _nextAsk)
            return;

        _nextAsk = now + AskEvery;
        UIState* uiState = UIState.Instance();
        if (uiState == null || uiState->Buddy.CompanionInfo.TimeLeft <= 0)
        {
            _stanceBefore = null;
            return;
        }

        byte current = uiState->Buddy.CompanionInfo.ActiveCommand;
        // The player already chose it.
        if (wanted && current == HealerStance)
            return;

        uint stance = wanted ? HealerStance : _stanceBefore ?? FreeStance;
        ActionManager* actions = ActionManager.Instance();
        if (actions->GetActionStatus(ActionType.BuddyAction, stance) != 0 || !actions->UseAction(ActionType.BuddyAction, stance))
            return;

        _stanceBefore = wanted ? current is >= FreeStance and <= AttackerStance ? current : FreeStance : null;
        logger.LogInformation("Chocobo stance {Stance} at {Health:P0} health", stance, health);
    }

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
            EHeal.Thrill => 40,
            EHeal.Vengeance => 44,
            EHeal.Sentinel => 17,
            EHeal.ShadowWall => 3636,
            EHeal.Nebula => 16148,
            EHeal.Manaward => 157,
            EHeal.Bloodbath => 7542,
            _ => 7541,
        };
        return actions->GetActionStatus(ActionType.Action, skill) == 0 && actions->UseAction(ActionType.Action, skill);
    }

    private uint? BestPotion(uint maxHealth) => potions.All.Where(x => PotionData.CountOf(x) > 0)
        .OrderByDescending(x => PotionData.Restored(x, maxHealth)).Select(x => (uint?)x.Item).FirstOrDefault();
}
