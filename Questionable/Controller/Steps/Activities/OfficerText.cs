namespace Questionable.Controller.Steps.Activities;

// The menu of the Grand Companies' personnel officers.
internal static class OfficerText
{
    // The row's number in the officers' lines.
    internal enum EEntry : uint
    {
        Promotion = 68,
        Supply = 69,
    }

    internal static string Of(IDataManager dataManager, EEntry entry) => dataManager.Excel
        .GetSheet<QuestDialogueText>(name: "custom/000/ComDefGrandCompanyOfficer_00073").GetRow((uint)entry).Value.ExtractText();
}
