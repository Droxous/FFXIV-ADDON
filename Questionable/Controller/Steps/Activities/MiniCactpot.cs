// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.Automation.UIInput;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;

namespace Questionable.Controller.Steps.Activities;

// Buys the day's three Mini Cactpot tickets and plays them.
internal static class MiniCactpot
{
    internal const uint Broker = 1010445;

    internal sealed record Task : ITask
    {
        public override string ToString() => "MiniCactpot";
    }

    internal sealed unsafe class Executor(
        GameFunctions gameFunctions,
        ICondition condition,
        IDataManager dataManager,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable
    {
        private const int Tickets = 3;
        private const uint BuyText = 101;
        private const uint ConfirmButton = 67;
        private const int Paid = 5;
        private static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);
        private readonly CactpotBoard _board = new();
        private DateTime _giveUpAt;
        private DateTime _nextTry;
        private int _played;
        private int _refused;
        private bool _playing;
        private bool _asked;
        private bool _lineChosen;

        protected override bool Start()
        {
            _giveUpAt = DateTime.Now + Limit;
            _nextTry = DateTime.MinValue;
            _played = _refused = 0;
            _playing = _asked = _lineChosen = false;
            return true;
        }

        public override ETaskResult Update()
        {
            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;
            _nextTry = DateTime.Now.AddMilliseconds(900);

            if (DateTime.Now > _giveUpAt)
                throw new TaskException(_LE("The Mini Cactpot didn't go on."));

            // The payout is shown in a dialogue on top of the ticket.
            if (GenericHelpers.TryGetAddonMaster<AddonMaster.Talk>(out var talk) && talk.IsAddonReady)
            {
                talk.Click();
                return ETaskResult.StillRunning;
            }

            if (GenericHelpers.TryGetAddonByName("LotteryDaily", out AddonLotteryDaily* ticket) && ticket->IsVisible && ticket->IsReady)
            {
                _playing = true;
                _giveUpAt = DateTime.Now + Limit;
                Play(ticket);
                return ETaskResult.StillRunning;
            }

            if (_playing)
            {
                _playing = _asked = _lineChosen = false;
                _refused = 0;
                _played++;
                logger.LogInformation("Played Mini Cactpot ticket {Count}", _played);
            }

            if (Answer())
                return ETaskResult.StillRunning;

            if (condition[ConditionFlag.OccupiedInEvent] || condition[ConditionFlag.OccupiedInQuestEvent])
                return ETaskResult.StillRunning;

            if (_asked)
            {
                // The broker only talked: no tickets left today, or no MGP.
                _asked = false;
                _refused++;
            }

            if (_played >= Tickets || _refused >= 2)
                return ETaskResult.TaskComplete;

            if (condition[ConditionFlag.Mounted])
                gameFunctions.Unmount();
            else
            {
                _asked = gameFunctions.InteractWith(Broker);
                _nextTry = DateTime.Now.AddSeconds(2);
            }

            return ETaskResult.StillRunning;
        }

        private bool Answer()
        {
            if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectYesno>(out var yesno) && yesno.IsAddonReady)
                yesno.Yes();
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectIconString>(out var list) && list.IsAddonReady)
            {
                string buy = dataManager.GetExcelSheet<GoldSaucerTextData>().GetRow(BuyText).Text.ExtractText();
                int entry = Array.FindIndex(list.Entries, x => x.Text.Trim() == buy.Trim());
                list.Entries[Math.Max(0, entry)].Select();
            }
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectString>(out var menu) && menu.IsAddonReady)
                menu.Entries[0].Select();
            else
                return false;
            return true;
        }

        private void Play(AddonLotteryDaily* ticket)
        {
            AtkUnitBase* window = (AtkUnitBase*)ticket;
            if (window->AtkValuesCount > 0 && window->AtkValues[0] is { Type: AtkValueType.Int, Int: Paid })
            {
                Confirm(window);
                return;
            }

            int[] numbers = new int[9];
            for (int i = 0; i < numbers.Length; i++)
                numbers[i] = ticket->GameNumbers[i];
            int open = numbers.Count(x => x != 0);
            // The numbers come a moment after the window.
            if (open == 0)
                return;

            if (open < CactpotBoard.Opened)
            {
                AtkComponentCheckBox* field = ticket->GameBoard[_board.BestField(numbers)];
                if (field != null)
                    ((AtkComponentButton*)field)->ClickAddonButton(window);
            }
            else if (!_lineChosen)
            {
                AtkComponentRadioButton* line = ticket->LaneSelector[_board.BestLine(numbers)];
                if (line == null)
                    return;
                line->ClickRadioButton(window);
                _lineChosen = true;
            }
            else
            {
                Confirm(window);
                // Chosen again if that did nothing.
                _lineChosen = false;
            }
        }

        private static void Confirm(AtkUnitBase* window)
        {
            AtkComponentButton* button = window->GetComponentButtonById(ConfirmButton);
            if (button != null && button->IsEnabled)
                button->ClickAddonButton(window);
        }

        public void StopNow()
        {
        }

        public override bool ShouldInterruptOnDamage() => false;
    }
}
