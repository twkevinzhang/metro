namespace OpenCity.Sim.Tests.Transit;

/// <summary>Metro lines that leave the map: people from outside ride them in and out.</summary>
public class PortalTests
{
    private const int East = Grid.Size - 1, Day = 1440 * SimClock.TicksPerGameMinute, Hour = 60 * SimClock.TicksPerGameMinute;
    private static readonly Int2 Edge = new(East, 31), A = new(130, 31), B = new(112, 31);
    private const int NewTrains = MetroNetwork.DefaultTrains * MetroNetwork.TrainCost;

    private static SimWorld World(params Int2[] stations)
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 50_000_000;
        w.StreetBy(stations);
        foreach (var s in stations) Assert.True(w.PlaceStation(s));
        return w;
    }

    private static void Run(SimWorld w, int ticks)
    {
        for (var i = 0; i < ticks; i++) w.Step();
    }

    /// <summary>Runs to the next time the clock shows this hour.</summary>
    private static void Until(SimWorld w, int hour)
    {
        do w.Step(); while (w.Clock.MinuteOfDay != hour * 60);
    }

    private static Building St(SimWorld w, Int2 c) => w.BuildingOn(c)!;

    [Fact]
    public void TheQuote_CoversPortalTunnelsAndTrains()
    {
        var w = World(B, A);
        var tunnel = B.ManhattanTo(A) + A.ManhattanTo(Edge);
        var quote = w.QuoteMetroLine([B, A, Edge], false);
        Assert.Equal(MetroNetwork.PortalCost + tunnel * MetroNetwork.LineCostPerCell + NewTrains, quote);
        Assert.Equal(MetroNetwork.StationUpkeep + tunnel * MetroNetwork.TunnelUpkeepPerCell + MetroNetwork.DefaultTrains * MetroNetwork.TrainUpkeep, w.QuoteMetroLineDaily([B, A, Edge], false));
        var before = w.Budget.Money;
        Assert.True(w.CreateMetroLine([B, A, Edge], false));
        Assert.Equal(before - quote, w.Budget.Money);
        Assert.Equal(BuildingKind.MetroPortal, St(w, Edge).Kind);
        Assert.Equal(1, w.OutsideLines);
        // a second line shares it, and the tunnel to it
        Int2 c = new(140, 60);
        Assert.True(w.StreetBy(c).PlaceStation(c));
        Assert.Equal(A.ManhattanTo(c) * MetroNetwork.LineCostPerCell + NewTrains, w.QuoteMetroLine([Edge, A, c], false));
        Assert.True(w.CreateMetroLine([Edge, A, c], false));
        Assert.Equal(2, w.OutsideLines);
        Assert.Single(w.Buildings, b => b is { Kind: BuildingKind.MetroPortal });
    }

    [Fact]
    public void Portals_StandOnlyAtTheEndOfALineThatServesTheCity()
    {
        var w = World(A, B);
        Assert.True(w.CanPlacePortal(Edge));
        Assert.False(w.CanPlacePortal(new(East - 1, 31)));
        Int2[][] bad = [[A, Edge, B], [Edge, new(East, 60)], [Edge, new(0, 60)], [A, new(East - 1, 31)]];
        foreach (var stops in bad)
        {
            Assert.Equal(0, w.QuoteMetroLine(stops, false));
            Assert.False(w.CreateMetroLine(stops, false));
        }
        Assert.Equal(0, w.QuoteMetroLine([Edge, A, B], true));
        Assert.False(w.CreateMetroLine([Edge, A, B], true));
        Assert.False(w.CreateMetroLine([Edge, A, B, Edge], false));
        w.PlaceRoad(new(East, 70), new(140, 70), 2);
        Assert.False(w.CanPlacePortal(new(East, 70)));
        Assert.DoesNotContain(w.Buildings, b => b is { Kind: BuildingKind.MetroPortal });
        w.Budget.Money = 100;
        Assert.False(w.CreateMetroLine([Edge, A], false));
        Assert.Null(w.BuildingOn(Edge));
    }

    [Fact]
    public void APortal_AddsNoLandValue_AndCannotBeMoved()
    {
        var w = World(B);
        Assert.True(w.CreateMetroLine([B, Edge], false));
        Run(w, 600);
        Assert.Equal((0f, MetroNetwork.StationLandBonus), (w.StationBonusAt(new(East - 3, 31)), w.StationBonusAt(new(B.X - 3, 31))));
        Assert.False(w.CanMove(St(w, Edge).Id, new(East, 40)));
        Assert.False(w.MoveBuilding(St(w, Edge).Id, new(East, 40)));
    }

    [Fact]
    public void Trains_LeaveTheMap_AndComeBack()
    {
        var w = World(A);
        Assert.True(w.CreateMetroLine([A, Edge], false));
        var views = new List<MetroTrainView>();
        var far = 0f;
        for (var i = 0; i < Hour * 2; i++)
        {
            w.Step();
            w.SnapshotTrains(views);
            Assert.Equal(MetroNetwork.DefaultTrains, views.Count);
            far = Math.Max(far, views.Max(v => v.X));
        }
        Assert.InRange(far / Grid.CellMeters, East + 8, East + 12);
        var ride = A.ManhattanTo(Edge) * Grid.CellMeters / MetroNetwork.TrainSpeed;
        var line = w.Metro.Lines[0];
        Assert.Equal(2 * (ride + MetroNetwork.DwellSeconds) + MetroNetwork.OffMapCells * Grid.CellMeters / MetroNetwork.TrainSpeed, line.CycleSeconds, 1);
    }

    /// <summary>A street of factories, all standing empty, on a road that leads nowhere: only a metro can bring people in.</summary>
    private static SimWorld Works(bool line = true)
    {
        var w = World(A);
        w.PlaceRoad(new(110, 30), new(150, 30), 4);
        w.PlaceUtility(new(112, 28), BuildingKind.PowerPlant);
        w.PlaceUtility(new(114, 28), BuildingKind.WaterPump);
        w.PlaceUtility(new(116, 28), BuildingKind.SewagePlant);
        w.PlaceUtility(new(118, 28), BuildingKind.GarbageDump);
        w.PaintIndustry(new(122, 29), new(150, 29), IndustryKind.Manufacturing);
        var d = SaveGame.Capture(w);
        var id = d.Buildings.Max(b => b.Id);
        for (var x = 122; x <= 150; x++)
            d.Buildings.Add(new() { Id = ++id, X = x, Y = 29, Size = 1, Kind = (byte)BuildingKind.Zoned, Zone = (byte)ZoneType.Industrial, Level = 2, LandValue = 0.5f });
        w = SimWorld.Restore(d);
        if (line) Assert.True(w.CreateMetroLine([A, Edge], false));
        return w;
    }

    [Fact]
    public void JobsWithoutARoadOutside_AreFilledByMetro_NearItsStationsOnly()
    {
        var none = Works(line: false);
        Run(none, Day);
        Assert.Equal(0, none.ExternalWorkers);

        var w = Works();
        Run(w, Day);
        Assert.Empty(w.Gates);
        Assert.True(w.ExternalWorkers > 20, $"outsiders={w.ExternalWorkers}");
        foreach (var b in w.Buildings.Where(b => b is { Zone: ZoneType.Industrial }))
            if (Grid.FromIndex(b!.AccessCell).ManhattanTo(A) > MetroNetwork.WalkRadiusCells) Assert.Equal(0, b.Occupants);
    }

    [Fact]
    public void Outsiders_RideInByMorning_OutByEvening_AndPay()
    {
        var w = Works();
        Until(w, 0);
        Run(w, 60);
        int In() => w.Metro.Waiting(St(w, Edge).Id) + St(w, Edge).BoardedToday;
        int Out() => w.Metro.Waiting(St(w, A).Id) + St(w, A).BoardedToday;
        Assert.Equal((0, 0), (In(), Out()));
        Until(w, 12);
        var morning = (In(), Out());
        Assert.True(morning.Item1 > 20, $"in={morning}");
        Assert.True(morning.Item2 < morning.Item1 / 4, $"out={morning}");
        Until(w, 23);
        Assert.True(Out() > In() * 0.7f, $"in={In()} out={Out()}");
        Assert.Equal(0, w.MetroRidersGaveUp);
        Until(w, 1);
        Assert.True(w.Metro.Lines[0].IncomeYesterday > 100, $"fares={w.Metro.Lines[0].IncomeYesterday}");
        Assert.Contains(w.Buildings, b => b is { Zone: ZoneType.Industrial, Attendance: > 0.8f });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALine_BringsFortyMoreAStep_AndRaisesTheShare(bool line)
    {
        var w = Works(line: false);
        w.PlaceRoad(new(150, 30), new(150, 0), 2);
        Assert.Single(w.Gates);
        if (line) Assert.True(w.CreateMetroLine([A, Edge], false));
        Run(w, SimWorld.CityStepTicks);
        Assert.True(w.Jobs > 500, $"jobs={w.Jobs}");
        // each step the road brings 40 × the growth pace; a line as many again, short of what the firms still have room for
        var hired = w.Buildings.Sum(b => b is { Zone: ZoneType.Industrial } ? b.Occupants : 0);
        if (line) Assert.InRange(hired, 40 * SimWorld.GrowthPace + 100, 80 * SimWorld.GrowthPace);
        else Assert.Equal(40 * SimWorld.GrowthPace, hired);
        Assert.Equal(Math.Max(200, (int)(w.Jobs * (line ? 0.7f : 0.5f))), w.OutsiderLimit);
    }

    [Theory]
    [InlineData(8, false)]
    [InlineData(8, true)]
    [InlineData(17, false)]
    [InlineData(17, true)]
    public void ClosingTheLineMidTrip_EndsTheTrips(int hour, bool bulldoze)
    {
        var w = Works();
        Until(w, 0);
        Until(w, hour - 1);
        for (var i = 0; i < Hour * 3 && w.MetroTripsInProgress < 5; i++) w.Step();
        Assert.True(w.MetroTripsInProgress >= 5, $"riding={w.MetroTripsInProgress}");
        if (bulldoze) w.Bulldoze(Edge, Edge);
        else w.DeleteMetroLine(w.Metro.Lines[0].Id);
        Assert.Empty(w.Metro.Lines);
        Run(w, Hour);
        Assert.Equal(0, w.MetroTripsInProgress);
        // with no way in they give the jobs up
        Run(w, Day * 5);
        Assert.Equal(0, w.ExternalWorkers);
    }

    [Fact]
    public void LosingTheCityStation_TakesTheLineToo()
    {
        var w = World(A);
        Assert.True(w.CreateMetroLine([new(0, 60), A, Edge], false));
        w.Bulldoze(A, A);
        Assert.Empty(w.Metro.Lines);
        Assert.Equal(0, w.OutsideLines);
    }

    [Fact]
    public void Portals_SurviveSaveAndLoad()
    {
        var w = Works();
        Run(w, Day + Hour * 8);
        var r = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal(1, r.OutsideLines);
        Assert.Equal(w.Metro.Lines[0].Stations, r.Metro.Lines[0].Stations);
        Run(r, Day);
        Assert.True(r.ExternalWorkers > 20, $"outsiders={r.ExternalWorkers}");
    }
}
