// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Movement;
using Questionable.Controller.Steps.Shared;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Fills the hunting logs of a class and the own Grand Company, and applies for its next rank.
[RegisterSingleton<IGoalRunner, HuntingLogGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class HuntingLogGoal(
    HuntingLog log,
    CompanyRanks ranks,
    MobSpots spots,
    MobRoutes routes,
    MobSightings sightings,
    ZoneEntry zoneEntry,
    DutyRuns dutyRuns,
    TerritoryData territoryData,
    JobLeveling leveling,
    ClassJobUtils classJobUtils,
    IClientState clientState) : IGoalRunner
{
    // A log that isn't open yet doesn't count kills.
    private const int MaxEmpty = 4;

    internal sealed record Place(HuntingLog.Entry Entry, uint TerritoryId, TerritoryData.CfcData? Dungeon = null);

    private readonly Dictionary<byte, int> _empty = [];
    private byte? _refusedRank;

    public EGoal Kind => EGoal.HuntingLog;

    public void Begin()
    {
        _empty.Clear();
        _refusedRank = null;
    }

    public GoalCheck Check(PlanGoal goal)
    {
        Job job = leveling.FighterFor(goal);
        if (CombatController.CantFight(job))
            return GoalCheck.Blocked(CombatController.CantFightMessage.Shown);
        if (job != JobLeveling.CurrentJob)
            return classJobUtils.GetJobGearSets(combatOnly: true).Any(x => x.ClassJob == job)
                ? GoalCheck.Ready
                : GoalCheck.Blocked(_LF("No gearset found for {0}", job));

        CompanyRanks.ENeed need = ranks.Missing();
        if (CanApply(need) || Places(job).Any())
            return GoalCheck.Ready;
        if (Logs(job).Any(x => !log.IsDone(x)))
            return GoalCheck.Blocked(_L("The enemies that are left weren't found, are too strong or are somewhere you can't go yet."));
        return need switch
        {
            CompanyRanks.ENeed.Seals => GoalCheck.Blocked(_LF("Your logs are done. The next rank costs {0} seals (you have {1}).", ranks.Price, CompanyRanks.Seals)),
            CompanyRanks.ENeed.Quest => GoalCheck.Blocked(_LF("Your logs are done. The next rank needs the quest '{0}'.", ranks.QuestName ?? "?")),
            _ => GoalCheck.Done(_L("Your hunting logs are done")),
        };
    }

    public bool HasWorkHere(PlanGoal goal) =>
        leveling.FighterFor(goal) is var job && job == JobLeveling.CurrentJob && !CanApply(ranks.Missing()) &&
        Places(job).Any(x => x.Dungeon == null && x.TerritoryId == clientState.TerritoryType);

    public IEnumerable<uint> NextZones(PlanGoal goal) =>
        Order([.. Places(leveling.FighterFor(goal))], clientState.TerritoryType, _ => 0).Select(x => x.TerritoryId).Distinct();

    public GoalRound? CreateRound(PlanGoal goal)
    {
        Job job = leveling.FighterFor(goal);
        if (job != JobLeveling.CurrentJob)
            return JobLeveling.SwitchRound(job);

        if (CanApply(ranks.Missing()) && CompanyRanks.OwnOfficer is { } officer)
        {
            byte rank = CompanyRanks.Rank;
            return new(_L("Applying for the next rank"))
            {
                Tasks =
                [
                    new Travel.Task(officer.TerritoryId, officer.Position, officer.DataId),
                    new MountStep.UnmountTask(),
                    new Promotion.Task(officer.DataId),
                ],
                Count = () => CompanyRanks.Rank - rank,
                Ended = _ => _refusedRank = CompanyRanks.Rank == rank ? rank : null,
            };
        }

        uint here = clientState.TerritoryType;
        if (Order([.. Places(job)], here, x => routes.Distance(here, x.Entry.NameId)).FirstOrDefault() is not { } place)
            return null;

        HuntingLog.Entry entry = place.Entry;
        int left = HuntingLog.KillsLeft(entry);
        int Killed() => left - HuntingLog.KillsLeft(entry);
        if (place.Dungeon is { } dungeon)
            return new(_LF("{0} for {1}", dungeon.Name, entry.Name))
            {
                Tasks = dutyRuns.Tasks(dungeon),
                Count = Killed,
                Ended = _ =>
                {
                    if (Killed() <= 0)
                        sightings.NoteMissing(place.TerritoryId, entry.NameId);
                },
            };

        if (place.TerritoryId != here)
            return zoneEntry.RoundTo(place.TerritoryId);

        HuntFunctions.Mark mark = new(Bill: 0, entry.Slot, entry.NameId, entry.Name, place.TerritoryId, MapId: 0, PlaceNameId: 0, entry.Kills, IsFate: false);
        return new(_LF("Hunting {0}", entry.Name))
        {
            Tasks =
            [
                new HuntStep.Task(mark, routes.Create(place.TerritoryId, entry.NameId, area: null), () => HuntingLog.KillsLeft(entry)),
                new Combat.Recheck(),
            ],
            Count = Killed,
            Ended = ok =>
            {
                _empty[entry.Log] = Killed() > 0 ? 0 : _empty.GetValueOrDefault(entry.Log) + 1;
                if (!ok)
                    sightings.NoteMissing(place.TerritoryId, entry.NameId);
            },
        };
    }

    // Dungeons last, because the way there leaves the zone. Otherwise the zone with the most of them, so it takes fewer trips.
    internal static IEnumerable<Place> Order(IReadOnlyList<Place> places, uint here, Func<Place, float> distance)
    {
        Dictionary<uint, int> counts = places.CountBy(x => x.TerritoryId).ToDictionary();
        return places.OrderBy(x => x.Dungeon != null).ThenByDescending(x => x.TerritoryId == here)
            .ThenByDescending(x => counts[x.TerritoryId]).ThenBy(x => x.TerritoryId)
            .ThenBy(x => x.TerritoryId == here ? distance(x) : 0);
    }

    private bool CanApply(CompanyRanks.ENeed need) => need == CompanyRanks.ENeed.Nothing && _refusedRank != CompanyRanks.Rank;

    private IEnumerable<byte> Logs(Job job) => new[] { log.LogOf(job), log.CompanyLog }.OfType<byte>();

    private IEnumerable<Place> Places(Job job)
    {
        int level = JobLeveling.LevelOf(job);
        foreach (HuntingLog.Entry entry in Logs(job).Where(x => _empty.GetValueOrDefault(x) < MaxEmpty).SelectMany(log.Open))
        {
            if (spots.DungeonOf(entry.NameId) is { } inside)
            {
                if (!sightings.IsMissing(inside, entry.NameId) && territoryData.AllCfcs.FirstOrDefault(x => x.TerritoryId == inside) is { } dungeon &&
                    dutyRuns.CanRun(dungeon))
                    yield return new(entry, inside, dungeon);
                continue;
            }

            foreach (IGrouping<uint, MobSpots.Spot> zone in spots.Of(entry.NameId).GroupBy(x => x.TerritoryId))
                if (IsStrongEnough(level, zone.Key, zone.Max(x => x.Level)) && !sightings.IsMissing(zone.Key, entry.NameId) && zoneEntry.CanEnter(zone.Key))
                    yield return new(entry, zone.Key);
        }
    }

    // Enemies of the same level can be beaten; without their level, the zone's says enough.
    internal static bool IsStrongEnough(int level, uint territoryId, int enemyLevel) =>
        enemyLevel > 0 ? level >= enemyLevel : HuntGoal.IsStrongEnough(level, territoryId);
}
