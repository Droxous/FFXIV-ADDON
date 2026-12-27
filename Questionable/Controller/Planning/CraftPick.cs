// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using Questionable.Controller.Steps.Shared;

namespace Questionable.Controller.Planning;

// Finds something worth crafting for a crafter's level, from materials that can be bought or gathered.
[RegisterSingleton]
internal sealed class CraftPick(
    IDataManager dataManager,
    ShopData shopData,
    GatheringData gatheringData,
    GatherChillIpc gatherChill,
    ClassJobUtils classJobUtils,
    QuestFunctions questFunctions,
    IQuestGameState gameState)
{
    internal sealed record Item(uint ItemId, uint RecipeId, int Level, int Yield, string Name, int Parts);

    internal const int Runs = 10;
    // Older recipes give little EXP.
    private const int LevelsBelow = 12;
    private const int MaxLooks = 80;
    private const int GatherShare = 2;
    private static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(10);

    private readonly Dictionary<Job, List<Item>> _recipes = [];
    private (Job Job, int Level, DateTime At, List<Item> Items) _found;

    private uint _startGil;

    public void Begin() => _startGil = (uint)gameState.Gil;

    public IEnumerable<Item> For(Job job, int level)
    {
        if (_found.Items == null || _found.Job != job || _found.Level != level || DateTime.Now - _found.At > KeepFor)
            _found = (job, level, DateTime.Now, Find(job, level));
        return _found.Items;
    }

    // The job to craft an item on: the one that knows a recipe for it and has the highest level.
    public Job? JobFor(uint itemId)
    {
        Dictionary<Job, short> levels = Levels();
        return Craft.Recipes(dataManager, itemId)
            .Where(x => dataManager.GetExcelSheet<Recipe>().GetRowOrDefault(x.RecipeId) is { } recipe && KnowsBook(recipe))
            .Where(x => levels.GetValueOrDefault(x.Job) >= CraftPlan.UnlockLevel(x.Level))
            .OrderByDescending(x => levels[x.Job]).Select(x => (Job?)x.Job).FirstOrDefault();
    }

    private static unsafe bool KnowsBook(Recipe recipe) =>
        recipe.SecretRecipeBook.RowId == 0 || PlayerState.Instance()->IsSecretRecipeBookUnlocked(recipe.SecretRecipeBook.RowId);

    private Dictionary<Job, short> Levels() =>
        classJobUtils.GetJobGearSets(combatOnly: false).GroupBy(x => x.ClassJob).ToDictionary(x => x.Key, x => x.First().Level);

    // Whether the job knows the recipe, and everything it needs can be bought or gathered.
    public bool CanMake(Job job, uint itemId, int amount)
    {
        Dictionary<Job, short> levels = Levels();
        return Craft.Recipes(dataManager, itemId).Any(x => x.Job == job && levels.GetValueOrDefault(job) >= CraftPlan.UnlockLevel(x.Level) &&
                   dataManager.GetExcelSheet<Recipe>().GetRowOrDefault(x.RecipeId) is { } recipe && KnowsBook(recipe)) &&
               IsPayable(job, itemId, amount, SourcesFor(levels), Budget(_startGil, gameState.Gil));
    }

    private List<Item> Find(Job job, int level)
    {
        Dictionary<Job, short> levels = Levels();
        CraftPlan.Sources sources = SourcesFor(levels);
        long budget = Budget(_startGil, gameState.Gil);
        List<Item> found = [];
        foreach (Item item in RecipesOf(job).Where(x => x.Level <= level && x.Level >= level - LevelsBelow).Take(MaxLooks))
        {
            if (!IsPayable(job, item.ItemId, Runs * item.Yield, sources, budget))
                continue;

            found.Add(item);
            if (found.Count == 5)
                break;
        }

        return found;
    }

    private CraftPlan.Sources SourcesFor(Dictionary<Job, short> levels)
    {
        bool canGather = gatherChill.IsAvailable();
        return new(
            x => Inventory.Count(x), x => Craft.Recipes(dataManager, x), x => levels.GetValueOrDefault(x), _ => 0,
            x => shopData.IsSoldForGil(x, y => questFunctions.IsQuestComplete(QuestId.FromRowId(y))),
            x => canGather && gatherChill.CanGather(x) && gatheringData.CanReach(x, y => levels.GetValueOrDefault(y)));
    }

    private bool IsPayable(Job job, uint itemId, int amount, CraftPlan.Sources sources, long budget)
    {
        CraftPlan.Result plan = CraftPlan.Make([(itemId, amount)], job, sources);
        return plan.Materials.All(x => x.Source != CraftPlan.ESource.Missing) &&
               plan.Materials.Count(x => x.Source == CraftPlan.ESource.Gathering) <= GatherShare &&
               plan.Materials.Where(x => x.Source == CraftPlan.ESource.Vendor).Sum(x => (long)PriceOf(x.ItemId) * x.Amount) <= budget;
    }

    // A tenth of the gil at the start, for the whole plan, so leveling never eats up the rest.
    internal static long Budget(long start, long now) => Math.Max(0, start / 10 - Math.Max(0, start - now));

    private uint PriceOf(uint itemId) => dataManager.GetExcelSheet<Lumina.Excel.Sheets.Item>().GetRowOrDefault(itemId)?.PriceMid ?? 0;

    // Best first: the highest level, and of those the ones with the fewest parts.
    private List<Item> RecipesOf(Job job)
    {
        if (_recipes.TryGetValue(job, out List<Item>? recipes))
            return recipes;

        recipes = [.. dataManager.GetExcelSheet<Recipe>().Where(x => (Job)(x.CraftType.RowId + (uint)Job.CRP) == job && IsPlain(x))
            .Select(x => new Item(x.ItemResult.RowId, x.RowId, x.RecipeLevelTable.Value.ClassJobLevel, Math.Max((byte)1, x.AmountResult),
                x.ItemResult.Value.Name.ExtractText(), x.AmountIngredient.Sum(y => y)))
            .OrderByDescending(x => x.Level).ThenBy(x => x.Parts)];
        return _recipes[job] = recipes;
    }

    // No books, no specialists, no quest items, and nothing that takes a slot for each one made.
    private static bool IsPlain(Recipe recipe) =>
        recipe is { ExpRewarded: true, IsExpert: false, IsSpecializationRequired: false, SecretRecipeBook.RowId: 0, StatusRequired.RowId: 0,
            ItemRequired.RowId: 0, Quest.RowId: 0, RecipeLevelTable.ValueNullable.Stars: 0 } &&
        recipe.ItemResult.ValueNullable is { StackSize: > 1, AlwaysCollectable: false, IsUnique: false, IsUntradable: false };
}
