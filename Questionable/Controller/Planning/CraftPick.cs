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
    KnightshopperIpc knightshopper,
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
    // A plugin that was just updating brings something new sooner.
    private static readonly TimeSpan KeepNothingFor = TimeSpan.FromMinutes(1);

    private readonly Dictionary<Job, List<Item>> _recipes = [];
    // One for each job, so that a goal for all crafters doesn't search again for each of them.
    private readonly Dictionary<Job, (int Level, DateTime At, List<Item> Items, string? Lack)> _found = [];

    private long _spent;

    public void Begin() => _spent = 0;

    public void Forget() => _found.Clear();

    public IEnumerable<Item> For(Job job, int level) => Look(job, level).Items;

    // Why there is nothing to craft.
    public string Lack(Job job, int level) => Look(job, level).Lack ?? _LF("There is nothing {0} can craft at level {1}.", job, level);

    private (int Level, DateTime At, List<Item> Items, string? Lack) Look(Job job, int level)
    {
        if (_found.TryGetValue(job, out var found) && found.Level == level &&
            DateTime.Now - found.At <= (found.Items.Count > 0 ? KeepFor : KeepNothingFor))
            return found;

        List<Item> items = Find(job, level, out string? lack);
        return _found[job] = (level, DateTime.Now, items, lack);
    }

    // Counts what is paid until the returned action is called.
    public System.Action WatchGil()
    {
        long before = gameState.Gil;
        return () => _spent += Math.Max(0, before - gameState.Gil);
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
               CheckMaterials(job, itemId, amount, SourcesFor(levels, out _), Budget(gameState.Gil, _spent)) == EMaterials.Fine;
    }

    private List<Item> Find(Job job, int level, out string? lack)
    {
        Dictionary<Job, short> levels = Levels();
        CraftPlan.Sources sources = SourcesFor(levels, out bool canBuy);
        long budget = Budget(gameState.Gil, _spent);
        List<Item> found = [];
        bool tooExpensive = false;
        foreach (Item item in RecipesOf(job).Where(x => x.Level <= level && x.Level >= level - LevelsBelow).Take(MaxLooks))
        {
            EMaterials materials = CheckMaterials(job, item.ItemId, Runs * item.Yield, sources, budget);
            tooExpensive |= materials == EMaterials.TooExpensive;
            if (materials != EMaterials.Fine)
                continue;

            found.Add(item);
            if (found.Count == 5)
                break;
        }

        lack = found.Count > 0 ? null
            : tooExpensive ? _LF("The materials for {0} cost more than the {1} gil a plan may still spend on them. That is a tenth of your gil.",
                job, budget.ToString("N0", CultureInfo.CurrentCulture))
            : !canBuy ? _LF("{0} needs materials from a shop, and the Knightshopper plugin isn't ready.", job)
            : _LF("The materials for what {0} can craft at level {1} can't be bought or gathered.", job, level);
        return found;
    }

    private CraftPlan.Sources SourcesFor(Dictionary<Job, short> levels, out bool canBuy)
    {
        bool canGather = gatherChill.IsAvailable();
        bool hasShopper = canBuy = knightshopper.IsReady();
        bool IsSold(uint x) => shopData.IsSoldForGil(x, y => questFunctions.IsQuestComplete(QuestId.FromRowId(y)));
        return new(
            x => Inventory.Count(x), x => Craft.Recipes(dataManager, x), x => levels.GetValueOrDefault(x), _ => 0,
            x => hasShopper && IsSold(x),
            // The craft itself always buys what a shop has.
            x => canGather && (hasShopper || !IsSold(x)) && gatherChill.CanGather(x) && gatheringData.CanReach(x, y => levels.GetValueOrDefault(y)));
    }

    private enum EMaterials
    {
        Fine,
        Missing,
        TooExpensive,
    }

    private EMaterials CheckMaterials(Job job, uint itemId, int amount, CraftPlan.Sources sources, long budget)
    {
        CraftPlan.Result plan = CraftPlan.Make([(itemId, amount)], job, sources);
        return plan.Materials.Any(x => x.Source == CraftPlan.ESource.Missing) ||
               plan.Materials.Count(x => x.Source == CraftPlan.ESource.Gathering) > GatherShare ? EMaterials.Missing
            : plan.Materials.Where(x => x.Source == CraftPlan.ESource.Vendor).Sum(x => (long)PriceOf(x.ItemId) * x.Amount) > budget ? EMaterials.TooExpensive
            : EMaterials.Fine;
    }

    // A tenth of the gil, for the whole plan, so leveling never eats up the rest. Spent: only what crafting itself cost.
    internal static long Budget(long now, long spent) => Math.Max(0, (now + spent) / 10 - spent);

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
