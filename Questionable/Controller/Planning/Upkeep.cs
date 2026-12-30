using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Common;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;

namespace Questionable.Controller.Planning;

// What has to be done now and then between the rounds of a plan. None of it counts as a failure of the goal.
[RegisterSingleton]
internal sealed class Upkeep(
    Repair.Factory repair,
    Supplies.Factory supplies,
    JunkSale.Factory junkSale,
    RetainerPass retainers,
    AutoRetainerIpc autoRetainer,
    QuestFunctions questFunctions,
    IDataManager dataManager,
    Configuration configuration)
{
    private static readonly TimeSpan RepairWait = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan MateriaWait = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan FoodWait = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan BellWait = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan RoomWait = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan DeliveryWait = TimeSpan.FromMinutes(40);
    private static readonly TimeSpan FailedWait = TimeSpan.FromHours(1);
    private static readonly TimeSpan UselessWait = TimeSpan.FromHours(3);

    private DateTime _nextDelivery;
    private DateTime _nextSale;
    private DateTime _nextRepair;
    private DateTime _nextFood;
    private DateTime _nextBell;
    private DateTime _nextMateria;
    private DateTime _nextRoom;

    public void Reset() => _nextDelivery = _nextSale = _nextRepair = _nextFood = _nextBell = _nextMateria = _nextRoom = DateTime.MinValue;

    public GoalRound? Next(DateTime now)
    {
        // Gear that the Grand Company should get has to stay in the bags.
        if (now >= _nextRoom && configuration.Plan.DeliverGearBelow <= 0 && Inventory.FreeSlots() < GatherGoal.KeepFree)
        {
            _nextRoom = now + RoomWait;
            BagRoom.Make(dataManager);
        }

        // Before anything is handed in or sold, because the materia would be gone with it.
        if (configuration.Plan.ExtractMateria && now >= _nextMateria && MateriaExtraction.IsNeeded(questFunctions, dataManager))
        {
            _nextMateria = now + MateriaWait;
            int pieces = MateriaExtraction.Count(dataManager);
            return Extra(_L("Extracting materia"), [new MateriaExtraction.Task()]) with
            {
                Proof = GoalRound.Need(() => MateriaExtraction.Count(dataManager) < pieces, _L("some gear still has its materia")),
                Ended = ok => _nextMateria = Later(ok, _nextMateria),
            };
        }

        if (now >= _nextDelivery && Inventory.FreeSlots() is var free && free < configuration.Plan.DeliverGearBelow &&
            autoRetainer.IsReady() && GearDelivery.Tasks() is { } delivery)
        {
            _nextDelivery = now + DeliveryWait;
            return Extra(_L("Handing in gear for seals"), delivery) with
            {
                // Nothing in the bags was gear to hand in, so another trip soon wouldn't help either.
                Ended = ok => _nextDelivery = ok && Inventory.FreeSlots() > free ? _nextDelivery : DateTime.Now + UselessWait,
            };
        }

        // After the seals, which are worth more than what a vendor pays.
        if (now >= _nextSale && junkSale.CreateTasks() is { Count: > 0 } sale)
        {
            int before = Inventory.FreeSlots();
            _nextSale = now + DeliveryWait;
            return Extra(_L("Selling what you don't need"), sale) with
            {
                // Its rules keep what is left.
                Ended = ok => _nextSale = ok && JunkSale.Helped(JunkSale.Sold, before, Inventory.FreeSlots()) ? _nextSale : DateTime.Now + UselessWait,
            };
        }

        if (configuration.Plan.Repair && now >= _nextRepair && repair.CreateTasks() is { Count: > 0 } tasks)
        {
            _nextRepair = now + RepairWait;
            return Extra(_L("Repairing gear"), tasks) with { Ended = ok => _nextRepair = Later(ok, _nextRepair) };
        }

        if (supplies.CreateTasks() is { Count: > 0 } buys)
            return Extra(_L("Buying supplies"), buys);

        if (configuration.General.SendRetainers && now >= _nextBell && retainers.HasReadyRetainers)
        {
            _nextBell = now + BellWait;
            // Without its group end, which would do a quest step again.
            return Extra(_L("Sending out retainers"), [.. SummoningBell.Tasks(configuration.General.RetainerBell).Where(x => x is not SummoningBell.Done)]) with
            {
                Proof = GoalRound.Need(() => !retainers.HasReadyRetainers, _L("some retainers are still waiting")),
                Ended = ok => _nextBell = Later(ok, _nextBell),
            };
        }

        // Last, so that it isn't eaten before a trip to town.
        if (now >= _nextFood && Food.IsNeeded(configuration.Plan.FoodId))
        {
            _nextFood = now + FoodWait;
            return Extra(_L("Eating"), [new Food.Task(configuration.Plan.FoodId)]) with { Ended = ok => _nextFood = Later(ok, _nextFood) };
        }

        return null;
    }

    // What didn't work would only cost time again soon.
    private static DateTime Later(bool ok, DateTime planned) => ok ? planned : DateTime.Now + FailedWait;

    private static GoalRound Extra(string label, IReadOnlyList<ITask> tasks) => new(label) { Tasks = tasks, IsExtra = true };
}
