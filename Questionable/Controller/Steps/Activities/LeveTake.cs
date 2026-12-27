// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Callback = ECommons.Automation.Callback;
using ECommons.Automation.UIInput;
using ECommons.ExcelServices;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Component.GUI;
using static Questionable.Functions.LeveFunctions;

namespace Questionable.Controller.Steps.Activities;

// Takes levequests from the levemete the player stands in front of.
internal static class LeveTake
{
    // Wanted: best first. Level: of the leves, because the window looks different from 60 on.
    internal sealed record Task(uint Levemete, Job Job, int Level, IReadOnlyList<uint> Wanted, int Count) : ITask
    {
        public override string ToString() => $"TakeLeves({Job}, {Count})";
    }

    internal static EMenu MenuOf(Job job) =>
        !CombatController.CantFight(job) ? EMenu.Battlecraft : job <= Job.CUL ? EMenu.Tradecraft : EMenu.Fieldcraft;

    internal sealed unsafe class Executor(
        LeveFunctions leves,
        GameFunctions gameFunctions,
        ICondition condition,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable
    {
        private const string WindowName = "GuildLeve";
        private const int TriesEach = 4;
        private static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan CloseLimit = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan ListWait = TimeSpan.FromSeconds(6);
        private readonly Dictionary<uint, int> _tries = [];
        private DateTime _giveUpAt;
        private DateTime _nextTry;
        private DateTime? _listSince;
        private int _before;
        private bool _finished;

        protected override bool Start()
        {
            _tries.Clear();
            _giveUpAt = DateTime.Now + Limit;
            _nextTry = DateTime.MinValue;
            _listSince = null;
            _before = Taken;
            _finished = false;
            return true;
        }

        private int Taken => Task.Wanted.Count(IsAccepted);

        public override ETaskResult Update()
        {
            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;
            _nextTry = DateTime.Now.AddMilliseconds(700);

            if (!_finished && (Taken - _before >= Task.Count || Allowances == 0 || Accepted.Count >= MaxAccepted || DateTime.Now > _giveUpAt))
                Finish();

            // A window that doesn't close mustn't keep the plan here.
            if (DateTime.Now > _giveUpAt + CloseLimit)
            {
                StopNow();
                return ETaskResult.TaskComplete;
            }

            if (YesNoWindow.TryGet(out var yesno))
            {
                yesno.Yes();
                return ETaskResult.StillRunning;
            }

            if (FindWindow() is var window && window != null)
            {
                if (_finished)
                    window->Close(fireCallback: true);
                else if (OpenTab(window))
                    TakeNext(window);
                return ETaskResult.StillRunning;
            }

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.Talk>(out var talk) && talk.IsAddonReady)
            {
                talk.Click();
                return ETaskResult.StillRunning;
            }

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectString>(out var menu) && menu.IsAddonReady)
            {
                EMenu wanted = _finished ? EMenu.Leave : MenuOf(Task.Job);
                string text = leves.TextOf(wanted);
                int entry = Array.FindIndex(menu.Entries, x => IsSame(x.Text, text));
                if (entry < 0 && !_finished)
                    Finish();
                // The last one closes the menu.
                menu.Entries[entry < 0 ? ^1 : entry].Select();
                return ETaskResult.StillRunning;
            }

            if (condition[ConditionFlag.Mounted])
            {
                gameFunctions.Unmount();
                return ETaskResult.StillRunning;
            }

            if (condition[ConditionFlag.OccupiedInEvent] || condition[ConditionFlag.OccupiedInQuestEvent])
                return ETaskResult.StillRunning;

            if (_finished)
                return ETaskResult.TaskComplete;

            gameFunctions.InteractWith(Task.Levemete);
            _nextTry = DateTime.Now.AddSeconds(2);
            return ETaskResult.StillRunning;
        }

        // The kind of work first, then the job. Leves for fighters are all in one list.
        private bool OpenTab(AtkUnitBase* window)
        {
            if (MenuOf(Task.Job) == EMenu.Battlecraft)
                return true;

            bool crafts = Task.Job.IsCrafter();
            uint kind = (Task.Level < 60, crafts) switch
            {
                (true, true) => 11,
                (true, false) => 10,
                (false, true) => 13,
                (false, false) => 12,
            };
            return Press(window, kind) && Press(window, (uint)Task.Job + (crafts ? 7u : 0u) - (crafts ? 0u : 1u));
        }

        private bool Press(AtkUnitBase* window, uint nodeId)
        {
            AtkComponentNode* node = window->GetComponentNodeById(nodeId);
            AtkComponentRadioButton* button = node == null ? null : node->GetAsAtkComponentRadioButton();
            if (button == null)
            {
                logger.LogWarning("The leve window has no button {Node}", nodeId);
                Finish();
                return false;
            }

            if (button->IsSelected)
                return true;

            button->ClickRadioButton(window);
            button->IsSelected = true;
            button->SetActive();
            _listSince = null;
            return false;
        }

        private void TakeNext(AtkUnitBase* window)
        {
            _listSince ??= DateTime.Now;
            IReadOnlySet<uint>? offered = Offered(Task.Wanted);
            uint next = Task.Wanted.FirstOrDefault(x => offered?.Contains(x) == true && !IsAccepted(x) && _tries.GetValueOrDefault(x) < TriesEach);
            if (next == 0)
            {
                if (DateTime.Now - _listSince < ListWait)
                    return;

                logger.LogInformation("Nothing more to take for {Job} among {Count} leves", Task.Job, offered?.Count ?? 0);
                Finish();
                return;
            }

            _listSince = DateTime.Now;
            if (GenericHelpers.TryGetAddonByName("JournalDetail", out AtkUnitBase* detail) && detail->IsReady && Selected == next)
            {
                _tries[next] = _tries.GetValueOrDefault(next) + 1;
                Callback.Fire(detail, true, 3, (int)next);
                return;
            }

            Callback.Fire(window, true, 13, 0, (int)next);
        }

        private static uint Selected
        {
            get
            {
                var agent = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentLeveQuest.Instance();
                return agent == null ? 0 : agent->LeveRowId;
            }
        }

        private void Finish()
        {
            _finished = true;
            logger.LogInformation("Took {Count} leves for {Job}, {Left} allowances left", Taken - _before, Task.Job, Allowances);
        }

        private static AtkUnitBase* FindWindow() =>
            GenericHelpers.TryGetAddonByName(WindowName, out AtkUnitBase* window) && window->IsVisible && window->IsReady ? window : null;

        public void StopNow()
        {
            if (FindWindow() is var window && window != null)
                window->Close(fireCallback: true);
            if (GenericHelpers.TryGetAddonByName("SelectString", out AtkUnitBase* menu) && menu->IsVisible)
                menu->Close(fireCallback: true);
        }

        public override bool ShouldInterruptOnDamage() => false;
    }
}
