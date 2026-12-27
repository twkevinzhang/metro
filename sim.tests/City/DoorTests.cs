namespace OpenCity.Sim.Tests.City;

/// <summary>A building has a door on every side with a street, and whoever comes or goes takes the one that suits them.</summary>
public class DoorTests
{
    private static readonly int Y = MallTown.Y;
    private const int X = 60;

    private static SimWorld Land(bool parking = false)
    {
        var w = SimWorld.CreateNew(7);
        Array.Clear(w.Water);
        if (parking) w.RequireParking(true);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(120, Y), 4);
        return w;
    }

    /// <summary>A block on the main street: streets north and south of it and one in the west, all joined. The street in the east only ends at it.</summary>
    private static SimWorld Block(bool parking = false)
    {
        var w = Land(parking);
        w.PlaceRoad(new(X - 1, Y - 10), new(X - 1, Y), 2);
        w.PlaceRoad(new(X - 1, Y - 10), new(X + 8, Y - 10), 2);
        w.PlaceRoad(new(X + 8, Y - 10), new(X + 8, Y), 2);
        return w;
    }

    private static Dir4[] Sides(Building b) => [.. b.Doors.Select(d => (Dir4)((d.Side + 2) & 3))];

    [Fact]
    public void EverySideWithAStreet_HasADoor_TheFirstOfThemTheMainOne()
    {
        var w = Land();
        var at = new Int2(X, Y - 5);
        w.PlaceRoad(new(X + 1, Y - 9), new(X + 1, Y), 2);
        var shop = MallTown.Grow(w, at, ZoneType.Commercial, 1);
        Assert.Equal([Dir4.E], Sides(shop));
        w.PlaceRoad(new(X - 1, Y - 9), new(X - 1, Y), 2);
        Assert.Equal([Dir4.W, Dir4.E], Sides(shop));
        w.PlaceRoad(new(X, Y - 4), new(X, Y - 4), 2);
        Assert.Equal([Dir4.W, Dir4.E, Dir4.S], Sides(shop));
        w.PlaceRoad(new(X, Y - 6), new(X, Y - 6), 2);
        Assert.Equal([Dir4.N, Dir4.W, Dir4.E, Dir4.S], Sides(shop));
        Assert.All(shop.Doors, d => Assert.Equal(shop.Id, w.BuildingAt[Grid.Neighbor(d.Cell, d.Side)]));
        Assert.Equal(shop.Doors[0].Cell, shop.AccessCell);

        w.Bulldoze(new(X, Y - 6), new(X, Y - 6));
        Assert.Equal([Dir4.W, Dir4.E, Dir4.S], Sides(shop));
    }

    [Fact]
    public void ALargeBuilding_HasOneDoorToASide_WhereCarsGetIn()
    {
        var w = Land();
        w.PlaceRoad(new(X - 1, Y - 9), new(X - 1, Y), 2);
        // a side street meets the other one at the upper of the two cells
        w.PlaceRoad(new(X - 6, Y - 6), new(X - 1, Y - 6), 2);
        Assert.True(w.PlaceUtility(new(X, Y - 6), BuildingKind.PoliceStation));
        var door = Assert.Single(w.BuildingOn(new(X, Y - 6))!.Doors);
        Assert.Equal((Grid.Index(X - 1, Y - 5), true), (door.Cell, door.Cars));
    }

    [Fact]
    public void AtAJunctionOnly_PeopleGetIn_AndCarsStayOut()
    {
        var w = Land();
        w.PlaceRoad(new(X - 1, Y - 9), new(X - 1, Y), 2);
        w.PlaceRoad(new(X - 6, Y - 5), new(X - 1, Y - 5), 2);
        w.PlaceRoad(new(X + 1, Y - 9), new(X + 1, Y), 2);
        var shop = MallTown.Grow(w, new(X, Y - 5), ZoneType.Commercial, 1);
        Assert.Equal([(Dir4.W, false), (Dir4.E, true)], Sides(shop).Zip(shop.Doors, (s, d) => (s, d.Cars)));
        Assert.Equal([shop.Doors[1]], Doors.ForCars(shop.Doors));
        w.Bulldoze(new(X + 1, Y - 9), new(X + 1, Y - 1));
        Assert.Equal(-1, Assert.Single(Doors.ForCars(shop.Doors)).Side);
    }

    [Fact]
    public void TheHighway_HasNoDoor_ButAStreetOnTheSameSideHas()
    {
        var w = Land();
        for (var y = Y - 9; y < Y; y++)
        {
            w.Roads.Set(Grid.Index(X - 1, y), 4);
            w.Roads.Highway[Grid.Index(X - 1, y)] = true;
        }
        w.Roads.Touch();
        w.PlaceRoad(new(X + 2, Y - 9), new(X + 2, Y), 2);
        Assert.True(w.PlaceUtility(new(X, Y - 6), BuildingKind.PoliceStation));
        var police = w.BuildingOn(new(X, Y - 6))!;
        Assert.Equal([Dir4.E], Sides(police));
        w.Roads.Highway[Grid.Index(X - 1, Y - 5)] = false;
        w.Roads.Touch();
        w.AfterRoadsChanged();
        Assert.Contains(Dir4.W, Sides(police));
        Assert.Equal(Grid.Index(X - 1, Y - 5), police.Doors[Array.IndexOf(Sides(police), Dir4.W)].Cell);
    }

    [Theory]
    [InlineData(BuildingKind.CarPark)]
    [InlineData(BuildingKind.ParkingGarage)]
    public void ACarPark_HasNoDoorWhereCarsCannotTurnIn(BuildingKind kind)
    {
        var w = Block();
        // both cells in the east are junctions
        w.PlaceRoad(new(X + 2, Y - 9), new(X + 2, Y), 2);
        w.PlaceRoad(new(X + 2, Y - 2), new(X + 5, Y - 2), 2);
        w.PlaceRoad(new(X + 2, Y - 1), new(X + 5, Y - 1), 2);
        Assert.True(w.PlaceUtility(new(X, Y - 2), kind));
        var park = w.BuildingOn(new(X, Y - 2))!;
        Assert.Equal([(Dir4.W, true), (Dir4.S, true)], Sides(park).Zip(park.Doors, (s, d) => (s, d.Cars)));
    }

    [Theory]
    [InlineData(DemoSize.Small)]
    public void ASavedCity_HasTheSameDoors_AndFacesTheWayItDid(DemoSize size)
    {
        var w = DemoSave.Load(size);
        using var s = new MemoryStream();
        SaveGame.Save(w, s);
        s.Position = 0;
        var again = SaveGame.Load(s);
        var many = 0;
        foreach (var b in w.Buildings)
        {
            if (b is null) continue;
            Assert.Equal(b.Doors, again.Buildings[b.Id]!.Doors);
            if (b.Doors.Length > 1) many++;
            if (Specs.IsCarPark(b.Kind) || b.Kind == BuildingKind.CoachTerminal) continue;
            Assert.Equal(Doors.SideOf(b.Cell, b.Size, w.AccessFor(b.Cell, b.Size)), b.Doors is [var main, ..] ? main.Side : -1);
        }
        Assert.True(many > 20, $"{many} with several doors");
    }

    // ---- driving ----

    /// <summary>A shop in the upper right corner of the block, with a door to the north and one to the east.</summary>
    private static (SimWorld W, Building Shop, Doorway North, Doorway East) Corner(bool parking = false)
    {
        var w = Block(parking);
        var shop = MallTown.Grow(w, new(X + 7, Y - 9), ZoneType.Commercial, 1);
        Assert.Equal([Dir4.N, Dir4.E], Sides(shop));
        return (w, shop, shop.Doors[0], shop.Doors[1]);
    }

    private static readonly TripOwner Nobody = new(TripPurpose.Freight, 9999);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhoeverDrivesThere_TakesTheDoorOnTheirSide(bool leaping)
    {
        var (w, shop, north, east) = Corner();
        if (leaping) w.BeginLeap();
        int From(int x, int y) => w.AtDoors(new TripRequest(Nobody, VehicleKinds.Truck, Grid.Index(x, y), -1, ToLot: shop.Id)).To;
        Assert.Equal(east.Cell, From(110, Y));
        Assert.Equal(north.Cell, From(X, Y - 10));
        // with a gate for the other end there is only one place to go to or from
        var out_ = w.AtDoors(new TripRequest(Nobody, VehicleKinds.Truck, -1, Grid.Index(110, Y), FromLot: shop.Id));
        Assert.Equal((east.Cell, east.Side, Grid.Index(110, Y), -1), (out_.From, out_.FromSide, out_.To, out_.ToSide));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhereManyWaitToGetOut_TheNextTakesTheOtherDoor(bool leaping)
    {
        var (w, shop, north, east) = Corner();
        if (leaping) w.BeginLeap();
        var trip = new TripRequest(Nobody, VehicleKinds.Truck, -1, Grid.Index(110, Y), FromLot: shop.Id);
        Assert.Equal(east.Cell, w.AtDoors(trip).From);
        for (var i = 0; i < 20; i++)
            w.Traffic.Send(new TripRequest(Nobody with { Id = i }, VehicleKinds.Truck, east.Cell, Grid.Index(110, Y), FromSide: east.Side, FromLot: shop.Id), w.Clock.PhysicsSeconds);
        Assert.Equal(north.Cell, w.AtDoors(trip).From);
    }

    [Fact]
    public void ABusSideGivenOutright_IsLeftAlone()
    {
        var (w, _, _, east) = Corner();
        var trip = new TripRequest(new(TripPurpose.Bus, 1), VehicleKinds.Bus, east.Cell, Grid.Index(110, Y), FromSide: east.Side);
        Assert.Equal((east.Cell, east.Side), (w.AtDoors(trip).From, w.AtDoors(trip).FromSide));
    }

    [Fact]
    public void WhoeverLivesOnEitherOfTwoRoads_CanWorkBetweenThem()
    {
        var w = Land();
        // a street of its own, which nothing joins to the main one
        w.PlaceRoad(new(X, Y - 2), new(X + 20, Y - 2), 2);
        var firm = MallTown.Grow(w, new(X + 10, Y - 1), ZoneType.Industrial, 1);
        Building near = MallTown.Grow(w, new(X + 2, Y + 1), ZoneType.Residential, 1), far = MallTown.Grow(w, new(X + 2, Y - 3), ZoneType.Residential, 1);
        Assert.Equal(2, firm.Doors.Length);
        var (a, b) = (w.NewResident(near.Id, firm.Id), w.NewResident(far.Id, firm.Id));
        foreach (var r in new[] { a, b })
        {
            var o = w.Weigh(new SetsOut(r, w.People.Token(r), w.People.Home[r], firm.Id, VehicleKinds.Car, Commute: true, CarFree: false, RememberedDrive: 0), w.Traffic.Paths, live: true, drove: false);
            Assert.True(o.Drivable, $"{r}: {o}");
        }
    }

    // ---- on foot and parked ----

    [Fact]
    public void ACarParkWithTwoDoors_HasItsSpacesOnce_AndIsLeftByTheNearerDoor()
    {
        var w = Block(parking: true);
        Assert.True(w.PlaceUtility(new(X, Y - 2), BuildingKind.CarPark));
        var park = w.BuildingOn(new(X, Y - 2))!;
        Assert.Equal([Dir4.W, Dir4.S], Sides(park));
        Assert.Equal(Specs.CarParkSpaces, w.ParkingOf(park.Id).Spaces);
        Building onMain = MallTown.Grow(w, new(X + 5, Y - 1), ZoneType.Industrial, 1), inTheWest = MallTown.Grow(w, new(X, Y - 6), ZoneType.Industrial, 1);
        Assert.Equal(Dir4.S, Side(w.NearestDoors(park.Doors, onMain.Doors).From));
        Assert.Equal(Dir4.W, Side(w.NearestDoors(park.Doors, inTheWest.Doors).From));

        static Dir4 Side(Footing f) => (Dir4)((f.Side + 2) & 3);
    }

    [Fact]
    public void AMetroStation_HasAnEntranceOnEverySide_AndPeopleTakeTheNearest()
    {
        var w = Block();
        Assert.True(w.PlaceStation(new(X, Y - 1)));
        var station = w.BuildingOn(new(X, Y - 1))!;
        Assert.Equal([Dir4.W, Dir4.S], Sides(station));
        Building onMain = MallTown.Grow(w, new(X + 5, Y - 1), ZoneType.Residential, 1), inTheWest = MallTown.Grow(w, new(X, Y - 6), ZoneType.Residential, 1);
        Assert.Equal(station.Doors[1].Foot, w.NearestDoors(onMain.Doors, station.Doors).To);
        Assert.Equal(station.Doors[0].Foot, w.NearestDoors(inTheWest.Doors, station.Doors).To);
    }

    [Fact]
    public void ACoachTerminal_HasAStopAtEveryDoor_WhichGoesWithIt()
    {
        var w = Block();
        Assert.True(w.PlaceUtility(new(X, Y - 2), BuildingKind.CoachTerminal));
        var b = w.BuildingOn(new(X, Y - 2))!;
        Assert.Equal([Dir4.W, Dir4.S], Sides(b));
        Assert.All(b.Doors, d =>
        {
            Assert.True(w.Buses.Stops.ContainsKey(d.Cell));
            Assert.Equal(Obstacle.TerminalStop, w.WhyBusStopStays(Grid.FromIndex(d.Cell)));
        });
        w.Bulldoze(b.Cell, b.Cell);
        Assert.Empty(w.Buses.Stops);
    }

    [Fact]
    public void ACoachTerminalWhoseDoorBecomesAJunction_HasTheSameDoors_OnceSavedAndLoaded()
    {
        var w = Block();
        Assert.True(w.PlaceUtility(new(X, Y - 2), BuildingKind.CoachTerminal));
        var b = w.BuildingOn(new(X, Y - 2))!;
        foreach (var d in b.Doors)
        {
            var street = Grid.FromIndex(d.Cell) + Dirs.Offsets[(d.Side + 2) & 3];
            w.PlaceRoad(street, street, 2);
            Assert.True(w.Roads.IsIntersection(d.Cell));
        }
        Assert.True(b.Doors[0].Cars);
        using var s = new MemoryStream();
        SaveGame.Save(w, s);
        s.Position = 0;
        var again = SaveGame.Load(s);
        Assert.Equal(b.Doors, again.Buildings[b.Id]!.Doors);
        Assert.Equal(w.Buses.Stops.Keys.Order(), again.Buses.Stops.Keys.Order());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhereAProtestShutsOneDoor_WhoeverWasBoundForItTakesTheOther(bool leaping)
    {
        var (w, shop, north, east) = Corner();
        if (leaping) w.BeginLeap();
        w.Traffic.Send(w.AtDoors(new TripRequest(Nobody, VehicleKinds.Truck, Grid.Index(110, Y), -1, ToLot: shop.Id)), w.Clock.PhysicsSeconds);
        w.Hold([east.Cell]);
        Assert.True(w.Roads.Closed[east.Cell] && !w.Roads.Closed[north.Cell]);
        bool? lost = null;
        w.Traffic.OnArrive = (_, failed, _) => lost ??= failed;
        for (var i = 0; i < 20_000 && lost is null; i++) w.Traffic.Step(w.Clock.PhysicsSeconds + i * SimClock.PhysicsPerTick, (float)SimClock.PhysicsPerTick);
        Assert.False(lost);
    }
}
