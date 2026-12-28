namespace OpenCity.Sim.Tests;

public class GarbageTrucksTests
{
    /// <summary>One street along y = 80, from x = 20 to 140, with buildings beside it, and a list of what was ordered.</summary>
    private sealed class Town : IBuildings
    {
        public readonly List<Lot?> Lots = [];
        public readonly List<int> People = [];
        public readonly List<GarbageState?> States = [];
        public readonly SimClock Clock = new();
        public readonly List<GarbageOrder> Orders = [];
        public readonly GarbageTrucks Trucks;
        public readonly RoadNetwork Roads = new();
        /// <summary>What happens the moment an order is given, besides being written down.</summary>
        public Action<GarbageOrder>? OnOrder;

        public Town()
        {
            var roads = Roads;
            for (var x = 20; x <= 140; x++) roads.Set(Street(x), 2);
            for (var x = 20; x <= 30; x++) roads.Set(Grid.Index(x, 20), 2); // a road to nowhere
            var components = new RoadComponents(roads);
            components.Recompute();
            Trucks = new GarbageTrucks(this, States, roads, components, Clock, order =>
            {
                Orders.Add(order);
                OnOrder?.Invoke(order);
            });
        }

        public static int Street(int x) => Grid.Index(x, 80);

        public int Add(BuildingKind kind, int x, int garbage = 0, int people = 0, int? access = null)
        {
            Lots.Add(new Lot(Lots.Count, 0, new(x, 81), 1, kind, kind == BuildingKind.Zoned ? ZoneType.Residential : ZoneType.None, IndustryKind.None, false, access ?? Street(x)));
            People.Add(people);
            States.Add(new GarbageState { Garbage = garbage });
            return Lots.Count - 1;
        }

        public int AddHome(int x, int garbage = 100, int people = 20, int? access = null) => Add(BuildingKind.Zoned, x, garbage, people, access);

        public void Remove(int id)
        {
            Lots[id] = null;
            States[id] = null;
        }

        public List<TripRequest> Trips => [.. Orders.OfType<GarbageOrder.Go>().Select(g => g.Trip)];

        public int Count => Lots.Count;
        public bool Exists(int id) => id >= 0 && id < Lots.Count && Lots[id] is not null;
        public Lot Lot(int id) => Lots[id]!.Value;
        public byte Level(int id) => 1;
        public int Occupants(int id) => People[id];
        public int Capacity(int id) => 1000;
        public bool Abandoned(int id) => false;
        public bool HasUtilities(int id) => true;
    }

    [Fact]
    public void Garbage_PilesUp_ToFiveDays_AndBagsShowOnTheThird()
    {
        var t = new Town();
        var home = t.AddHome(60, garbage: 0, people: 20);
        var changes = new List<bool>();
        for (var day = 0; day < 7; day++)
        {
            t.Clock.Tick = (long)day * SimClock.TicksPerDay;
            changes.Add(t.Trucks.CloseDay(home));
        }
        Assert.Equal([false, false, false, true, false, false, false], changes);
        Assert.True(t.States[home]!.TrashPile);
        Assert.Equal(100, t.States[home]!.Garbage);

        // it goes by who is there now: after most have left, the bins hold less
        t.People[home] = 3;
        t.Trucks.CloseDay(home);
        Assert.Equal(15, t.States[home]!.Garbage);
        t.People[home] = 0;
        Assert.False(t.Trucks.CloseDay(home));
        Assert.Equal(15, t.States[home]!.Garbage);
    }

    [Fact]
    public void Dump_SendsATruckToEachPile_NearestFirst()
    {
        var t = new Town();
        var far = t.AddHome(90);
        var near = t.AddHome(62);
        t.AddHome(61, garbage: 9); // not worth a stop
        t.AddHome(63, access: -1);
        t.AddHome(64, access: Grid.Index(25, 20)); // no way there
        var dump = t.Add(BuildingKind.GarbageDump, 60);
        t.Add(BuildingKind.GarbageDump, 58, access: -1);
        t.Trucks.SendOut();
        Assert.Equal(
            [
                new TripRequest(new(TripPurpose.Garbage, 0), VehicleKinds.Garbage, Town.Street(60), Town.Street(62), FromLot: dump, ToLot: near),
                new TripRequest(new(TripPurpose.Garbage, 1), VehicleKinds.Garbage, Town.Street(60), Town.Street(90), FromLot: dump, ToLot: far),
            ], t.Trips);
        t.Trucks.SendOut();
        Assert.Equal(2, t.Trucks.Out); // both piles are spoken for
    }

    [Fact]
    public void BagsOnTheCurb_AreFetched_HoweverFewTheyAre()
    {
        var t = new Town();
        t.States[t.AddHome(62, garbage: 1)]!.TrashPile = true;
        t.Add(BuildingKind.GarbageDump, 60);
        t.Trucks.SendOut();
        Assert.Single(t.Trips);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(11_700, 2)] // two more loads take it over the 12,000 it can hold
    [InlineData(12_000, 0)]
    public void Dump_HasTenTrucks_AndRoomForSoMuchADay(int collected, int trucks)
    {
        var t = new Town();
        for (var i = 0; i < 15; i++) t.AddHome(40 + i);
        var dump = t.Add(BuildingKind.GarbageDump, 60);
        t.States[dump]!.CollectedToday = collected;
        t.Trucks.SendOut();
        Assert.Equal(trucks, t.Trucks.Out);
        t.Trucks.EmptyDumps();
        Assert.Equal(0, t.States[dump]!.CollectedToday);
    }

    [Fact]
    public void Truck_Loads_GoesOnToTheNextPileClose_ThenHome()
    {
        var t = new Town();
        t.Clock.Tick = 4L * SimClock.TicksPerDay;
        int first = t.AddHome(62, garbage: 100, people: 20), second = t.AddHome(66, garbage: 50, people: 20);
        t.States[first]!.TrashPile = true;
        var dump = t.Add(BuildingKind.GarbageDump, 60);
        t.States[t.AddHome(80, garbage: 0)]!.LastCollectedDay = 4;
        t.Trucks.SendOut();
        t.Trucks.Arrived(1, failed: true); // the one for the second pile never got there
        Assert.Equal(1, t.Trucks.Out);

        Assert.True(t.Trucks.Arrived(0, failed: false));
        Assert.Equal((0, 4, false), (t.States[first]!.Garbage, t.States[first]!.LastCollectedDay, t.States[first]!.TrashPile));
        Assert.Equal((Town.Street(62), Town.Street(66)), (t.Trips[^1].From, t.Trips[^1].To));
        Assert.False(t.Trucks.Arrived(0, failed: false));
        Assert.Equal((Town.Street(66), Town.Street(60)), (t.Trips[^1].From, t.Trips[^1].To));
        Assert.Equal(0, t.States[dump]!.CollectedToday);
        Assert.False(t.Trucks.Arrived(0, failed: false));
        Assert.Equal(150, t.States[dump]!.CollectedToday);
        Assert.Equal(0, t.Trucks.Out);
        Assert.Equal(0, t.States[second]!.Garbage);
    }

    [Fact]
    public void FullTruck_GoesHome_AndLeavesTheRest()
    {
        var t = new Town();
        var home = t.AddHome(62, garbage: 500, people: 100);
        t.States[home]!.TrashPile = true;
        t.AddHome(63);
        t.Add(BuildingKind.GarbageDump, 60);
        t.Trucks.SendOut();
        Assert.False(t.Trucks.Arrived(0, failed: false));
        Assert.Equal((300, true), (t.States[home]!.Garbage, t.States[home]!.TrashPile)); // still more than a day's worth
        Assert.Equal(Town.Street(60), t.Trips[^1].To);
        // the pile is free again for another truck
        t.Trucks.SendOut();
        Assert.Equal(Town.Street(62), t.Trips[^1].To);
    }

    [Fact]
    public void NextPile_HasToBeWithinEightCells()
    {
        var t = new Town();
        t.AddHome(62);
        t.Add(BuildingKind.GarbageDump, 60);
        t.Trucks.SendOut();
        t.AddHome(71, garbage: 50);
        t.Trucks.Arrived(0, failed: false);
        Assert.Equal(Town.Street(60), t.Trips[^1].To);
    }

    [Fact]
    public void FailedTrip_LeavesThePileToAnother()
    {
        var t = new Town();
        t.AddHome(62);
        t.Add(BuildingKind.GarbageDump, 60);
        t.Trucks.SendOut();
        t.Trucks.Arrived(0, failed: true);
        Assert.Equal(0, t.Trucks.Out);
        t.Trucks.SendOut();
        Assert.Equal((2, 1), (t.Trips.Count, t.Trips[^1].Owner.Id));
        t.Trucks.Arrived(0, failed: false); // nobody by that number any more
        Assert.Equal(1, t.Trucks.Out);
    }

    [Fact]
    public void PileOnTheDumpsOwnCell_IsFetchedWithinTheOrder()
    {
        var t = new Town();
        var home = t.AddHome(61, access: Town.Street(60));
        var dump = t.Add(BuildingKind.GarbageDump, 60);
        t.OnOrder = order =>
        {
            if (order is GarbageOrder.Go { Trip: var trip }) t.Trucks.Arrived(trip.Owner.Id, failed: false);
        };
        t.Trucks.SendOut();
        Assert.Equal((0, 100, 0), (t.States[home]!.Garbage, t.States[dump]!.CollectedToday, t.Trucks.Out));
    }

    [Fact]
    public void PilesOnAClosedStreet_WaitUntilItOpens()
    {
        var t = new Town();
        // more of them than trucks, and nearer than the one that can be reached
        for (var x = 61; x < 73; x++) t.AddHome(x);
        t.AddHome(75);
        t.AddHome(77);
        t.Add(BuildingKind.GarbageDump, 60);
        for (var x = 61; x < 73; x++) t.Roads.Closed[Town.Street(x)] = true;
        t.Trucks.SendOut();
        Assert.Equal([Town.Street(75), Town.Street(77)], t.Trips.Select(g => g.To));
        // nor does a truck on its round go on to one of them
        t.Trucks.Arrived(1, failed: true);
        t.States[13]!.Garbage = 0;
        t.Trucks.Arrived(0, failed: false);
        Assert.Equal(Town.Street(60), t.Trips[^1].To);

        Array.Clear(t.Roads.Closed);
        t.Trucks.SendOut();
        Assert.Equal(Town.Street(61), t.Trips[3].To);
    }

    [Fact]
    public void RemovingTheDump_RecallsItsTrucks_AndFreesTheirPiles()
    {
        var t = new Town();
        t.AddHome(62);
        t.AddHome(64);
        var dump = t.Add(BuildingKind.GarbageDump, 60);
        t.Trucks.SendOut();
        t.Remove(dump);
        t.Trucks.Recall(dump);
        Assert.Equal([0, 1], Assert.IsType<GarbageOrder.Recall>(t.Orders[^1]).Owners.Select(o => o.Id).Order());
        Assert.Equal(0, t.Trucks.Out);
        var orders = t.Orders.Count;
        t.Trucks.Recall(dump);
        Assert.Equal(orders, t.Orders.Count);

        t.Add(BuildingKind.GarbageDump, 70);
        t.Trucks.SendOut();
        Assert.Equal(2, t.Trucks.Out);
    }
}
