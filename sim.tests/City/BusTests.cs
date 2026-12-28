using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class BusTests
{
    private const int Day = 72000;
    private static readonly int Y = Grid.Size / 2;
    private static readonly Int2[] StopCells = [new(34, Y), new(44, Y), new(84, Y), new(94, Y)];

    /// <summary>Homes at the west end of one long road, jobs at the east end.</summary>
    private static SimWorld Corridor(bool stops = true, bool line = true, int buses = 6, bool depot = true)
    {
        var w = SimWorld.CreateNew(11);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(100, Y), 4);
        w.PlaceUtility(new(60, Y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(62, Y + 1), BuildingKind.WaterPump);
        w.PlaceUtility(new(64, Y + 1), BuildingKind.SewagePlant);
        if (depot) w.PlaceUtility(new(66, Y + 1), BuildingKind.BusDepot);
        w.PaintZone(new(30, Y - 2), new(48, Y - 1), ZoneType.Residential);
        w.PaintZone(new(30, Y + 1), new(48, Y + 2), ZoneType.Residential);
        w.PaintZone(new(80, Y - 2), new(98, Y - 1), ZoneType.Industrial);
        w.PaintZone(new(80, Y + 1), new(98, Y + 2), ZoneType.Commercial);
        if (stops)
            foreach (var s in StopCells) Assert.True(w.ToggleBusStop(s));
        if (stops && line)
        {
            Assert.True(w.CreateBusLine(StopCells, loop: false));
            w.SetLineBuses(w.Buses.Lines[0].Id, buses);
            w.SetLineRushBuses(w.Buses.Lines[0].Id, buses);
        }
        return w;
    }

    private static void Run(SimWorld w, int ticks)
    {
        for (var i = 0; i < ticks; i++) w.Step();
    }

    private static int Travelling(SimWorld w)
    {
        var n = 0;
        for (var r = 0; r < w.People.Capacity; r++)
            if (w.People.Alive[r] && w.People.State[r] is ResidentState.ToWork or ResidentState.ToHome or ResidentState.ToShop or ResidentState.FromShop) n++;
        return n;
    }

    [Fact]
    public void StopsWithoutLine_NobodyRides()
    {
        var w = Corridor(line: false);
        Run(w, Day * 2);
        Assert.Equal(4, w.Buses.Stops.Count);
        Assert.Equal(0, w.BusesOut);
        Assert.Equal(0, w.Buses.RidersYesterday);
        Assert.Equal(0, w.BusTripsInProgress);
    }

    [Fact]
    public void Stop_NeedsPlainRoad_AndTogglesOff()
    {
        var w = Corridor(stops: false);
        Assert.False(w.ToggleBusStop(new(34, Y + 5)));
        var before = w.Budget.Money;
        Assert.True(w.ToggleBusStop(new(34, Y)));
        Assert.Equal(before - BusNetwork.StopCost, w.Budget.Money);
        Assert.True(w.ToggleBusStop(new(34, Y)));
        Assert.Empty(w.Buses.Stops);
        Assert.False(w.CreateBusLine([new(34, Y), new(44, Y)], false));
    }

    /// <summary>While a line is being drawn it shows the roads its buses will drive, there and back or round, not the crow's way.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALineBeingDrawn_FollowsTheRoads_AsItsBusesWill(bool loop)
    {
        var w = SimWorld.CreateNew(5);
        Array.Clear(w.Water);
        w.Budget.Money = 1_000_000;
        // a block to go round, one side of it one-way
        Assert.True(w.PlaceRoad(new(60, 40), new(70, 40), 2));
        Assert.True(w.PlaceRoad(new(70, 41), new(70, 50), 2));
        Assert.True(w.PlaceRoad(new(60, 50), new(69, 50), 2));
        Assert.True(w.PlaceRoad(new(60, 41), new(60, 49), 2));
        Assert.True(w.PlaceOneWay(new(60, 48), new(60, 42), false));
        Int2[] stops = [new(62, 40), new(70, 45), new(60, 46)];
        foreach (var s in stops) Assert.True(w.ToggleBusStop(s));

        var drawn = w.BusRouteThrough(stops, loop);
        Assert.Empty(w.Buses.Lines);
        for (var i = 1; i < drawn.Count; i++)
            if (drawn[i - 1] >= 0 && drawn[i] >= 0) Assert.Equal(1, Grid.FromIndex(drawn[i - 1]).ManhattanTo(Grid.FromIndex(drawn[i])));
        Assert.All(drawn, c => Assert.True(c < 0 || w.Roads.IsRoad(c)));
        Assert.True(w.CreateBusLine(stops, loop));
        var built = new List<int>();
        w.BusRoutePath(w.Buses.Lines[0], built);
        Assert.Equal(built, drawn);
    }

    [Fact]
    public void ALineBeingDrawn_StopsWhereNoRoadLeadsOn()
    {
        var w = SimWorld.CreateNew(5);
        Array.Clear(w.Water);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(new(60, 40), new(66, 40), 2));
        Assert.True(w.PlaceRoad(new(60, 50), new(66, 50), 2));
        Assert.Equal([Grid.Index(62, 40), -1, Grid.Index(62, 50), -1], w.BusRouteThrough([new(62, 40), new(62, 50)], false));
        Assert.Equal([Grid.Index(62, 40), -1], w.BusRouteThrough([new(62, 40)], false));
        Assert.Empty(w.BusRouteThrough([], false));
    }

    [Fact]
    public void BusLine_CarriesRiders_AndFaresArrive()
    {
        var w = Corridor();
        var line = w.Buses.Lines[0];
        Assert.Equal(new[] { 34, 44, 84, 94, 84, 44 }, line.Route.Select(c => c % Grid.Size).ToArray());
        var maxLoad = 0;
        for (var i = 0; i < Day * 3; i++)
        {
            w.Step();
            if (i % 50 == 0) maxLoad = Math.Max(maxLoad, w.MaxBusLoad);
        }
        Assert.True(line.RidersYesterday > 0, "nobody rode the bus");
        Assert.Equal(w.Buses.RidersYesterday, line.RidersYesterday);
        Assert.InRange(maxLoad, 1, BusNetwork.Capacity);
        Assert.InRange(line.PeakLoadYesterday, 0.01f, 1f);
        Assert.False(line.Broken);
        Assert.True(line.SegSeconds.All(s => s > 0));
        // every traveller is somewhere: in a vehicle, or in the bus system
        Assert.True(Travelling(w) <= w.PeopleInCars + w.WaitingForCompany + w.Traffic.Count + w.Traffic.PendingCount + w.BusTripsInProgress);
    }

    /// <summary>Buses start from a depot and go back to it: none appears at a stop, and without a depot the line does not run.</summary>
    [Fact]
    public void BusesComeOutOfTheDepot_AndGoBackIntoIt()
    {
        var w = Corridor(depot: false);
        Run(w, 5000);
        Assert.Equal(0, w.BusesOut);
        Assert.True(w.Buses.Lines[0].Broken);
        Assert.True(w.PlaceUtility(new(66, Y + 1), BuildingKind.BusDepot));
        var views = new List<VehicleView>();
        var known = new Dictionary<int, VehicleView>();
        void Watch(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                w.Step();
                w.Traffic.Snapshot(views);
                var now = views.Where(v => v.Kind == SimWorld.KindBus).ToDictionary(v => v.Tag);
                foreach (var (owner, v) in now)
                    if (known.TryGetValue(owner, out var p)) Assert.True(Math.Abs(v.X - p.X) + Math.Abs(v.Z - p.Z) < 8, "a bus jumped");
                    else Assert.True(InDepot(v), $"a bus appeared at {v.X / 24:0.0},{v.Z / 24:0.0}");
                foreach (var (owner, v) in known)
                    if (!now.ContainsKey(owner)) Assert.True(InDepot(v), $"a bus vanished at {v.X / 24:0.0},{v.Z / 24:0.0}");
                known = now;
            }
        }
        bool InDepot(VehicleView v) => v.X / 24 is >= 66 and < 68 && v.Z / 24 >= Y + 1;
        Watch(Day / 4);
        Assert.Equal(6, w.BusesOut);
        Assert.False(w.Buses.Lines[0].Broken);
        w.DeleteBusLine(w.Buses.Lines[0].Id);
        Watch(Day / 4);
        Assert.Empty(known);
    }

    /// <summary>With nowhere to park at work they ride. Those who wait for too long on the way home drive, as nobody needs a space there.</summary>
    [Fact]
    public void OneBus_IsNotEnough_RidersGiveUpAndDrive()
    {
        var w = Corridor(buses: 1);
        var p = w.People;
        var riding = new HashSet<int>();
        var drove = 0;
        for (var i = 0; i < Day * 3; i++)
        {
            w.Step();
            if (i % 50 != 0) continue;
            Assert.True(w.MaxBusLoad <= BusNetwork.Capacity);
            foreach (var b in w.Buildings)
                if (b is { Kind: BuildingKind.Zoned, Zone: not ZoneType.Residential }) w.FillSpaces(b);
            for (var r = 0; r < p.Capacity; r++)
                if (!p.Alive[r] || p.State[r] != ResidentState.ToHome) riding.Remove(r);
                else if (p.Ride[r] == ShopMode.Bus) riding.Add(r);
                else if (p.Ride[r] == ShopMode.Car && riding.Remove(r)) drove++;
        }
        Assert.True(w.BusRidersGaveUp > 0, "one bus kept up with the whole town");
        Assert.True(drove > 0, "nobody who gave up drove");
    }

    [Fact]
    public void RemovingRoad_UnderStop_DropsStopAndThenLine()
    {
        var w = Corridor();
        Run(w, Day + 20000);
        w.Bulldoze(new(94, Y), new(94, Y));
        Assert.Equal(3, w.Buses.Stops.Count);
        Assert.Equal(new[] { 34, 44, 84, 44 }, w.Buses.Lines[0].Route.Select(c => c % Grid.Size).ToArray());
        Run(w, 3000);
        Assert.True(w.ToggleBusStop(new(84, Y)));
        Assert.True(w.ToggleBusStop(new(44, Y)));
        Assert.Empty(w.Buses.Lines);
        Run(w, 6000);
        Assert.Equal(0, w.BusesOut);
        Assert.Equal(0, w.BusTripsInProgress);
        Assert.True(Travelling(w) <= w.PeopleInCars + w.WaitingForCompany + w.Traffic.Count + w.Traffic.PendingCount);
    }

    [Fact]
    public void FewerBuses_LeaveOnceTheyAreEmpty_WithoutLosingRiders()
    {
        var w = Corridor(buses: 10);
        var id = w.Buses.Lines[0].Id;
        Run(w, 2000);
        Assert.Equal(10, w.BusesOut);
        Run(w, Day + 10000); // morning commute of day 2
        w.SetLineBuses(id, 1);
        Run(w, 4000);
        Assert.Equal(1, w.BusesOut);
        Assert.True(Travelling(w) <= w.PeopleInCars + w.WaitingForCompany + w.Traffic.Count + w.Traffic.PendingCount + w.BusTripsInProgress);
        w.DeleteBusLine(id);
        Run(w, 4000);
        Assert.Equal(0, w.BusesOut);
        Assert.Equal(0, w.BusTripsInProgress);
        Assert.True(Travelling(w) <= w.PeopleInCars + w.WaitingForCompany + w.Traffic.Count + w.Traffic.PendingCount);
    }

    [Fact]
    public void BusLane_KeepsCarsOut_AndBusesIn()
    {
        var w = SimWorld.CreateEmpty(3);
        w.Budget.Money = 100_000;
        w.PlaceRoad(new(10, 10), new(40, 10), 4);
        var before = w.Budget.Money;
        Assert.True(w.PaintBusLane(new(10, 10), new(40, 10), true));
        Assert.Equal(before - 31 * BusNetwork.LaneCostPerCell, w.Budget.Money);
        w.Traffic.OnArrive = (_, _, _) => { };
        double now = 0;
        var views = new List<VehicleView>();
        for (var i = 0; i < 600; i++)
        {
            if (i % 5 == 0) w.Traffic.Spawn(Grid.Index(10, 10), Grid.Index(40, 10), i, SimWorld.KindCar, now);
            if (i % 100 == 0) w.Traffic.Spawn(Grid.Index(10, 10), Grid.Index(40, 10), 100_000 + i, SimWorld.KindBus, now);
            now += SimClock.PhysicsPerTick;
            w.Traffic.Step(now, (float)SimClock.PhysicsPerTick);
            w.Traffic.Snapshot(views);
            foreach (var v in views)
            {
                var lateral = v.Z - 10.5f * Grid.CellMeters;
                Assert.Equal(v.Kind == SimWorld.KindBus ? 5.25f : 1.75f, lateral, 0.01f);
            }
        }
        Assert.Contains(views, v => v.Kind == SimWorld.KindBus);
        Assert.Contains(views, v => v.Kind == SimWorld.KindCar);
    }

    [Fact]
    public void Save_RoundTripsBusNetwork()
    {
        var w = Corridor(buses: 4);
        w.PaintBusLane(new(30, Y), new(98, Y), true);
        Run(w, Day + 20000); // mid-commute, riders on board
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        var l = SaveGame.Load(ms);
        Assert.Equal(w.Buses.Stops.Keys.Order(), l.Buses.Stops.Keys.Order());
        var (a, b) = (w.Buses.Lines.Single(), l.Buses.Lines.Single());
        Assert.Equal(a.Stops, b.Stops);
        Assert.Equal((a.Loop, a.Buses, a.Color), (b.Loop, b.Buses, b.Color));
        Assert.Equal(w.Roads.BusLane, l.Roads.BusLane);
        Assert.Equal(0, l.BusTripsInProgress);
        Run(l, Day * 2);
        Assert.Equal(4, l.BusesOut);
        Assert.True(l.Buses.RidersYesterday > 0);
    }

    [Fact]
    public void OldSave_WithoutBusFields_Loads()
    {
        var w = Corridor();
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        var json = System.Text.Encoding.UTF8.GetString(ms.ToArray());
        json = System.Text.RegularExpressions.Regex.Replace(json, ",\"BusStops\".*\\}$", "}");
        Assert.DoesNotContain("Bus", json);
        var l = SaveGame.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
        Assert.Empty(l.Buses.Stops);
        Assert.Empty(l.Buses.Lines);
        Run(l, 5000);
    }
}
