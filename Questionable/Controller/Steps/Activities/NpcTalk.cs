// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.Controller.Steps.Activities;

// Talks to the NPC the player stands in front of, picks a menu entry and works in the window behind it.
internal abstract unsafe class NpcTalk<T>(GameFunctions gameFunctions, ICondition condition) : TaskExecutor<T>, ITaskExecutor.IStoppable
    where T : class, ITask
{
    private static readonly TimeSpan CloseLimit = TimeSpan.FromSeconds(30);
    private DateTime _giveUpAt;
    private DateTime _nextTry;

    protected abstract uint Npc { get; }
    // The entry of the NPC's menu.
    protected abstract string Entry { get; }
    // The windows that are left open at the end.
    protected abstract string[] Windows { get; }
    protected virtual TimeSpan Limit => TimeSpan.FromMinutes(1);
    // Nothing more to do: the windows are closed and the task ends.
    protected bool Finished { get; private set; }

    // It picked the entry, or nothing came of asking until the time was up.
    protected bool GotNowhere { get; private set; }

    // Asked again and again until it's over.
    protected abstract bool IsDone();
    // False: none of the windows is open.
    protected abstract bool Work();
    // The windows are closed. Throws when it didn't work.
    protected virtual void End()
    {
    }

    protected override bool Start()
    {
        _nextTry = DateTime.MinValue;
        Finished = GotNowhere = false;
        KeepTrying();
        return !IsDone();
    }

    // Something worked, so the time starts anew.
    protected void KeepTrying() => _giveUpAt = DateTime.Now + Limit;

    protected void Finish() => Finished = true;

    public override ETaskResult Update()
    {
        if (DateTime.Now < _nextTry)
            return ETaskResult.StillRunning;
        _nextTry = DateTime.Now.AddMilliseconds(700);

        if (!Finished && (IsDone() || DateTime.Now > _giveUpAt))
        {
            GotNowhere = !IsDone();
            Finish();
        }

        // A window that doesn't close mustn't keep the plan here.
        if (DateTime.Now > _giveUpAt + CloseLimit)
        {
            StopNow();
            End();
            return ETaskResult.TaskComplete;
        }

        if (Answer())
            return ETaskResult.StillRunning;

        if (condition[ConditionFlag.Mounted])
        {
            gameFunctions.Unmount();
            return ETaskResult.StillRunning;
        }

        if (condition[ConditionFlag.OccupiedInEvent] || condition[ConditionFlag.OccupiedInQuestEvent])
            return ETaskResult.StillRunning;

        if (Finished)
        {
            End();
            return ETaskResult.TaskComplete;
        }

        gameFunctions.InteractWith(Npc);
        _nextTry = DateTime.Now.AddSeconds(2);
        return ETaskResult.StillRunning;
    }

    private bool Answer()
    {
        if (YesNoWindow.TryGet(out var yesno))
        {
            if (Finished)
                yesno.No();
            else
                yesno.Yes();
            return true;
        }

        if (Finished ? Windows.Where(Close).ToList().Count > 0 : Work())
            return true;

        if (GenericHelpers.TryGetAddonMaster<AddonMaster.Talk>(out var talk) && talk.IsAddonReady)
        {
            talk.Click();
            return true;
        }

        if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectString>(out var menu) && menu.IsAddonReady)
        {
            Pick([.. menu.Entries.Select(x => x.Text)], x => menu.Entries[x].Select());
            return true;
        }

        if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectIconString>(out var icons) && icons.IsAddonReady)
        {
            Pick([.. icons.Entries.Select(x => x.Text)], x => icons.Entries[x].Select());
            return true;
        }

        return false;
    }

    private void Pick(string[] entries, Action<int> select)
    {
        int entry = Finished ? -1 : Array.FindIndex(entries, x => x.Trim().Equals(Entry.Trim(), StringComparison.OrdinalIgnoreCase));
        if (entry < 0)
            Finish();
        GotNowhere |= entry >= 0;
        // The last one closes the menu.
        select(entry < 0 ? entries.Length - 1 : entry);
    }

    protected static AtkUnitBase* Find(string name) =>
        GenericHelpers.TryGetAddonByName(name, out AtkUnitBase* window) && window->IsVisible && window->IsReady ? window : null;

    protected static bool Close(string name)
    {
        AtkUnitBase* window = Find(name);
        if (window == null)
            return false;

        window->Close(fireCallback: true);
        return true;
    }

    public virtual void StopNow()
    {
        foreach (string window in Windows.Concat(["SelectString", "SelectIconString"]))
            Close(window);
    }

    public override bool ShouldInterruptOnDamage() => false;
}
