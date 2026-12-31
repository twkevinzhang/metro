namespace OpenCity.Sim.Tests.City;

/// <summary>Highways lead outside, and no other road: people, jobs and goods come and go through their ends.</summary>
public class GateTests
{
    private const int Y = 80, East = Grid.Size - 1, Minute = SimClock.TicksPerGameMinute;

    private static SimWorld Empty()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 50_000_000;
        return w;
    }

    private static int At(int x, int y) => Grid.Index(x, y);

    private static void Run(SimWorld w, int ticks)
    {
        for (var i = 0; i < ticks; i++) w.Step();
    }

    [Fact]
    public void NoStreet_AndNoElevatedRoad_ReachesTheEdge()
    {
        var w = SimWorld.CreateNew(3);
        w.Budget.Money = 50_000_000;
        Assert.Equal([w.OutsideCell, w.OutsideCell2], w.Gates);
        Assert.Equal(Obstacle.OnlyHighway, w.WhyNoRoad(new(SimWorld.StreetEndX, Y), new(East, Y), 4));
        Assert.False(w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(East, Y), 4));
        Assert.True(w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(East - 1, Y), 4));
        Assert.False(w.PlaceRoad(new(20, 0), new(40, 0), 2));
        Assert.Equal(Obstacle.OnlyHighway, w.WhyNoDeck(new(120, 40), new(East, 40), 4));
        Assert.False(w.PlaceDeck(new(120, 40), new(East, 40), 4));
        Assert.Equal([w.OutsideCell, w.OutsideCell2], w.Gates);
    }

    /// <summary>A save from when any street could lead outside keeps the street, and nobody drives out by it.</summary>
    [Fact]
    public void AnOldStreetToTheEdge_LeadsNowhere()
    {
        var w = SimWorld.CreateNew(3);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(East - 1, Y), 4);
        var save = SaveGame.Capture(w);
        save.Lanes[At(East, Y)] = 4;
        w = SimWorld.Restore(save);
        Assert.True(w.Roads.IsRoad(new Int2(East, Y)));
        Assert.Equal([w.OutsideCell, w.OutsideCell2], w.Gates);
        Assert.Contains(w.GateFor(At(East - 1, Y), 0, inbound: false), new[] { w.OutsideCell, w.OutsideCell2 });
        // it can be widened and torn down like any other
        Assert.Equal(Obstacle.None, w.WhyNoRoad(new(East - 5, Y), new(East, Y), 6));
        Assert.True(w.Bulldoze(new(East, Y), new(East, Y)));
        Assert.False(w.Roads.IsRoad(new Int2(East, Y)));
    }

    [Fact]
    public void TheHighwayHasNoLimit()
    {
        var w = SimWorld.CreateNew(3);
        for (var i = 0; i < 60; i++) w.EnterCity(w.OutsideCell, At(SimWorld.StreetEndX, Y), -1, SimWorld.KindCommuter);
        Run(w, (int)(SimWorld.ApproachSeconds / SimClock.PhysicsPerTick) + 1);
        Assert.True(w.Traffic.Count + w.Traffic.PendingCount >= 60);
    }

    /// <summary>Factories in the far east on a road of their own that never meets the highway.</summary>
    private static SimWorld EasternWorks()
    {
        var w = SimWorld.CreateNew(3);
        w.Budget.Money = 50_000_000;
        const int y = 30;
        w.OpenEdgeForTests(new(110, y), new(East, y), 4);
        w.PlaceUtility(new(112, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(114, y + 1), BuildingKind.WaterPump);
        w.PlaceUtility(new(116, y + 1), BuildingKind.SewagePlant);
        w.PlaceUtility(new(118, y + 1), BuildingKind.GarbageDump);
        w.PaintZone(new(122, y - 1), new(150, y - 1), ZoneType.Industrial);
        return w;
    }

    [Fact]
    public void Outsiders_WorkWhereverAGateLeads_AndGoHomeThroughIt()
    {
        var w = EasternWorks();
        Run(w, 72000);
        Assert.True(w.ExternalWorkers > 30, $"outsiders={w.ExternalWorkers}");
        var gate = At(East, 30);
        bool came = false, went = false;
        var flows = new List<(int origin, int dest)>();
        for (var i = 0; i < 72000; i++)
        {
            w.Step();
            w.Traffic.FlowsThrough(gate, flows);
            came |= flows.Any(f => f.origin == gate);
            went |= flows.Any(f => f.dest == gate);
        }
        Assert.True(came && went, $"came={came} went={went}");
        Assert.Contains(w.Buildings, b => b is { Zone: ZoneType.Industrial } && b.Attendance > 0.5f);
    }

    [Fact]
    public void Outsiders_MoveOnlyIntoHomes_FromWhichTheyCanReachTheirJob()
    {
        var w = EasternWorks();
        Run(w, 72000);
        var staff = w.ExternalWorkers;
        Assert.True(staff > 30, $"outsiders={staff}");
        // a village on the highway, which no road joins to the works
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(40, Y), 4);
        w.PlaceUtility(new(20, Y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(22, Y + 1), BuildingKind.WaterPump);
        w.PlaceUtility(new(24, Y + 1), BuildingKind.SewagePlant);
        w.PlaceUtility(new(26, Y + 1), BuildingKind.GarbageDump);
        w.PaintZone(new(20, Y - 1), new(40, Y - 1), ZoneType.Residential);
        Run(w, 72000);
        Assert.True(w.Population > 30, $"pop={w.Population}");
        var p = w.People;
        var cutOff = Enumerable.Range(0, p.Capacity).Count(r => p.Alive[r] && p.Home[r] >= 0 && p.Job[r] >= 0
            && w.ComponentOf(w.Buildings[p.Home[r]]!.AccessCell) != w.ComponentOf(w.Buildings[p.Job[r]]!.AccessCell));
        Assert.Equal(0, cutOff);
        Assert.True(w.ExternalWorkers >= staff, $"{w.ExternalWorkers} of {staff}");
    }

    [Fact]
    public void Outsiders_FillOnlyTheirShareOfTheJobs()
    {
        var w = EasternWorks();
        w.PaintZone(new(122, 31), new(150, 31), ZoneType.Industrial);
        w.PlaceRoad(new(122, 34), new(150, 34), 2);
        w.PlaceRoad(new(122, 30), new(122, 34), 2);
        w.PaintZone(new(123, 33), new(150, 33), ZoneType.Industrial);
        w.PaintZone(new(123, 35), new(150, 35), ZoneType.Industrial);
        Assert.Equal(200, w.OutsiderLimit);
        for (var i = 0; i < 72000 * 4; i++)
        {
            w.Step();
            if (i % 3000 == 0) Assert.True(w.ExternalWorkers <= w.OutsiderLimit, $"{w.ExternalWorkers} of {w.OutsiderLimit}");
        }
        Assert.True(w.Jobs > 500, $"jobs={w.Jobs}");
        Assert.Equal(w.Jobs / 2, w.OutsiderLimit);
        Assert.True(w.ExternalWorkers > w.OutsiderLimit * 0.8f, $"{w.ExternalWorkers} of {w.OutsiderLimit}");
    }

    [Fact]
    public void JobsFilledFromOutside_StillCallForHomes()
    {
        var w = EasternWorks();
        Run(w, 72000);
        var outsiders = w.ExternalWorkers;
        Assert.True(outsiders > 30);
        var empty = SimWorld.Restore(SaveGame.Capture(w));
        foreach (var world in new[] { w, empty })
        {
            var p = world.People;
            if (world == empty)
                for (var r = 0; r < p.Capacity; r++)
                    if (p.Alive[r] && p.Home[r] == Residents.Outside) { world.Buildings[p.Job[r]]!.Occupants--; p.Remove(r); }
            // enough people out of work to bring the demand off its ceiling
            var home = world.Buildings.First(b => b is { Zone: ZoneType.Industrial })!.Id;
            for (var n = (world.Jobs + 200) * 0.9; n > 0; n--) p.Add(home, Residents.None, 400, 1000, true);
            do world.Step(); while (world.Clock.Tick % 300 != 0);
        }
        Assert.Equal((outsiders, 0), (w.ExternalWorkers, empty.ExternalWorkers));
        Assert.InRange(empty.DemandR, 0.01f, 0.9f);
        Assert.True(w.DemandR >= empty.DemandR, $"{w.DemandR} < {empty.DemandR}");
    }

    [Fact]
    public void CarsAreSeen_OnTheRoadBeyondTheEdge_BothWays()
    {
        var w = Empty();
        w.OpenEdgeForTests(new(100, Y), new(East, Y), 2);
        var views = new List<VehicleView>();
        w.EnterCity(At(East, Y), At(110, Y), -1, SimWorld.KindCar);
        Run(w, 20);
        w.SnapshotVehicles(views);
        var car = Assert.Single(views);
        Assert.True(car.X > (Grid.Size + 5) * Grid.CellMeters && Math.Abs(car.Heading) > 3, $"x={car.X} heading={car.Heading}");
        Run(w, 72000 / 4);
        w.Traffic.Spawn(At(150, Y), At(East, Y), -1, SimWorld.KindCar, w.Clock.PhysicsSeconds);
        var far = 0f;
        for (var i = 0; i < 1000; i++)
        {
            w.Step();
            w.SnapshotVehicles(views);
            if (views.Count > 0) far = Math.Max(far, views[0].X);
        }
        Assert.True(far > (Grid.Size + 30) * Grid.CellMeters, $"far={far}");
        Assert.Empty(views);
    }

    [Fact]
    public void Gates_AreFoundAgain_AfterLoading()
    {
        var w = EasternWorks();
        var s = new MemoryStream();
        SaveGame.Save(w, s);
        s.Position = 0;
        Assert.Equal(w.Gates, SaveGame.Load(s).Gates);
    }
}
