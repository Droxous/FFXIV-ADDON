using ECommons.ExcelServices;
using Questionable.Controller.Steps.Activities;
using Questionable.Windows.ConfigComponents;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Windows;

[RegisterSingleton]
internal sealed class PlanWindow : LWindow
{
    private readonly Configuration _configuration;
    private readonly Planner _planner;
    private readonly ClassJobUtils _classJobUtils;
    private readonly TerritoryData _territoryData;
    private readonly RunLogWindow _runLogWindow;
    private readonly GatheringData _gatheringData;
    private readonly PriorityPresets _presets;
    private readonly NightCheck _nightCheck;
    private readonly PlanPreview _preview;
    private readonly PlanSchedule _schedule;
    private readonly FishGoal? _fish;
    private readonly TreasureMaps _treasureMaps;
    private readonly DutyRuns _dutyRuns;
    private readonly ItemOffers _offers;
    private readonly PluginConfigComponent _plugins;
    private readonly JunkAwayAccess _junkAway;
    private PlanGoal? _open;
    private string _search = string.Empty;
    private int _ownHighest;
    private int _levelTo;
    private List<uint> _food = [];
    private List<(uint ItemId, string Name)>? _crafts;
    private List<(uint ItemId, string Name)>? _drops;
    private List<(ItemOffers.Offer Offer, string Name)> _sold = [];
    private List<(GatheringData.Spot Spot, string Name)>? _items;

    public PlanWindow(Configuration configuration, Planner planner, ClassJobUtils classJobUtils, TerritoryData territoryData,
        RunLogWindow runLogWindow, GatheringData gatheringData, PriorityPresets presets, NightCheck nightCheck, PlanPreview preview,
        PlanSchedule schedule, TreasureMaps treasureMaps, DutyRuns dutyRuns, ItemOffers offers, PluginConfigComponent plugins, JunkAwayAccess junkAway,
        IEnumerable<IGoalRunner> runners)
        : base(_L("Plan") + "###QuestionablePlan")
    {
        _configuration = configuration;
        _planner = planner;
        _classJobUtils = classJobUtils;
        _territoryData = territoryData;
        _runLogWindow = runLogWindow;
        _gatheringData = gatheringData;
        _presets = presets;
        _nightCheck = nightCheck;
        _preview = preview;
        _schedule = schedule;
        _treasureMaps = treasureMaps;
        _dutyRuns = dutyRuns;
        _offers = offers;
        _plugins = plugins;
        _junkAway = junkAway;
        _fish = runners.OfType<FishGoal>().FirstOrDefault();
        Size = new Vector2(520, 560);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void DrawContent()
    {
        DrawTop();
        DrawGoals();
        DrawAdd();
        DrawPreview();
        DrawNightCheck();
        DrawOptions();
    }

    private void DrawTop()
    {
        if (_planner.IsRunning)
        {
            if (Genesis.Widgets.DangerButton(_L("Stop")))
                _planner.Cancel();
            ImGui.SameLine();
            if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.StepForward, _L("Next goal")))
                _planner.SkipCurrent();
            if (ImGui.IsItemHovered())
                QstWidgets.Tooltip(_L("Leaves the current goal for this run and goes on with the next one."));
        }
        else
        {
            using (ImRaii.Disabled(!_planner.CanStart))
                if (Genesis.Widgets.PrimaryButton(_L("Start plan")))
                    _planner.Start();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                QstWidgets.Tooltip(_planner.CanStart
                    ? _L("Does the goals below from top to bottom. When one can't go on, the next one gets its turn.")
                    : _L("Add a goal, log in and stop the current run first."));
            if (_planner.CanContinue)
            {
                ImGui.SameLine();
                if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Redo, _L("Continue")))
                    _planner.Continue();
                if (ImGui.IsItemHovered())
                    QstWidgets.Tooltip(_L("Goes on with the last plan where it stopped, with everything it had already counted. Goals you changed since then start over."));
            }
        }

        ImGui.SameLine();
        if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.ClipboardList, _L("Run Log")))
            _runLogWindow.IsOpenAndUncollapsed = true;

        if (!_planner.IsRunning && _schedule.Next is { } next)
        {
            Genesis.Widgets.TextWrapped(_LF("Starts by itself at {0}", next.ToString("g", CultureInfo.CurrentCulture)), QstTheme.Accent);
            ImGui.SameLine();
            if (ImGui.SmallButton(_L("Not this time")))
                _schedule.SkipNext();
        }

        if (_planner.Status is { } status)
            Genesis.Widgets.TextWrapped(status, QstTheme.Accent);
        else
            Genesis.Widgets.TextWrapped(_L("Goals run from top to bottom. A goal that can't go on is put on hold and tried again later."), QstTheme.TextMuted);
    }

    private void DrawGoals()
    {
        List<PlanGoal> goals = _configuration.Plan.Goals;
        Action? change = null;
        for (int i = 0; i < goals.Count; i++)
        {
            PlanGoal goal = goals[i];
            int index = i;
            using var id = ImRaii.PushId(i);
            bool current = _planner.Current?.Goal == goal;
            Vector2 stop = ImGui.GetCursorScreenPos();
            float top = ImGui.GetCursorPosY();
            ImGui.Indent(QstWidgets.StopGutter);
            using (QstWidgets.Card(highlighted: current))
            {
                bool enabled = goal.Enabled;
                float buttons = ImGui.GetFrameHeight() * 4 + ImGui.GetStyle().ItemSpacing.X * 3;
                float buttonsAt = ImGui.GetCursorPosX() + Genesis.Widgets.Available - buttons;
                if (Genesis.Widgets.Check(GoalNames.Of(goal), ref enabled))
                {
                    goal.Enabled = enabled;
                    Save();
                }

                // SameLine(x) would add the card's own offset once more and push them out of it.
                ImGui.SameLine();
                ImGui.SetCursorPosX(buttonsAt);
                if (QstWidgets.RailButton(FontAwesomeIcon.Cog, _L("Options"), enabled: HasOptions(goal.Kind)))
                    _open = _open == goal ? null : goal;
                ImGui.SameLine();
                if (QstWidgets.RailButton(FontAwesomeIcon.ArrowUp, _L("Move up"), enabled: i > 0))
                    change = () => (goals[index - 1], goals[index]) = (goals[index], goals[index - 1]);
                ImGui.SameLine();
                if (QstWidgets.RailButton(FontAwesomeIcon.ArrowDown, _L("Move down"), enabled: i < goals.Count - 1))
                    change = () => (goals[index + 1], goals[index]) = (goals[index], goals[index + 1]);
                ImGui.SameLine();
                if (QstWidgets.RailButton(FontAwesomeIcon.Trash, _L("Remove")))
                    change = () => goals.RemoveAt(index);

                if (goal.Kind == EGoal.LevelJob)
                    DrawLevel(goal);
                DrawState(goal);
                if (goal.Enabled)
                    _plugins.DrawMissing(goal);
                if (_open == goal)
                    DrawGoalOptions(goal);
            }

            ImGui.Unindent(QstWidgets.StopGutter);
            bool done = _planner.Progress?.Entries.Any(x => x.Goal == goal && x.Finished) == true;
            QstWidgets.DrawStop(stop, ImGui.GetCursorPosY() - top, i + 1, current, done, last: i == goals.Count - 1);
        }

        if (change == null)
            return;

        change();
        Save();
    }

    private void Save()
    {
        _configuration.Save();
        _nightCheck.Refresh();
        _preview.Refresh();
    }

    private static bool HasOptions(EGoal kind) => kind is not (EGoal.Dailies or EGoal.Deliveries or EGoal.Cactpot or EGoal.WondrousTails or EGoal.Sightseeing);

    private void DrawState(PlanGoal goal)
    {
        PlanProgress.Entry? entry = _planner.Progress?.Entries.FirstOrDefault(x => x.Goal == goal);
        if (entry == null)
            return;

        if (entry.Finished)
            QstWidgets.Chip(entry.Note ?? _L("Done"), QstTheme.TextMuted);
        else if (entry.NotBefore is { } at && at > DateTime.Now && _planner.IsRunning)
            Genesis.Widgets.TextWrapped(_LF("On hold until {0}: {1}", at.ToString("g", CultureInfo.CurrentCulture), entry.Note ?? string.Empty), QstTheme.Amber);
        else if (entry.Count > 0 || entry.Worked > TimeSpan.FromMinutes(1))
            QstWidgets.Chip(goal.Count > 0
                ? _LF("{0} of {1}, {2} min", entry.Count, goal.Count, (int)entry.Worked.TotalMinutes)
                : _LF("{0} done, {1} min", entry.Count, (int)entry.Worked.TotalMinutes), QstTheme.TextMuted);
    }

    private void DrawGoalOptions(PlanGoal goal)
    {
        bool changed = false;
        switch (goal.Kind)
        {
            case EGoal.LevelJob:
                DrawJob(goal, x => !CombatController.CantFight(x) || JobLeveling.IsGatherer(x) || x.IsCrafter() || x == Job.FSH,
                    _L("Crafters need Artisan, Miner and Botanist need Gather & Chill, and Fisher needs Feesh.") + " " +
                    _L("A group levels one combat job after the other, the furthest one first, then crafters and gatherers, the lowest one first. Jobs without a gearset are unlocked and get one, as far as the story allows."), groups: true);
                break;

            case EGoal.Dungeon:
                DrawDungeon(goal);
                break;

            case EGoal.Fates:
                DrawZone(goal);
                break;

            case EGoal.Gather:
                DrawItem(goal);
                break;

            case EGoal.Fish:
                DrawFish(goal);
                break;

            case EGoal.Craft:
                DrawCraft(goal);
                break;

            case EGoal.SideQuests:
                DrawSideQuests(goal);
                DrawExpansion(goal);
                break;

            case EGoal.Aetherytes:
                DrawExpansion(goal);
                break;

            case EGoal.Buy:
                DrawBuy(goal);
                break;

            case EGoal.Gear:
                DrawFighter(goal);
                int itemLevel = goal.ItemLevel;
                if (Genesis.Widgets.NumberRow(_L("Up to item level"), ref itemLevel, 0, 999, step: 5, help: _L("0 means as high as it can get. It ends when nothing it can do brings better gear.")))
                    (goal.ItemLevel, changed) = (itemLevel, true);
                break;

            case EGoal.Tomestones:
            case EGoal.HuntingLog:
                DrawFighter(goal);
                break;

            case EGoal.Treasure:
                DrawMap(goal);
                DrawFighter(goal);
                break;

            case EGoal.Leves:
                DrawJob(goal, LeveGoal.HasLeves, _L("Jobs are listed when they have a gearset. Crafters need Artisan, and Fisher needs Feesh. Levequests for fighters end at level 58."));
                break;

            case EGoal.Collectables:
                DrawJob(goal, CollectablesGoal.Fits, _L("Jobs are listed when they have a gearset. Crafters need Artisan, Miner and Botanist need Gather & Chill, and Fisher needs Feesh."));
                DrawScrips(goal);
                break;

            case EGoal.Command:
                DrawCommand(goal);
                return;
        }

        if (goal.Kind is not (EGoal.LevelJob or EGoal.Gather or EGoal.Craft or EGoal.Fish or EGoal.Buy or EGoal.HuntingLog or EGoal.Gear))
        {
            int count = goal.Count;
            if (Genesis.Widgets.NumberRow(_L("How many times"), ref count, 0, 999, help: _L("0 means no limit.")))
                (goal.Count, changed) = (count, true);
        }

        int minutes = goal.Minutes;
        if (Genesis.Widgets.NumberRow(_L("Minutes at most"), ref minutes, 0, 1440, step: 10, help: _L("0 means no limit. What is being done is finished first.")))
            (goal.Minutes, changed) = (minutes, true);
        if (changed)
            Save();
    }

    private void DrawLevel(PlanGoal goal)
    {
        int level = goal.Level;
        if (Genesis.Widgets.NumberRow(_L("Up to level"), ref level, 2, 100, help: _L("Jobs that are there already are left alone. Add more goals of this kind for jobs that should stop at another level.")))
            Set(() => goal.Level = level);
    }

    private void DrawFighter(PlanGoal goal) => DrawJob(goal, x => !CombatController.CantFight(x), _L("Jobs are listed when they have a gearset."));

    private void DrawJob(PlanGoal goal, Func<Job, bool> fits, string help, bool groups = false)
    {
        string preview = groups && goal.Jobs != EJobGroup.None ? JobGroups.TitleOf(goal.Jobs)
            : goal.JobId == 0 ? _L("Current job") : ((Job)goal.JobId).ToString();
        Genesis.Widgets.ComboRow(_L("Job"), preview, () =>
        {
            if (ImGui.Selectable(_L("Current job"), goal is { JobId: 0, Jobs: EJobGroup.None }))
                Set(() => (goal.JobId, goal.Jobs) = (0, EJobGroup.None));
            foreach (EJobGroup group in groups ? JobGroups.All : [])
                if (ImGui.Selectable(JobGroups.TitleOf(group), goal.Jobs == group))
                    Set(() => (goal.JobId, goal.Jobs) = (0, group));
            foreach ((Job job, short level, short itemLevel) in _classJobUtils.GetJobGearSets(combatOnly: false)
                         .Where(x => fits(x.ClassJob)).DistinctBy(x => x.ClassJob))
                if (ImGui.Selectable($"{job} ({_LF("level {0}", level)}, i{itemLevel})", goal.JobId == (uint)job))
                    Set(() => (goal.JobId, goal.Jobs) = ((uint)job, EJobGroup.None));

            if (!groups)
                return;
            foreach (Job job in JobStart.Missing(EJobGroup.All, _classJobUtils.GetJobGearSets(combatOnly: false).Select(x => x.ClassJob)))
                if (ImGui.Selectable($"{job} ({_L("no gearset yet")})", goal.JobId == (uint)job))
                    Set(() => (goal.JobId, goal.Jobs) = ((uint)job, EJobGroup.None));
        }, help);
    }

    private void DrawDungeon(PlanGoal goal)
    {
        Genesis.Widgets.ComboRow(_L("Dungeon"), TerritoryData.CfcName(goal.DutyId) ?? _L("Pick one"), () =>
        {
            if (ImGui.IsWindowAppearing())
                _search = string.Empty;
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##search", _L("Search"), ref _search, 64);
            foreach (TerritoryData.CfcData duty in _territoryData.AllCfcs
                         .Where(x => _dutyRuns.IsOffered(x) && x.Name.Contains(_search, StringComparison.CurrentCultureIgnoreCase))
                         .OrderBy(x => x.RequiredLevel))
                if (ImGui.Selectable($"{duty.RequiredLevel}: {duty.Name}##{duty.Id}", goal.DutyId == duty.Id))
                    Set(() => goal.DutyId = duty.Id);
        }, _configuration.Duties.RunUnsynced
            ? _L("Duties that AutoDuty has a path for. Those without Duty Support are run unsynced, alone.")
            : _L("Duties with Duty Support that AutoDuty has a path for. For older ones, allow unsynced runs in the duty settings."));

        Genesis.Widgets.ComboRow(_L("Until you have"), goal.ItemId == 0 ? _L("Doesn't matter") : Svc.Data.ItemName(goal.ItemId), () =>
        {
            if (ImGui.IsWindowAppearing())
                _search = string.Empty;
            if (ImGui.Selectable(_L("Doesn't matter"), goal.ItemId == 0))
                Set(() => goal.ItemId = 0);
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##search", _L("Search"), ref _search, 64);
            if (_search.Trim().Length < 3)
                return;

            _drops ??= [.. Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Item>().Select(x => (x.RowId, Name: x.Name.ExtractText())).Where(x => x.Name.Length > 0)];
            foreach ((uint item, string name) in _drops
                         .Where(x => x.Name.Contains(_search.Trim(), StringComparison.CurrentCultureIgnoreCase)).Take(50))
                if (ImGui.Selectable($"{name}##{item}", goal.ItemId == item))
                    Set(() => (goal.ItemId, goal.ItemCount) = (item, 1));
        }, _L("Runs the dungeon until this is in your bags or armoury. Which dungeon drops it is up to you."));
        if (goal.ItemId != 0)
            DrawAmount(goal);
    }

    private void DrawBuy(PlanGoal goal)
    {
        Genesis.Widgets.ComboRow(_L("Pay with"), goal.CurrencyId == 0 ? _L("Pick one") : BuyGoal.NameOf(goal.CurrencyId), () =>
        {
            foreach (uint currency in _offers.Currencies)
                if (ImGui.Selectable($"{BuyGoal.NameOf(currency)}##{currency}", goal.CurrencyId == currency))
                    Set(() => (goal.CurrencyId, goal.ItemId) = (currency, 0));
        });
        using (ImRaii.Disabled(goal.CurrencyId == 0))
            Genesis.Widgets.ComboRow(_L("Item"), goal.ItemId == 0 ? _L("Pick one") : Svc.Data.ItemName(goal.ItemId), () =>
            {
                if (ImGui.IsWindowAppearing())
                {
                    _search = string.Empty;
                    _sold = [.. _offers.For(goal.CurrencyId).OrderBy(x => x.Price).DistinctBy(x => x.ItemId)
                        .Select(x => (x, Svc.Data.ItemName(x.ItemId))).OrderBy(x => x.Item2, StringComparer.CurrentCultureIgnoreCase)];
                }

                ImGui.SetNextItemWidth(-1);
                ImGui.InputTextWithHint("##search", _L("Search"), ref _search, 64);
                foreach ((ItemOffers.Offer offer, string name) in _sold
                             .Where(x => x.Name.Contains(_search, StringComparison.CurrentCultureIgnoreCase)).Take(50))
                    if (ImGui.Selectable($"{name} ({offer.Price})##{offer.ItemId}", goal.ItemId == offer.ItemId))
                        Set(() => goal.ItemId = offer.ItemId);
            }, _L("The price is behind the name. Some shops only sell to you after a quest."));

        if (goal.CurrencyId is not (0 or ItemOffers.Gil))
        {
            bool spends = BuyGoal.Spends(goal);
            if (Genesis.Widgets.SwitchRow(_L("Only spend what would go over the limit"), ref spends,
                    _L("Buys as many as it can once the currency is at 80% of what you can hold.")))
                Set(() => goal.ItemCount = spends ? 0 : 99);
        }

        if (!BuyGoal.Spends(goal))
            DrawAmount(goal);
    }

    private void DrawItem(PlanGoal goal)
    {
        Genesis.Widgets.ComboRow(_L("Item"), goal.ItemId == 0 ? _L("Pick one") : Svc.Data.ItemName(goal.ItemId), () =>
        {
            if (ImGui.IsWindowAppearing())
                _search = string.Empty;
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##search", _L("Search"), ref _search, 64);
            _items ??= [.. _gatheringData.SpotsFor(Job.MIN, 100).Concat(_gatheringData.SpotsFor(Job.BTN, 100)).DistinctBy(x => x.ItemId)
                .Select(x => (x, Svc.Data.ItemName(x.ItemId))).OrderBy(x => x.Item2, StringComparer.CurrentCultureIgnoreCase)];
            foreach ((GatheringData.Spot spot, string name) in _items
                         .Where(x => x.Name.Contains(_search, StringComparison.CurrentCultureIgnoreCase)).Take(50))
                if (ImGui.Selectable($"{name} ({spot.Job}, {_LF("level {0}", spot.Level)})##{spot.ItemId}", goal.ItemId == spot.ItemId))
                    Set(() => goal.ItemId = spot.ItemId);
        }, _L("Items from nodes that are always there."));
        DrawAmount(goal);
    }

    private void DrawFish(PlanGoal goal)
    {
        Genesis.Widgets.ComboRow(_L("Item"), goal.ItemId == 0 ? _L("Pick one") : Svc.Data.ItemName(goal.ItemId), () =>
        {
            if (ImGui.IsWindowAppearing())
                _search = string.Empty;
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##search", _L("Search"), ref _search, 64);
            foreach ((uint item, string name) in (_fish?.All ?? [])
                         .Where(x => x.Name.Contains(_search, StringComparison.CurrentCultureIgnoreCase)).Take(50))
                if (ImGui.Selectable($"{name}##{item}", goal.ItemId == item))
                    Set(() => goal.ItemId = item);
        }, _L("Some only bite at certain hours or in certain weather. After 45 minutes without the fish, the plan tries something else first."));
        DrawAmount(goal);
    }

    private void DrawMap(PlanGoal goal) =>
        Genesis.Widgets.ComboRow(_L("Map"), goal.ItemId == 0 ? _L("Best for your level") : Svc.Data.ItemName(goal.ItemId), () =>
        {
            if (ImGui.Selectable(_L("Best for your level"), goal.ItemId == 0))
                Set(() => goal.ItemId = 0);
            foreach (TreasureMaps.Map map in _treasureMaps.Solo)
                if (ImGui.Selectable($"{map.Level}: {map.Name}##{map.ItemId}", goal.ItemId == map.ItemId))
                    Set(() => goal.ItemId = map.ItemId);
        }, _L("The level is for gathering the map and for the fight."));

    private void DrawCraft(PlanGoal goal)
    {
        Genesis.Widgets.ComboRow(_L("Item"), goal.ItemId == 0 ? _L("Pick one") : Svc.Data.ItemName(goal.ItemId), () =>
        {
            if (ImGui.IsWindowAppearing())
                _search = string.Empty;
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##search", _L("Search"), ref _search, 64);
            _crafts ??= [.. Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Recipe>().Where(x => x.ItemResult.RowId != 0)
                .Select(x => (x.ItemResult.RowId, Name: x.ItemResult.ValueNullable?.Name.ExtractText() ?? string.Empty))
                .Where(x => x.Name.Length > 0).DistinctBy(x => x.RowId).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)];
            foreach ((uint item, string name) in _crafts
                         .Where(x => x.Name.Contains(_search, StringComparison.CurrentCultureIgnoreCase)).Take(50))
                if (ImGui.Selectable($"{name}##{item}", goal.ItemId == item))
                    Set(() => goal.ItemId = item);
        }, _L("Parts, vendor materials and gathered materials are taken care of. For others, bring them yourself."));
        DrawAmount(goal);
    }

    private void DrawExpansion(PlanGoal goal)
    {
        string all = _L("All expansions");
        Genesis.Widgets.ComboRow(_L("Expansion"), GoalExpansion.NameOf(goal) ?? all, () =>
        {
            if (ImGui.Selectable(all, goal.Expansion == 0))
                Set(() => goal.Expansion = 0);
            foreach (EExpansionVersion expansion in GoalExpansion.All)
                if (ImGui.Selectable(GoalExpansion.NameOf(expansion), goal.Expansion == GoalExpansion.ToSetting(expansion)))
                    Set(() => goal.Expansion = GoalExpansion.ToSetting(expansion));
        }, goal.Kind == EGoal.SideQuests ? _L("Quests that are needed first are done as well, also those of other expansions.") : null);
    }

    private void DrawSideQuests(PlanGoal goal)
    {
        string any = _L("Any for your level");
        Genesis.Widgets.ComboRow(_L("Which quests"), goal.Preset.Length == 0 ? any : _presets.GetName(goal.Preset) ?? _L("Pick one"), () =>
        {
            if (ImGui.Selectable(any, goal.Preset.Length == 0))
                Set(() => goal.Preset = string.Empty);
            foreach (string name in _configuration.Priority.Presets.Keys)
                DrawPreset(goal, PriorityPresets.CustomPrefix + name, name);
            foreach (IGrouping<PriorityPresets.EGroup, PriorityPresets.Preset> group in _presets.Grouped(_configuration.Advanced.Debug))
            {
                ImGui.TextDisabled(PriorityPresets.GroupName(group.Key));
                using var indent = ImRaii.PushIndent();
                foreach (PriorityPresets.Preset preset in group)
                    DrawPreset(goal, PriorityPresets.BuiltInPrefix + preset.Key, preset.Short ?? preset.Name);
            }
        }, _L("The lists are the presets from Priority Quests, your own included. Quests that need you, the main story or a higher level are left out."));
    }

    private void DrawPreset(PlanGoal goal, string presetId, string name)
    {
        if (ImGui.Selectable($"{name}##{presetId}", goal.Preset == presetId))
            Set(() => goal.Preset = presetId);
    }

    private void DrawAmount(PlanGoal goal)
    {
        int count = goal.ItemCount;
        if (Genesis.Widgets.NumberRow(_L("Until you have"), ref count, 1, 9999, step: 10))
            Set(() => goal.ItemCount = count);
    }

    private void DrawScrips(PlanGoal goal)
    {
        string any = _L("Any");
        Genesis.Widgets.ComboRow(_L("Which scrips"), goal.CurrencyId == 0 ? any : BuyGoal.NameOf(goal.CurrencyId), () =>
        {
            if (ImGui.Selectable(any, goal.CurrencyId == 0))
                Set(() => goal.CurrencyId = 0);
            foreach (uint scrip in ItemOffers.AllScrips)
                if (ImGui.Selectable($"{BuyGoal.NameOf(scrip)}##{scrip}", goal.CurrencyId == scrip))
                    Set(() => goal.CurrencyId = scrip);
        }, _L("Orange scrips need level 100. Add a goal that buys items to spend them."));
    }

    private void DrawZone(PlanGoal goal) =>
        Genesis.Widgets.ComboRow(_L("Zone"), goal.TerritoryId == 0 ? _L("Best for your level") : ZoneName(goal.TerritoryId), () =>
        {
            if (ImGui.Selectable(_L("Best for your level"), goal.TerritoryId == 0))
                Set(() => goal.TerritoryId = 0);
            foreach (FateZones.Zone zone in FateZones.All)
                if (ImGui.Selectable($"{zone.From}-{zone.To}: {ZoneName(zone.TerritoryId)}", goal.TerritoryId == zone.TerritoryId))
                    Set(() => goal.TerritoryId = zone.TerritoryId);
        }, _L("You need to be attuned to an aetheryte there."));

    private static string ZoneName(uint territoryId) => TerritoryData.GetNameAndId(territoryId);

    private void DrawCommand(PlanGoal goal)
    {
        string command = goal.Command;
        ImGui.TextUnformatted(_L("Commands to run"));
        if (ImGui.InputTextMultiline("##command", ref command, 1000, new Vector2(Genesis.Widgets.Available, ImGui.GetTextLineHeight() * 3.5f)))
            goal.Command = command;
        if (ImGui.IsItemDeactivatedAfterEdit())
            Save();

        int minutes = goal.Minutes;
        if (Genesis.Widgets.NumberRow(_L("Minutes to leave it alone"), ref minutes, 0, 1440, step: 5,
                help: _L("For commands that start another plugin, such as gathering or fishing. The plan goes on after this time.")))
            Set(() => goal.Minutes = minutes);

        string end = goal.EndCommand;
        ImGui.TextUnformatted(_L("Commands to run afterwards"));
        if (ImGui.InputTextMultiline("##endCommand", ref end, 1000, new Vector2(Genesis.Widgets.Available, ImGui.GetTextLineHeight() * 2.5f)))
            goal.EndCommand = end;
        if (ImGui.IsItemDeactivatedAfterEdit())
            Save();
    }

    private void DrawAdd()
    {
        if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Plus, _L("Add a goal")))
            ImGui.OpenPopup("AddGoal");
        ImGui.SameLine();
        if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Magic, _L("Ready-made plans")))
        {
            FindOwnHighest();
            ImGui.OpenPopup("PlanTemplates");
        }

        DrawTemplates();

        using ImRaii.PopupDisposable popup = ImRaii.Popup("AddGoal");
        if (!popup)
            return;

        foreach (EGoal kind in _planner.Kinds)
        {
            if (ImGui.Selectable(GoalNames.Of(kind)))
                Set(() =>
                {
                    FindOwnHighest();
                    PlanGoal goal = new() { Kind = kind, Level = _levelTo, Count = kind is EGoal.Dungeon or EGoal.Command or EGoal.OceanFishing ? 1 : 0 };
                    _configuration.Plan.Goals.Add(goal);
                    if (HasOptions(kind))
                        _open = goal;
                });
            if (ImGui.IsItemHovered())
                QstWidgets.Tooltip(GoalNames.Explain(kind));
        }
    }

    private void FindOwnHighest()
    {
        int highest = _classJobUtils.GetJobGearSets(combatOnly: false).Select(x => (int)x.Level).DefaultIfEmpty().Max();
        // What was picked before stays, until there's a new highest level.
        if (_levelTo == 0 || highest != _ownHighest)
            _levelTo = LevelTargets.Suggest(highest);
        _ownHighest = highest;
    }

    private void DrawLevelChoice()
    {
        ImGui.TextDisabled(_L("Plans that level jobs go up to level"));
        foreach (int level in LevelTargets.Choices(_ownHighest))
        {
            if (Genesis.Widgets.ChoiceButton(level.ToString(CultureInfo.CurrentCulture), level == _levelTo, QstTheme.Text))
                _levelTo = level;
            if (level == _ownHighest && ImGui.IsItemHovered())
                QstWidgets.Tooltip(_L("Your highest job. The others catch up with it."));
            ImGui.SameLine();
        }

        ImGui.NewLine();
        ImGui.Separator();
    }

    private void DrawTemplates()
    {
        using ImRaii.PopupDisposable popup = ImRaii.Popup("PlanTemplates");
        if (!popup)
            return;

        DrawLevelChoice();
        ImGui.TextDisabled(_L("Added below your goals"));
        foreach (PlanTemplates.ESection section in Enum.GetValues<PlanTemplates.ESection>())
        {
            using ImRaii.MenuDisposable menu = ImRaii.Menu(PlanTemplates.NameOf(section));
            if (!menu)
                continue;

            foreach (PlanTemplates.Template template in PlanTemplates.In(section))
                DrawTemplate(template.Name, template.Explanation, template.Goals);
            if (section is not (PlanTemplates.ESection.Unlock or PlanTemplates.ESection.Quests))
                continue;

            ImGui.Separator();
            ImGui.TextDisabled(_L("One expansion"));
            foreach (EExpansionVersion expansion in GoalExpansion.All)
                if (section == PlanTemplates.ESection.Quests)
                    DrawTemplate(GoalExpansion.NameOf(expansion), _L("Every side quest of this expansion that can run by itself."), () => PlanTemplates.SideQuests(expansion));
                else
                    DrawTemplate(GoalExpansion.NameOf(expansion), expansion == EExpansionVersion.ARealmReborn
                        ? _L("Dungeons, trials and raids, aetherytes, jobs, and Grand Company ranks with their hunting logs.")
                        : _L("Dungeons, trials and raids, aether currents for flying, aetherytes, jobs and Custom Deliveries of this expansion."),
                        () => PlanTemplates.Unlocks(expansion));
        }
    }

    private void DrawTemplate(string name, string explanation, Func<List<PlanGoal>> goals)
    {
        if (ImGui.MenuItem(name))
            Set(() => _configuration.Plan.Goals.AddRange(FillJobs(goals())));
        if (ImGui.IsItemHovered())
            QstWidgets.Tooltip(explanation);
    }

    // Collectables and levequests are done on one job, so the best one of the group is picked.
    private List<PlanGoal> FillJobs(List<PlanGoal> goals)
    {
        LevelTargets.Apply(goals, _levelTo);
        foreach (PlanGoal goal in goals.Where(x => x.Kind != EGoal.LevelJob && x.Jobs != EJobGroup.None))
        {
            goal.JobId = _classJobUtils.GetJobGearSets(combatOnly: false).Where(x => JobGroups.Includes(goal.Jobs, x.ClassJob))
                .OrderByDescending(x => x.Level).Select(x => (uint)x.ClassJob).FirstOrDefault();
            goal.Jobs = EJobGroup.None;
        }

        return goals;
    }

    private void DrawPreview()
    {
        if (_planner.IsRunning || !_planner.CanStart || !QstWidgets.SavedSection(_L("What it's going to do"), "PlanPreview", defaultOpen: false))
            return;

        PlanPreview.Result preview = _preview.Look();
        int number = 0;
        foreach (PlanPreview.Line line in preview.Lines)
        {
            Genesis.Widgets.TextWrapped($"{++number}. {line.Goal}{(line.Time is { } time ? $" ({About(time)})" : "")}", QstTheme.Text);
            using ImRaii.IndentDisposable indent = ImRaii.PushIndent();
            if (line.State == PlanPreview.EState.Done)
                Genesis.Widgets.TextWrapped(line.Text ?? _L("Done"), QstTheme.TextMuted);
            else if (line.Text != null)
                Genesis.Widgets.TextWrapped(line.Text, QstTheme.TextMuted);
            if (line.Stop != null)
                Genesis.Widgets.TextWrapped(line.State == PlanPreview.EState.Goes ? _LF("Will probably stop there: {0}", line.Stop) : line.Stop, QstTheme.Amber);
        }

        Genesis.Widgets.TextWrapped(preview switch
        {
            { IsComplete: true } => _LF("All of it: {0}", About(preview.Total)),
            { Total.Ticks: > 0 } => _LF("At least {0}. Goals without a time haven't been measured on this computer yet.", About(preview.Total)),
            _ => _L("The times show up once these goals have run on this computer."),
        }, QstTheme.Accent);
    }

    private static string About(TimeSpan time) => time.TotalMinutes < 90
        ? _LF("about {0} min", Math.Max(1, (int)Math.Round(time.TotalMinutes)))
        : _LF("about {0} h", (int)Math.Round(time.TotalHours));

    private void DrawNightCheck()
    {
        if (_planner.IsRunning || _configuration.Plan.Goals.Count == 0 || _nightCheck.Warnings is not { } warnings)
            return;

        using var section = QstWidgets.Section(_L("Before you leave it alone"));
        if (warnings.Count == 0)
        {
            Genesis.Widgets.TextWrapped(_L("Nothing found that would stop the plan."), QstTheme.TextMuted);
            return;
        }

        foreach (string warning in warnings)
            Genesis.Widgets.TextWrapped(warning, QstTheme.Amber);
    }

    private void DrawOptions()
    {
        using var section = QstWidgets.Section(_L("Options"));
        Configuration.PlanConfiguration plan = _configuration.Plan;

        bool loop = plan.Loop;
        if (Genesis.Widgets.SwitchRow(_L("Start over when everything is done"), ref loop,
                _L("Dailies and deliveries come back with their next reset.")))
            Set(() => plan.Loop = loop);

        int hours = plan.StopAfterHours;
        if (Genesis.Widgets.NumberRow(_L("End the plan after hours"), ref hours, 0, 72, help: _L("0 means no limit. What you set under Stopping runs at the end.")))
            Set(() => plan.StopAfterHours = hours);

        DrawSchedule(plan);

        bool levelForStory = plan.LevelForStory;
        if (Genesis.Widgets.SwitchRow(_L("Level up when quests need a higher level"), ref levelForStory,
                _L("Levels in dungeons or FATEs until the next quest can be done, then goes back to quests.")))
            Set(() => plan.LevelForStory = levelForStory);

        bool fates = plan.LevelInFates;
        if (Genesis.Widgets.SwitchRow(_L("Use FATEs where no dungeon fits"), ref fates,
                _L("For low levels, for jobs that Duty Support doesn't take, and when the best dungeon is far below your level.") + " " +
                _L("When the best dungeon is a few levels old, both are tried and the one that gives more XP per hour is kept.")))
            Set(() => plan.LevelInFates = fates);

        bool repair = plan.Repair;
        if (Genesis.Widgets.SwitchRow(_L("Repair gear between dungeons and FATEs"), ref repair,
                _L("Uses the condition and method set for repairs in the settings.")))
            Set(() => plan.Repair = repair);

        bool materia = plan.ExtractMateria;
        if (Genesis.Widgets.SwitchRow(_L("Extract materia between dungeons and FATEs"), ref materia,
                _L("From worn gear at 100% spiritbond, which then starts bonding again. The gear stays as it is.")))
            Set(() => plan.ExtractMateria = materia);

        int below = plan.DeliverGearBelow;
        if (Genesis.Widgets.NumberRow(_L("Hand in gear below free bag slots"), ref below, 0, 100,
                help: _L("Takes dungeon gear to your Grand Company for seals. Needs AutoRetainer, which decides what is handed in: check its list of protected items first. From rank Sergeant Second Class. Quest runs without a plan do this too, before picking up the next quest. 0 means never.")))
            Set(() => plan.DeliverGearBelow = below);

        int sellBelow = plan.SellJunkBelow;
        if (Genesis.Widgets.NumberRow(_L("Sell junk below free bag slots"), ref sellBelow, 0, 100,
                help: _L("Goes to a vendor and lets JunkAway sell by the rules you set there. Turn off JunkAway's practice mode and its question before selling first, and sell once by hand to see what it takes. Also between quests. 0: never.")))
            Set(() => plan.SellJunkBelow = sellBelow);
        if (plan.SellJunkBelow > 0 && !_junkAway.SellsAlone)
            Genesis.Widgets.TextWrapped(_L("JunkAway can't sell by itself yet: it isn't loaded, still practices, or asks before selling."), QstTheme.Amber);

        Genesis.Widgets.ComboRow(_L("Food"), plan.FoodId == 0 ? _L("Don't eat") : Svc.Data.ItemName(plan.FoodId), () =>
        {
            if (ImGui.IsWindowAppearing())
                _food = Food.InBags(Svc.Data);
            if (ImGui.Selectable(_L("Don't eat"), plan.FoodId == 0))
                Set(() => plan.FoodId = 0);
            foreach (uint food in _food)
                if (ImGui.Selectable($"{Svc.Data.ItemName(food)}##{food}", plan.FoodId == food))
                    Set(() => plan.FoodId = food);
        }, _L("Eaten between dungeons, FATEs, hunts and gathering, for the extra EXP. Lists the food in your bags."));
    }

    private void DrawSchedule(Configuration.PlanConfiguration plan)
    {
        bool daily = plan.StartDaily;
        if (Genesis.Widgets.SwitchRow(_L("Start the plan every day"), ref daily,
                _L("The game has to be open with a character logged in. It keeps you logged in until then, and says so in chat a minute before it starts.")))
            Set(() => plan.StartDaily = daily);
        if (!daily)
            return;

        bool reset = plan.StartAtReset;
        if (Genesis.Widgets.SwitchRow(_L("After the daily reset"), ref reset,
                _LF("At {0} your time, when dailies and allowances come back.", GameResets.DailyLocal.ToString("t", CultureInfo.CurrentCulture))))
            Set(() => plan.StartAtReset = reset);
        if (reset)
            return;

        int hour = plan.StartMinute / 60, minute = plan.StartMinute % 60;
        bool changed = Genesis.Widgets.NumberRow(_L("Start at this hour"), ref hour, 0, 23, format: "%02d");
        changed |= Genesis.Widgets.NumberRow(_L("and minute"), ref minute, 0, 59, step: 5, format: "%02d");
        if (changed)
            Set(() => plan.StartMinute = hour * 60 + minute);
    }

    private void Set(Action change)
    {
        change();
        Save();
    }
}
