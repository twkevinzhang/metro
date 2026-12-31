namespace OpenCity.Sim.Tests.City;

/// <summary>Coach terminals in a whole city.</summary>
public class CoachTests
{
    private const int Day = 72000, East = Grid.Size - 1;
    private static readonly int Y = Grid.Size / 2;
    private static readonly Int2 ByTheWorks = new(88, Y + 1), ByTheHomes = new(44, Y + 1);

    /// <summary>Workplaces and next to nobody living there, so that staff come from outside.</summary>
    private static SimWorld Works(bool ownGate, Int2? terminal)
    {
        var w = SimWorld.CreateNew(11);
        Array.Clear(w.Water);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(100, Y), 4);
        if (ownGate) w.OpenEdgeForTests(new(101, Y), new(East, Y), 4);
        w.PlaceUtility(new(60, Y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(62, Y + 1), BuildingKind.WaterPump);
        w.PlaceUtility(new(64, Y + 1), BuildingKind.SewagePlant);
        if (terminal is { } at) Assert.True(w.PlaceUtility(at, BuildingKind.CoachTerminal));
        w.PaintZone(new(30, Y - 2), new(40, Y - 1), ZoneType.Residential);
        w.PaintZone(new(80, Y - 2), new(98, Y - 1), ZoneType.Industrial);
        w.PaintZone(new(80, Y + 1), new(98, Y + 2), ZoneType.Commercial);
        return w;
    }

    private static int TerminalOf(SimWorld w) => w.Buildings.First(b => b is { Kind: BuildingKind.CoachTerminal })!.Id;

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void CoachesBringStaffFromOutside(bool ownGate, bool leaping)
    {
        var w = Works(ownGate, ByTheWorks);
        var id = TerminalOf(w);
        Assert.True(w.SetCoaches(id, 12));
        if (ownGate) Assert.Contains(Grid.Index(East, Y), w.Buses.CoachesOf(id)!.Stops);
        if (leaping) w.BeginLeap();
        var seen = false;
        var views = new List<VehicleView>();
        for (var i = 0; i < Day * 5; i++)
        {
            w.Step();
            if (leaping || i % 100 != 0 || seen) continue;
            w.SnapshotVehicles(views);
            seen = views.Exists(v => v.Kind == SimWorld.KindBus && v.Tag == BusNetwork.CoachColor && (v.X < 0 || v.Z < 0 || v.X > Grid.Size * Grid.CellMeters || v.Z > Grid.Size * Grid.CellMeters));
        }
        var report = w.CoachesOf(id)!.Value;
        Assert.True(w.ExternalWorkers > 0);
        Assert.True(report.RidersYesterday > 0, $"staff from outside {w.ExternalWorkers}, gave up {w.BusRidersGaveUp}");
        Assert.Equal(report.RidersYesterday * BusNetwork.Fare - 12 * BusNetwork.BusUpkeep - Specs.CoachTerminalUpkeep, report.Balance);
        Assert.Equal((12, CoachTrouble.None), (report.Coaches, report.Trouble));
        Assert.True(leaping || seen);
        Assert.Empty(w.Buses.Lines);
        Assert.True(w.ExternalWorkers <= w.OutsiderLimit);
        Assert.Equal(ResidentLife.OutsiderLimit(w.Jobs, wideOpen: false), w.OutsiderLimit);
    }

    [Fact]
    public void TheStopAtTheDoorGoesWithTheTerminal_AndNotBefore()
    {
        var w = Works(false, ByTheWorks);
        var b = w.Buildings[TerminalOf(w)]!;
        var door = Grid.FromIndex(b.AccessCell);
        Assert.True(w.Buses.Stops.ContainsKey(b.AccessCell));
        Assert.Equal(Obstacle.TerminalStop, w.WhyBusStopStays(door));
        Assert.False(w.ToggleBusStop(door));
        w.Bulldoze(door, door, new Scope(Buses: true));
        Assert.True(w.Buses.Stops.ContainsKey(b.AccessCell));
        w.Bulldoze(b.Cell, b.Cell);
        Assert.Empty(w.Buses.Stops);
        Assert.Empty(w.Buses.Coaches);
    }

    [Fact]
    public void ALineOfTheCityCallsAtTheDoor_ButNeverAtTheWayOut()
    {
        var w = Works(true, ByTheWorks);
        var door = Grid.FromIndex(w.Buildings[TerminalOf(w)]!.AccessCell);
        Int2 stop = new(70, Y), gate = new(East, Y);
        Assert.True(w.ToggleBusStop(stop));
        Assert.True(w.CreateBusLine([stop, door], false));
        Assert.False(w.CreateBusLine([door, gate], false));
        Assert.NotEqual(Obstacle.None, w.QuoteLinkStop(gate, w.Buses.Lines[0].Id, null).Why);
        Assert.False(w.LinkStop(gate, w.Buses.Lines[0].Id));
        Assert.Single(w.Buses.Lines);
    }

    [Fact]
    public void NoTerminalWhereNoStopCanStand()
    {
        var w = Works(false, null);
        Assert.Equal(Obstacle.NoStreet, w.WhyNoLot(new(70, Y + 20), BuildingKind.CoachTerminal));
        Assert.False(w.PlaceUtility(new(70, Y + 20), BuildingKind.CoachTerminal));
        Assert.Equal(Obstacle.None, w.WhyNoLot(ByTheHomes, BuildingKind.CoachTerminal));
    }

    [Fact]
    public void MovingIt_TakesTheStopAndTheCoachesAlong()
    {
        var w = Works(false, ByTheWorks);
        var id = TerminalOf(w);
        w.SetCoaches(id, 7);
        var had = w.Buildings[id]!.AccessCell;
        Assert.True(w.MoveBuilding(id, ByTheHomes));
        var now = w.Buildings[id]!.AccessCell;
        Assert.NotEqual(had, now);
        Assert.False(w.Buses.Stops.ContainsKey(had));
        Assert.Equal(now, w.Buses.CoachesOf(id)!.Stops[0]);
        Assert.Equal((7, CoachTrouble.None), (w.CoachesOf(id)!.Value.Coaches, w.CoachesOf(id)!.Value.Trouble));
    }

    [Fact]
    public void ItOutlastsASave_AndStopsWhenItsRoadGoes()
    {
        var w = Works(true, ByTheWorks);
        var id = TerminalOf(w);
        w.SetCoaches(id, 9);
        for (var i = 0; i < 2000; i++) w.Step();
        using var stream = new MemoryStream();
        SaveGame.Save(w, stream);
        stream.Position = 0;
        var copy = SaveGame.Load(stream);
        Assert.Equal(w.Buses.CoachesOf(id)!.Stops, copy.Buses.CoachesOf(id)!.Stops);
        Assert.Equal(9, copy.CoachesOf(id)!.Value.Coaches);
        var door = Grid.FromIndex(copy.Buildings[id]!.AccessCell);
        copy.Bulldoze(new(door.X - 6, Y), new(door.X - 6, Y), new Scope(Roads: true));
        copy.Bulldoze(new(door.X + 6, Y), new(door.X + 6, Y), new Scope(Roads: true));
        Assert.Equal(CoachTrouble.NoWayOut, copy.CoachesOf(id)!.Value.Trouble);
    }
}
