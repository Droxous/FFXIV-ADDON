// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.Automation.UIInput;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.Controller.Steps.Activities;

// Takes every bill a hunt board offers. The window has no known layout, so each button is tried
// until the game says that the bill was taken.
internal static class HuntBoard
{
    internal sealed record Task(IReadOnlyList<uint> Boards) : ITask
    {
        public override string ToString() => "TakeMarkBills";
    }

    internal sealed unsafe class Executor(
        HuntFunctions hunt,
        GameFunctions gameFunctions,
        ICondition condition,
        IObjectTable objectTable,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable
    {
        private const string WindowName = "Mobhunt";
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);
        private DateTime _giveUpAt;
        private DateTime _nextTry;
        private int _bills;
        private int _entry;
        private int _button;
        // The button that took the last bill.
        private int? _accept;

        protected override bool Start()
        {
            _giveUpAt = DateTime.Now + Limit;
            _nextTry = DateTime.MinValue;
            _bills = hunt.Bills.Count;
            _entry = _button = 0;
            return true;
        }

        public override ETaskResult Update()
        {
            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;
            _nextTry = DateTime.Now.AddSeconds(1);

            int bills = hunt.Bills.Count;
            if (bills > _bills)
            {
                logger.LogInformation("Took a mark bill ({Bills} now)", bills);
                _bills = bills;
                _accept ??= _button - 1;
                NextEntry();
            }

            if (DateTime.Now > _giveUpAt)
                return Finish();

            if (FindWindow() is var window && window != null)
            {
                List<Pointer> buttons = Buttons(window);
                int index = _accept ?? _button;
                if (index >= buttons.Count || _button >= buttons.Count)
                {
                    window->Close(fireCallback: true);
                    NextEntry();
                    return ETaskResult.StillRunning;
                }

                _button++;
                ((AtkComponentButton*)buttons[index].Address)->ClickAddonButton(window);
                return ETaskResult.StillRunning;
            }

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectYesno>(out var yesno) && yesno.IsAddonReady)
            {
                yesno.Yes();
                return ETaskResult.StillRunning;
            }

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectString>(out var menu) && menu.IsAddonReady)
            {
                // The last one closes the menu.
                if (_entry >= menu.Entries.Length - 1)
                    return Finish();
                menu.Entries[_entry].Select();
                return ETaskResult.StillRunning;
            }

            if (condition[ConditionFlag.Mounted])
            {
                gameFunctions.Unmount();
                return ETaskResult.StillRunning;
            }

            if (condition[ConditionFlag.OccupiedInEvent] || condition[ConditionFlag.OccupiedInQuestEvent] || objectTable[0] is not { } player)
                return ETaskResult.StillRunning;

            // The button closed the window, and it wasn't the one that takes the bill.
            if (objectTable.Where(x => Task.Boards.Contains(GameFunctions.GetBaseId(x)))
                    .MinBy(x => Vector3.Distance(x.Position, player.Position)) is { } board)
            {
                gameFunctions.InteractWith(board);
                _nextTry = DateTime.Now.AddSeconds(2);
            }

            return ETaskResult.StillRunning;
        }

        private readonly record struct Pointer(nint Address);

        private void NextEntry()
        {
            _entry++;
            _button = 0;
        }

        private ETaskResult Finish()
        {
            StopNow();
            logger.LogInformation("Done at the hunt board with {Bills} bills", _bills);
            return ETaskResult.TaskComplete;
        }

        private static AtkUnitBase* FindWindow()
        {
            AtkUnitManager* manager = &RaptureAtkUnitManager.Instance()->AtkUnitManager;
            foreach (FFXIVClientStructs.Interop.Pointer<AtkUnitBase> entry in manager->AllLoadedUnitsList.Entries)
            {
                AtkUnitBase* addon = entry.Value;
                if (addon != null && addon->IsVisible && addon->IsReady &&
                    addon->NameString.StartsWith(WindowName, StringComparison.OrdinalIgnoreCase))
                    return addon;
            }

            return null;
        }

        private static List<Pointer> Buttons(AtkUnitBase* addon)
        {
            List<Pointer> buttons = [];
            for (int i = 0; i < addon->UldManager.NodeListCount; i++)
            {
                AtkResNode* node = addon->UldManager.NodeList[i];
                if (node == null || (ushort)node->Type < 1000 || !node->IsVisible())
                    continue;

                AtkComponentBase* component = ((AtkComponentNode*)node)->Component;
                if (component != null && component->GetComponentType() == ComponentType.Button &&
                    ((AtkComponentButton*)component)->IsEnabled && ((AtkComponentButton*)component)->ButtonTextNode != null)
                    buttons.Add(new((nint)component));
            }

            return buttons;
        }

        public void StopNow()
        {
            AtkUnitBase* window = FindWindow();
            if (window != null)
                window->Close(fireCallback: true);
            if (GenericHelpers.TryGetAddonByName("SelectString", out AtkUnitBase* menu) && menu->IsVisible)
                menu->Close(fireCallback: true);
        }

        public override bool ShouldInterruptOnDamage() => false;
    }
}
