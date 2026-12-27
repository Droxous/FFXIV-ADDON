// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.Controller.Steps.Activities;

// Gives the full Wondrous Tails journal to Khloe, or gets the week's new one.
internal static class BingoNpc
{
    internal const uint DataId = 1017653;
    internal const uint TerritoryId = 478;
    internal static readonly Vector3 Position = new(-17.990417f, 211.4722f, -1.4801636f);

    internal sealed record Task(bool HandsIn) : ITask
    {
        public override string ToString() => HandsIn ? "HandInJournal" : "GetJournal";
    }

    internal sealed unsafe class Executor(
        IDataManager dataManager,
        GameFunctions gameFunctions,
        ICondition condition,
        ILogger<Executor> logger) : NpcTalk<Task>(gameFunctions, condition)
    {
        private const string ResultName = "WeeklyBingoResult";
        private const string RequestName = "Request";
        private const uint HandInLine = 6;
        private const uint NewLine = 7;

        protected override uint Npc => DataId;
        protected override string[] Windows => [RequestName, ResultName];

        protected override string Entry => dataManager.Excel.GetSheet<QuestDialogueText>(name: "custom/003/CmnCntWeeklyBingo_00372")
            .GetRow(Task.HandsIn ? HandInLine : NewLine).Value.ExtractText();

        // After the hand-in there is no journal, or a new one without stickers.
        protected override bool IsDone() => Task.HandsIn
            ? !BingoBook.HasBook || BingoBook.Stickers < BingoBook.Full
            : BingoBook.HasBook;

        protected override bool Work()
        {
            // TextAdvance fills it in and hands it over.
            if (Find(RequestName) != null)
                return true;

            AtkUnitBase* result = Find(ResultName);
            if (result == null)
                return false;

            new AddonMaster.WeeklyBingoResult((nint)result).Accept();
            return true;
        }

        protected override void End()
        {
            if (Task.HandsIn && !IsDone())
                throw new NeedsPlayerException(_LE("Khloe didn't take the journal. Give it to her yourself."));
            // Without the entry in her menu, there is none this week.
            if (!IsDone() && GotNowhere)
                throw new TaskException(_LE("Khloe didn't give you a journal."));
            logger.LogInformation("{Task}: {Result}", Task, IsDone() ? "done" : "not now");
        }
    }
}
