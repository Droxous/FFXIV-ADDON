using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.Controller.GameUi;

// Closes windows that keep the player busy when nothing answers them.
internal static class OpenMenus
{
    private static readonly string[] Menus = ["SelectString", "SelectIconString", "CutSceneSelectString"];

    private static readonly string[] Windows =
    [
        "Repair", "Shop", "ShopExchangeItem", "ShopExchangeCurrency", "InclusionShop", "FreeShop", "GrandCompanyExchange",
        "GrandCompanySupplyReward", "GrandCompanySupplyList", "Request", "RetainerList", "TelepotTown", "HousingSelectBlock", "BankaCraftworksSupply",
        "PointMenu", "Mobhunt", "Mobhunt2", "Mobhunt3", "Mobhunt4", "Mobhunt5", "Mobhunt6", "RecipeNote", "ContentsFinder", "DawnStory",
        "GrandCompanyRankUp", "WeeklyBingo", "WeeklyBingoResult", "CollectablesShop",
    ];

    // The menus of an NPC, after a talk that led nowhere.
    internal static List<string> Close() => [.. CloseQuestions(), .. Menus.Where(Cancel)];

    internal static List<string> CloseAll() => [.. Close(), .. CloseRewards(), .. Windows.Where(Cancel)];

    private static unsafe List<string> CloseQuestions()
    {
        if (!GenericHelpers.TryGetAddonByName<AtkUnitBase>("SelectYesno", out var question) || !question->IsVisible)
            return [];

        new AddonMaster.SelectYesno((nint)question).No();
        return ["SelectYesno"];
    }

    private static unsafe List<string> CloseRewards()
    {
        if (!GenericHelpers.TryGetAddonByName<AtkUnitBase>("JournalResult", out var rewards) || !rewards->IsVisible)
            return [];

        new AddonMaster.JournalResult((nint)rewards).Decline();
        return ["JournalResult"];
    }

    private static unsafe bool Cancel(string name)
    {
        if (!GenericHelpers.TryGetAddonByName<AtkUnitBase>(name, out var addon) || !addon->IsVisible)
            return false;

        addon->FireCallbackInt(-1);
        return true;
    }
}
