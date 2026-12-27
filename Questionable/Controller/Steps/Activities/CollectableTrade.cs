// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Callback = ECommons.Automation.Callback;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.Controller.Steps.Activities;

// Trades collectables for scrips at an appraiser, until they are gone or no more scrips fit.
internal static class CollectableTrade
{
    internal sealed record Task(uint Appraiser, CollectableShop.Entry Entry) : ITask
    {
        public override string ToString() => $"TradeCollectables({Entry.Name})";
    }

    internal sealed unsafe class Executor(
        CollectableShop shop,
        GameFunctions gameFunctions,
        ICondition condition,
        ILogger<Executor> logger) : NpcTalk<Task>(gameFunctions, condition)
    {
        private const string WindowName = "CollectablesShop";
        private const uint ListNode = 28;
        private const uint KindMask = 0xF;
        private int _start;
        private int _left;
        private bool _picked;

        protected override uint Npc => Task.Appraiser;
        // They have no menu.
        protected override string Entry => string.Empty;
        protected override string[] Windows => [WindowName];

        protected override bool Start()
        {
            _start = _left = CollectableShop.Held(Task.Entry);
            _picked = false;
            return base.Start();
        }

        protected override bool IsDone() => CollectableShop.Held(Task.Entry) == 0 ||
            Inventory.Count(Task.Entry.ScripId, EItemQuality.NQ) + Task.Entry.Reward > shop.LimitOf(Task.Entry.ScripId);

        protected override bool Work()
        {
            AtkUnitBase* window = Find(WindowName);
            if (window == null)
                return false;

            int left = CollectableShop.Held(Task.Entry);
            if (left < _left)
            {
                _left = left;
                KeepTrying();
            }

            AddonMaster.CollectablesShop master = new((nint)window);
            if (_picked)
            {
                master.Trade();
                // Picked again when it doesn't work, in case something else was chosen.
                _picked = EzThrottler.Throttle("CollectableTrade.Pick", 5000) == false;
                return true;
            }

            int index = IndexOf(window, Task.Entry.Name);
            if (index < 0)
            {
                master.SelectDiscipleTab(Task.Entry.Job);
                return true;
            }

            Callback.Fire(window, true, 12, (uint)index);
            EzThrottler.Throttle("CollectableTrade.Pick", 5000, rethrottle: true);
            _picked = true;
            return true;
        }

        // The place among the items, not counting the headings.
        private static int IndexOf(AtkUnitBase* window, string name)
        {
            AtkComponentNode* node = window->GetComponentNodeById(ListNode);
            AtkComponentTreeList* list = node == null ? null : (AtkComponentTreeList*)node->Component;
            if (list == null || list->GetComponentType() != ComponentType.TreeList)
                return -1;

            int index = 0;
            foreach (var pointer in list->Items)
            {
                AtkComponentTreeListItem* item = pointer.Value;
                if (item == null || item->UIntValues.Count == 0 || IsHeading(item->UIntValues[0]))
                    continue;
                if (item->StringValues.Count > 0 && new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(item->StringValues[0].Value).ExtractText().Contains(name, StringComparison.OrdinalIgnoreCase))
                    return index;
                index++;
            }

            return -1;
        }

        internal static bool IsHeading(uint kind) => (AtkComponentTreeListItemType)(kind & KindMask) is
            AtkComponentTreeListItemType.CollapsibleGroupHeader or AtkComponentTreeListItemType.GroupHeader;

        protected override void End()
        {
            if (_left == _start)
                throw new TaskException(_LE("The appraiser didn't take '{0}'.", Task.Entry.Name));
            logger.LogInformation("Traded {Count}x {Item}", _start - CollectableShop.Held(Task.Entry), Task.Entry.Name);
        }
    }
}
