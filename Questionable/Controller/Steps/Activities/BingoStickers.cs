// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.Automation.UIInput;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.Controller.Steps.Activities;

// Opens the Wondrous Tails journal and takes the stickers for finished duties.
internal static class BingoStickers
{
    internal sealed record Task : ITask
    {
        public override string ToString() => "BingoStickers";
    }

    internal sealed unsafe class Executor(GameFunctions gameFunctions, ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable
    {
        private const string WindowName = "WeeklyBingo";
        private const uint Journal = 2002023;
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);
        private DateTime _giveUpAt;
        private DateTime _nextTry;
        private int _before;

        protected override bool Start()
        {
            _giveUpAt = DateTime.Now + Limit;
            _nextTry = DateTime.MinValue;
            _before = BingoBook.Stickers;
            return !IsDone;
        }

        private static bool IsDone => BingoBook.Claimable.Count == 0 || BingoBook.Stickers >= BingoBook.Full;

        public override ETaskResult Update()
        {
            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;
            _nextTry = DateTime.Now.AddSeconds(1);

            if (IsDone || DateTime.Now > _giveUpAt)
            {
                bool done = IsDone;
                StopNow();
                logger.LogInformation("Stickers: {Before} before, {Now} now", _before, BingoBook.Stickers);
                return done ? ETaskResult.TaskComplete : throw new TaskException(_LE("The stickers in the Wondrous Tails journal couldn't be taken."));
            }

            if (YesNoWindow.TryGet(out var yesno))
                yesno.Yes();
            else if (!GenericHelpers.TryGetAddonByName(WindowName, out AddonWeeklyBingo* window) || !window->IsVisible)
            {
                gameFunctions.UseItem(Journal);
                _nextTry = DateTime.Now.AddSeconds(3);
            }
            else if (window->IsReady)
            {
                AtkComponentButton* button = window->DutySlotList[BingoBook.Claimable[0]].DutyButton;
                if (button != null)
                    button->ClickAddonButton((AtkUnitBase*)window);
                _nextTry = DateTime.Now.AddSeconds(2);
            }

            return ETaskResult.StillRunning;
        }

        public void StopNow()
        {
            if (GenericHelpers.TryGetAddonByName(WindowName, out AtkUnitBase* window) && window->IsVisible)
                window->Close(fireCallback: true);
        }

        public override bool ShouldInterruptOnDamage() => false;
    }
}
