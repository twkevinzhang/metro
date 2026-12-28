namespace OpenCity.Sim.Tests.City;

/// <summary>Hand-placed buildings can be picked up and put down elsewhere for a fifth of their price; a station costs its full works again.</summary>
public class MoveTests
{
    private const int Y = 80;

    private static SimWorld Town()
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(SimWorld.HighwayX + 1, Y), new(70, Y), 4);
        return w;
    }

    private static Building Place(SimWorld w, Int2 at, BuildingKind kind)
    {
        Assert.True(w.PlaceUtility(at, kind));
        return w.BuildingOn(at)!;
    }

    [Fact]
    public void Move_CostsAFifth_AndKeepsTheBuilding()
    {
        var w = Town();
        var school = Place(w, new(40, Y + 1), BuildingKind.ElementarySchool);
        var park = Place(w, new(50, Y + 1), BuildingKind.AmusementPark);
        park.VisitorsYesterday = 321;
        var to = new Int2(45, Y - school.Size);
        var money = w.Budget.Money;
        Assert.Equal(Specs.ElementaryCost / 5, w.QuoteMove(school.Id, to));
        Assert.True(w.MoveBuilding(school.Id, to));
        Assert.Equal(money - Specs.ElementaryCost / 5, w.Budget.Money);
        Assert.Same(school, w.BuildingOn(to));
        Assert.Null(w.BuildingOn(new Int2(40, Y + 1)));
        w.LightUp();
        Assert.True(w.ElementaryNear(to));
        Assert.True(w.MoveBuilding(park.Id, new(50, Y + 4)));
        Assert.Equal(321, w.Buildings[park.Id]!.VisitorsYesterday);
    }

    [Fact]
    public void Move_MayOverlapItsOwnLot_AndClearsZonedLand()
    {
        var w = Town();
        var park = Place(w, new(40, Y + 1), BuildingKind.LargePark);
        var to = park.Cell + new Int2(1, 0);
        w.PaintZone(to + new Int2(park.Size - 1, 0), to + new Int2(park.Size - 1, 0), ZoneType.Residential, true);
        Assert.True(w.MoveBuilding(park.Id, to));
        for (var dy = 0; dy < park.Size; dy++)
        for (var dx = 0; dx < park.Size; dx++)
        {
            var c = to + new Int2(dx, dy);
            Assert.Same(park, w.BuildingOn(c));
            Assert.Equal(ZoneType.None, w.Zones[Grid.Index(c)]);
        }
        Assert.Null(w.BuildingOn(new Int2(40, Y + 1)));
    }

    [Fact]
    public void Move_IsRefused_WhereItCannotStand_AndWithoutMoney()
    {
        var w = Town();
        var plant = Place(w, new(40, Y + 1), BuildingKind.PowerPlant);
        var pump = Place(w, new(44, Y + 1), BuildingKind.WaterPump);
        var money = w.Budget.Money;
        Assert.False(w.MoveBuilding(plant.Id, new(45, Y)));        // road
        Assert.False(w.MoveBuilding(plant.Id, pump.Cell));          // another placed building
        Assert.False(w.MoveBuilding(plant.Id, plant.Cell));         // nowhere new
        Assert.False(w.MoveBuilding(plant.Id, new(-1, 3)));
        Assert.False(w.MoveBuilding(9999, new(50, Y + 1)));
        var water = Array.IndexOf(w.Water, true);
        Assert.False(w.MoveBuilding(plant.Id, Grid.FromIndex(water)));
        Assert.Equal(money, w.Budget.Money);
        w.Budget.Money = 10;
        Assert.False(w.MoveBuilding(plant.Id, new(50, Y + 1)));
        Assert.Equal((new Int2(40, Y + 1), 10), (plant.Cell, (int)w.Budget.Money));
    }

    [Fact]
    public void ZonedBuildings_CannotBeMoved()
    {
        var w = Town();
        Place(w, new(60, Y + 1), BuildingKind.PowerPlant);
        Place(w, new(62, Y + 1), BuildingKind.WaterPump);
        w.PaintZone(new(30, Y - 1), new(40, Y - 1), ZoneType.Residential);
        w.Prebuild(100);
        var home = w.Buildings.First(b => b is { Kind: BuildingKind.Zoned })!;
        Assert.False(w.CanMove(home.Id, new(50, Y - 1)));
    }

    [Fact]
    public void MovedDump_CallsItsLorriesBack()
    {
        var w = DemoCity.Create(3);
        w.Prebuild(300);
        var dump = -1;
        for (var i = 0; i < 72000 && dump < 0; i++)
        {
            w.Step();
            if (w.GarbageTrucksOut > 0) dump = w.Buildings.First(b => b is { Kind: BuildingKind.GarbageDump })!.Id;
        }
        w.Budget.Money = 1_000_000;
        foreach (var d in w.Buildings.Where(b => b is { Kind: BuildingKind.GarbageDump }).ToList())
        {
            Int2 spot = default;
            for (var i = 0; i < Grid.CellCount; i++) if (w.CanMove(d!.Id, Grid.FromIndex(i))) { spot = Grid.FromIndex(i); break; }
            Assert.True(w.MoveBuilding(d!.Id, spot));
        }
        Assert.Equal(0, w.GarbageTrucksOut);
        for (var i = 0; i < 6000; i++) w.Step();
    }

    [Fact]
    public void MovedStation_PaysForStationAndTunnels_AndKeepsItsLines()
    {
        var w = Town();
        Int2 a = new(30, Y + 1), b = new(45, Y + 1), c = new(60, Y + 1), to = new(45, Y + 6);
        w.StreetBy(to);
        foreach (var s in new[] { a, b, c }) Assert.True(w.PlaceStation(s));
        Assert.True(w.CreateMetroLine([a, b, c], false));
        var id = w.BuildingOn(b)!.Id;
        var expected = MetroNetwork.StationCost + (long)(to.ManhattanTo(a) + to.ManhattanTo(c)) * MetroNetwork.LineCostPerCell;
        Assert.Equal(expected, w.QuoteMove(id, to));
        Assert.Equal((to.ManhattanTo(a) + to.ManhattanTo(c) - 30) * MetroNetwork.TunnelUpkeepPerCell, w.QuoteMoveDaily(id, to));
        var money = w.Budget.Money;
        Assert.True(w.MoveBuilding(id, to));
        Assert.Equal(money - expected, w.Budget.Money);
        var line = Assert.Single(w.Metro.Lines);
        Assert.Equal([w.BuildingOn(a)!.Id, id, w.BuildingOn(c)!.Id], line.Stations);
        Assert.Equal(to.ManhattanTo(a) + to.ManhattanTo(c), w.Metro.TunnelCells);
        Assert.Equal(line.Trains, w.TrainsOut);
        for (var i = 0; i < 6000; i++) w.Step();
    }

    [Fact]
    public void MovedStation_CanBePaidWithABond()
    {
        var w = Town();
        Assert.True(w.PlaceStation(new(30, Y + 1)));
        w.Budget.Money = 0;
        w.Budget.LastIncome = 100_000;
        var id = w.BuildingOn(new Int2(30, Y + 1))!.Id;
        Assert.False(w.MoveBuilding(id, new(34, Y + 1)));
        Assert.True(w.MoveBuilding(id, new(34, Y + 1), bond: true));
        Assert.Equal((0, 1), ((int)w.Budget.Money, w.Budget.Bonds.Count));
    }

    [Fact]
    public void PeopleOnThePlatform_DriveOn_WhenTheirStationMoves()
    {
        // people take the nearest work there is, so all the homes stand round one station and all the work round the other, 50 cells away
        var w = MallTown.Create(homes: 0, factories: 0, metro: true);
        for (var i = 0; i < 20; i++)
        {
            var y = i % 2 == 0 ? MallTown.Y - 1 : MallTown.Y + 1;
            MallTown.Grow(w, new(32 + i / 2, y), ZoneType.Residential, 2);
            MallTown.Grow(w, new(80 + i / 2, y), ZoneType.Industrial, 2);
        }
        // the street by the stations meets the main road, or nobody could drive on from there
        w.PlaceRoad(new(31, MallTown.Y), new(31, MallTown.Y - 3), 2);
        w.PlaceRoad(new(31, MallTown.Y - 3), new(36, MallTown.Y - 3), 2);
        w.Prebuild(40);
        var busiest = -1;
        for (var i = 0; i < MallTown.Day && busiest < 0; i++)
        {
            w.Step();
            busiest = w.Buildings.FirstOrDefault(b => b is { Kind: BuildingKind.MetroStation } && w.Metro.Waiting(b.Id) >= 5)?.Id ?? -1;
        }
        Assert.True(busiest >= 0, "nobody took the metro");
        w.Budget.Money = 10_000_000;
        int driving = w.PeopleInCars + w.WaitingForCompany, waiting = w.Metro.Waiting(busiest);
        var platform = w.Metro.Platforms[busiest].Select(r => r.Token).ToHashSet();
        Int2 from = w.Buildings[busiest]!.Cell, to = default;
        for (var i = 0; i < Grid.CellCount; i++)
            if (w.CanMove(busiest, Grid.FromIndex(i)) && Grid.FromIndex(i).ManhattanTo(from) is > 3 and < 9) { to = Grid.FromIndex(i); break; }
        Assert.True(w.MoveBuilding(busiest, to));
        // whoever rode a train that stood there waits for the next one, the platform has gone
        if (w.Metro.Platforms.TryGetValue(busiest, out var now)) Assert.DoesNotContain(now, r => platform.Contains(r.Token));
        var after = w.PeopleInCars + w.WaitingForCompany;
        Assert.True(after >= driving + waiting, $"{after} after, {driving}+{waiting} before");
        // nobody is lost: all of them go by car now, and get to work
        var stillOut = platform.Select(t => (Token: t, Slot: Assert.IsType<int>(w.People.TryResolve(t, out var r) ? r : null))).ToList();
        Assert.All(stillOut, p => Assert.Equal((ResidentState.ToWork, ShopMode.Car), (w.People.State[p.Slot], w.People.Ride[p.Slot])));
        for (var i = 0; i < 6000 && stillOut.Count > 0; i++)
        {
            w.Step();
            stillOut.RemoveAll(p => w.People.TryResolve(p.Token, out _) && (w.People.State[p.Slot], w.People.WorkRide[p.Slot]) == (ResidentState.Work, ShopMode.Car));
        }
        Assert.Empty(stillOut);
    }
}
