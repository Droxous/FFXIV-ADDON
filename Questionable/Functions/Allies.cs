// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace Questionable.Functions;

// The people who fight along in the story. Many fights are lost when one of them is defeated.
internal static class Allies
{
    private const uint Nobody = 0xE0000000;
    // Below this the player's own life comes first, since that loses the fight as well.
    private const float OwnLow = 0.4f;
    private const float AllyLow = 0.6f;

    // Whom this enemy attacks, unless that's a player, a pet or a chocobo.
    public static unsafe IBattleNpc? VictimOf(IGameObject enemy) =>
        enemy is IBattleNpc { IsDead: false, TargetObject: IBattleNpc { IsDead: false, CurrentHp: > 0 } ally } &&
        ally.GameObjectId != enemy.GameObjectId && ally.OwnerId is 0 or Nobody &&
        !CombatController.CanBeAttacked((GameObject*)ally.Address) && CombatController.CanBeAttacked((GameObject*)enemy.Address)
            ? ally
            : null;

    public static float HealthOf(ICharacter character) => character.MaxHp == 0 ? 1 : (float)character.CurrentHp / character.MaxHp;

    // Careful: this fight was lost before.
    public static bool NeedHelp(float ally, float own, bool careful) => own >= OwnLow && (careful || ally <= AllyLow);
}
