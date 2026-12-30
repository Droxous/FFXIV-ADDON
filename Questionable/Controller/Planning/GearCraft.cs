using ECommons.ExcelServices;
using Lumina.Excel.Sheets;
using Questionable.Controller.Steps.Shared;

namespace Questionable.Controller.Planning;

// Finds gear for the current job that one of the own crafters can make.
[RegisterSingleton]
internal sealed class GearCraft(GearShop gearShop, CraftPick pick, ClassJobUtils classJobUtils, ArtisanIpc artisan, IDataManager dataManager)
{
    // Looking up all the materials takes a moment.
    private const int MaxLooks = 40;

    private readonly Lazy<List<(Job Crafter, int Level, Item Item)>> _recipes = new(() => Read(dataManager));

    public GoalRound? CreateRound()
    {
        if (CraftGoal.CheckArtisan(artisan) != null)
            return null;

        Dictionary<Job, short> levels = classJobUtils.GetJobGearSets(combatOnly: false).GroupBy(x => x.ClassJob).ToDictionary(x => x.Key, x => x.First().Level);
        Dictionary<uint, Job> crafters = [];
        foreach ((Job crafter, int level, Item item) in _recipes.Value)
            if (levels.GetValueOrDefault(crafter) >= level)
                crafters.TryAdd(item.RowId, crafter);
        if (crafters.Count == 0)
            return null;

        foreach (GearShop.Offer piece in gearShop.Upgrades(_recipes.Value.Select(x => x.Item).Where(x => crafters.ContainsKey(x.RowId))).Take(MaxLooks))
        {
            Job crafter = crafters[piece.ItemId];
            int owned = Inventory.Count(piece.ItemId);
            if (owned > 0 || !pick.CanMake(crafter, piece.ItemId, 1))
                continue;

            gearShop.Expect(piece.ItemId);
            string name = dataManager.ItemName(piece.ItemId);
            return new(_LF("Crafting {0}", name))
            {
                Tasks = CraftOrder.Tasks(crafter, piece.ItemId, owned + 1, name, switchJob: crafter != JobLeveling.CurrentJob),
                Proof = GoalRound.Gained(piece.ItemId, owned),
                IsTrial = true,
            };
        }

        return null;
    }

    private static List<(Job, int, Item)> Read(IDataManager dataManager) =>
    [
        .. dataManager.GetExcelSheet<Recipe>()
            .Where(x => x is { IsExpert: false, IsSpecializationRequired: false } && x.ItemResult.ValueNullable is { EquipSlotCategory.RowId: not 0 })
            .Select(x => ((Job)(x.CraftType.RowId + (uint)Job.CRP), (int)x.RecipeLevelTable.Value.ClassJobLevel, x.ItemResult.Value)),
    ];
}
