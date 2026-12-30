using System.Text.Json;

namespace OpenCity.Sim.Tests.City;

/// <summary>Streets for people on foot, the service points at their edge and the footbridges over the others.</summary>
public class WalkwayTests
{
    private static readonly int Y = MallTown.Y;

    /// <summary>The usual street, and at x = 72 a side street to the north whose first cells a car can use; from y - 4 on it is a walkway.</summary>
    private static SimWorld Town(int homes = 2, params (int x, int level)[] malls)
    {
        var w = MallTown.Create(homes: homes, factories: 0, malls: malls);
        Array.Clear(w.Water);
        w.PlaceRoad(new(72, Y), new(72, Y - 20), 2);
        Assert.True(w.PlaceWalkway(new(72, Y - 4), new(72, Y - 20)));
        return w;
    }

    private static SimWorld Reloaded(SimWorld w)
    {
        using var s = new MemoryStream();
        SaveGame.Save(w, s);
        s.Position = 0;
        return SaveGame.Load(s);
    }

    [Fact]
    public void LaidOverOpenLandOrAStreet_ItCostsWhatAStreetDoes_AndIsOneAgainForMoney()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 100_000;
        w.PlaceRoad(new(20, Y), new(30, Y), 4);
        var money = w.Budget.Money;
        var plan = w.PlanWalkway(new(25, Y), new(35, Y));
        Assert.Equal((Obstacle.None, 11), (plan.Why, plan.Cells.Count));
        Assert.True(w.PlaceWalkway(new(25, Y), new(35, Y)));
        Assert.Equal(money - plan.Cost, w.Budget.Money);
        Assert.Equal(11, w.Roads.WalkwayCells);
        Assert.True(w.PlaceRoad(new(25, Y), new(26, Y), 2));
        Assert.Equal(9, w.Roads.WalkwayCells);
    }

    [Fact]
    public void WhereItCannotBe_ItSaysWhy_AndWhatIsOnItKeepsOthersAway()
    {
        var w = SimWorld.CreateNew(7);
        Array.Clear(w.Water);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(70, Y), 4);
        w.PlaceRoad(new(50, Y - 8), new(50, Y + 8), 2);
        Assert.True(w.ToggleBusStop(new(40, Y)));
        Assert.True(w.PlaceRoundabout(new(50, Y), RoundaboutSize.Small) || w.PlaceRoundabout(new(50, Y), RoundaboutSize.Large));
        Obstacle Why(int x, int y) => w.PlanWalkway(new(x, y), new(x, y)).Why;
        Assert.Equal(Obstacle.BusStop, Why(40, Y));
        Assert.Equal(Obstacle.Roundabout, Why(50, Y));
        Assert.Equal(Obstacle.Highway, Why(SimWorld.HighwayX, Y + 20));
        Assert.True(w.PlaceWalkway(new(60, Y), new(66, Y)));
        Assert.Equal(Obstacle.Walkway, w.WhyNoBusStop(new(62, Y)));
        Assert.Equal(Obstacle.Walkway, w.WhyNoCrosswalk(new(62, Y)));
        Assert.False(w.PlaceOneWay(new(61, Y), new(65, Y), false));
    }

    [Fact]
    public void AFactoryThatWouldLoseItsLorries_KeepsTheStreet_AHomeDoesNot()
    {
        var w = Town();
        w.PlaceRoad(new(80, Y), new(80, Y - 14), 2);
        var home = MallTown.Grow(w, new(81, Y - 6), ZoneType.Residential, 2);
        var plan = w.PlanWalkway(new(80, Y - 4), new(80, Y - 8));
        Assert.Equal(Obstacle.None, plan.Why);
        Assert.Equal([home.Id], plan.OnFoot);
        Assert.Equal([home.Id], plan.Unserved);
        MallTown.GrowIndustry(w, new(79, Y - 6), IndustryKind.Manufacturing, 1);
        Assert.Equal(Obstacle.NeedsCars, w.PlanWalkway(new(80, Y - 4), new(80, Y - 8)).Why);
        Assert.False(w.PlaceWalkway(new(80, Y - 4), new(80, Y - 8)));
    }

    [Fact]
    public void ThePlan_NamesWhoIsCutOffBehindIt()
    {
        var w = Town();
        w.PlaceRoad(new(80, Y), new(80, Y - 14), 2);
        var beyond = MallTown.Grow(w, new(81, Y - 12), ZoneType.Residential, 2);
        Assert.Equal([beyond.Id], w.PlanWalkway(new(80, Y - 4), new(80, Y - 6)).CutOff);
    }

    [Fact]
    public void OnTheWalkway_NoFactoryMovesInAndNoCarParkIsBuilt_AMetroStationIs()
    {
        var w = Town();
        Int2 at = new(73, Y - 10);
        Assert.True(w.PaintIndustry(at, at, IndustryKind.Manufacturing));
        Assert.Equal(IndustryBlock.OnWalkway, w.IndustryBlockAt(Grid.Index(at)));
        Int2 other = new(71, Y - 10);
        foreach (var kind in new[] { BuildingKind.CarPark, BuildingKind.PoliceStation, BuildingKind.FireStation, BuildingKind.GarbageDump })
            Assert.Equal(Obstacle.NeedsCars, w.WhyNoLot(new(other.X - Specs.Size(kind) + 1, other.Y), kind));
        Assert.True(w.PlaceStation(other));
        Assert.Equal(Obstacle.NoWalkway, w.WhyNoLot(new(66, Y - 1), BuildingKind.ServicePoint));
        Assert.Equal(Obstacle.NeedsCars, w.WhyNoLot(new(71, Y - 14), BuildingKind.ServicePoint));
        Assert.Equal(Obstacle.None, w.WhyNoLot(new(73, Y - 4), BuildingKind.ServicePoint) is Obstacle.NeedsCars ? Obstacle.None : Obstacle.Edge);
    }

    /// <summary>A place for a service point: a cell between the walkway and a street beside it.</summary>
    private static Building Point(SimWorld w, int x = 73, int y = -6)
    {
        w.PlaceRoad(new(x + 1, Y), new(x + 1, Y + y - 2), 2);
        Assert.Equal(Obstacle.None, w.WhyNoLot(new(x, Y + y), BuildingKind.ServicePoint));
        Assert.True(w.PlaceUtility(new(x, Y + y), BuildingKind.ServicePoint));
        w.LightUp();
        return w.BuildingOn(new(x, Y + y))!;
    }

    /// <summary>People who live next door and work there: without staff a mall orders nothing.</summary>
    private static void Staffed(SimWorld w, Building firm)
    {
        var home = MallTown.Grow(w, new(firm.Cell.X, firm.Cell.Y - 1), ZoneType.Residential, 1);
        for (var i = 0; i < 6; i++) w.NewResident(home.Id, firm.Id);
        w.LightUp();
    }

    [Fact]
    public void CarsKeepOff_ThePoliceDoNot()
    {
        var w = Town();
        var mall = MallTown.Grow(w, new(73, Y - 12), ZoneType.Commercial, 1);
        Assert.All(mall.Doors, d => Assert.False(d.Cars));
        w.RunTo(w.Clock.Day + 1, 12);
        var views = new List<VehicleView>();
        for (var i = 0; i < 4_000; i++)
        {
            w.Step();
            if (i % 20 != 0) continue;
            w.Traffic.Snapshot(views);
            foreach (var v in views)
            {
                var cell = new Int2((int)(v.X / Grid.CellMeters), (int)(v.Z / Grid.CellMeters));
                if (Grid.InBounds(cell) && w.Roads.Walkway[Grid.Index(cell)]) Assert.True(VehicleKinds.OnDuty(v.Kind), $"{v.Kind} on the walkway");
            }
        }
        Assert.NotEmpty(Doors.ForDuty(mall.Doors));
        Assert.True(double.IsFinite(w.Traffic.PathsFor(VehicleKinds.Ambulance).Seconds(Doors.Street(Grid.Index(60, Y)), Doors.ForDuty(mall.Doors))));
        Assert.False(double.IsFinite(w.Traffic.Paths.Seconds(Doors.Street(Grid.Index(60, Y)), Doors.ForDuty(mall.Doors))));
    }

    [Fact]
    public void WithAServicePoint_TheMallIsStockedAndCleared_WithoutOneItIsNot()
    {
        var w = Town();
        var mall = MallTown.Grow(w, new(73, Y - 12), ZoneType.Commercial, 1);
        Staffed(w, mall);
        mall.Stock = 0;
        mall.Garbage = 25;
        Assert.Equal(ServiceTrouble.NoPoint, w.ServiceTroubleOf(mall));
        w.RunTo(w.Clock.Day + 1, 7);
        Assert.Equal(0, mall.Stock);
        Assert.True(mall.Garbage >= 25);

        var point = Point(w);
        Assert.Equal(ServiceTrouble.Fine, w.ServiceTroubleOf(mall));
        Assert.Contains(mall.Id, w.ServedBy(point.Id));
        var (brought, stocked) = (false, false);
        point.Garbage = 200;
        Assert.True(w.RunUntil(() => (brought |= mall.Garbage < 25) & (stocked |= mall.MallState.OutsideLoadsToday > 0), MallTown.Day * 2), $"garbage {brought}, stocked {stocked}");
        Assert.True(w.RunUntil(() => point.Garbage < GarbageSpecs.WorthAStop, MallTown.Day), "nobody came for the garbage");
        Assert.InRange(point.ServiceState.LoadsToday, 0, ServiceSpecs.DailyLoads);

        point.Powered = false;
        Assert.Equal(ServiceTrouble.NoPower, w.ServiceTroubleOf(mall));
        point.Powered = true;
        point.ServiceState.LoadsToday = ServiceSpecs.DailyLoads;
        Assert.Equal(ServiceTrouble.Full, w.ServiceTroubleOf(mall));
        w.Bulldoze(point.Cell, point.Cell);
        Assert.Equal(ServiceTrouble.NoPoint, w.ServiceTroubleOf(mall));
        for (var i = 0; i < MallTown.Day / 2; i++) w.Step(); // lorries under way find it gone
    }

    [Fact]
    public void AFullPoint_TakesNoMoreGarbage()
    {
        var w = Town();
        var mall = MallTown.Grow(w, new(73, Y - 12), ZoneType.Commercial, 1);
        var point = Point(w);
        point.Garbage = ServiceSpecs.GarbageRoom - 10;
        mall.Garbage = 25;
        w.RunUntil(() => w.Clock.MinuteOfDay == ServiceSpecs.GarbageMinute - 1, MallTown.Day);
        point.Garbage = ServiceSpecs.GarbageRoom - 10;
        var had = mall.Garbage;
        w.RunUntil(() => mall.Garbage < had, SimClock.TicksPerGameMinute * 3);
        Assert.Equal(had - 10, mall.Garbage);
        Assert.Equal(ServiceSpecs.GarbageRoom, point.Garbage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StaffFromFarAway_ParkNearbyAndWalkIn(bool carPark)
    {
        var w = Town(homes: 0);
        var home = MallTown.Grow(w, new(45, Y - 1), ZoneType.Residential, 2);
        var firm = MallTown.Grow(w, new(73, Y - 8), ZoneType.Commercial, 1);
        if (carPark)
        {
            w.PlaceRoad(new(76, Y), new(76, Y - 6), 2);
            w.PlaceRoad(new(72, Y - 2), new(76, Y - 2), 2);
            Assert.True(w.PlaceUtility(new(74, Y - 4), BuildingKind.CarPark));
        }
        w.LightUp();
        var staff = Enumerable.Range(0, 6).Select(_ => w.NewResident(home.Id, firm.Id)).ToArray();
        // whoever is on the night shift now goes home first
        w.RunTo(w.Clock.Day + 1, 0);
        w.RunUntil(() => !staff.Any(r => w.People.State[r] == ResidentState.Work), MallTown.Day);
        var there = new HashSet<int>();
        w.RunUntil(() =>
        {
            foreach (var r in staff)
                if (w.People.State[r] == ResidentState.Work) there.Add(r);
            return there.Count == staff.Length;
        }, MallTown.Day);
        Assert.Equal(carPark, there.Count > 0);
        Assert.Equal(0, w.ParkingOf(firm.Id).Spaces);
    }

    /// <summary>A home on the walkway, if asked for a car park round the corner, and a firm too far off to walk to.</summary>
    private static (SimWorld World, Building Home, Building Firm, Building? Lot) HomeOnTheWalkway(bool carPark)
    {
        var w = Town(homes: 0);
        var home = MallTown.Grow(w, new(73, Y - 8), ZoneType.Residential, 1);
        var firm = MallTown.Grow(w, new(30, Y - 1), ZoneType.Commercial, 1);
        if (carPark)
        {
            w.PlaceRoad(new(76, Y), new(76, Y - 6), 2);
            w.PlaceRoad(new(72, Y - 2), new(76, Y - 2), 2);
            Assert.True(w.PlaceUtility(new(74, Y - 4), BuildingKind.CarPark));
        }
        w.LightUp();
        return (w, home, firm, w.Buildings.LastOrDefault(b => b is { Kind: BuildingKind.CarPark }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhoLivesOnIt_WalksToTheCarParkAndDrives_AndWalksHomeFromThere(bool carPark)
    {
        var (w, home, firm, lot) = HomeOnTheWalkway(carPark);
        var staff = Enumerable.Range(0, 6).Select(_ => w.NewResident(home.Id, firm.Id)).ToArray();
        w.RunTo(w.Clock.Day + 1, 0);
        w.RunUntil(() => !staff.Any(r => w.People.State[r] == ResidentState.Work), MallTown.Day);
        bool walked = false, came = false, back = false;
        w.RunUntil(() =>
        {
            walked |= w.WalkingToCars > 0;
            came |= staff.Any(r => w.People.State[r] == ResidentState.Work && w.People.WorkRide[r] is not null);
            back |= came && staff.Any(r => w.People.State[r] == ResidentState.Home);
            return back;
        }, 2 * MallTown.Day);
        Assert.Equal((carPark, carPark), (walked, came));
        if (!carPark) return;
        Assert.True(back);
        Assert.All(staff.Where(r => w.People.Alive[r] && w.People.Home[r] == home.Id), r => Assert.Equal(lot!.Id, w.HomeSpace(r, home.Id)!.Value.Place));
        Assert.True(w.HaveCarsNear(home.Id) > 0);
        Assert.True(w.HomeCarsAt(lot!.Id) > 0);
        Assert.Contains(staff, r => w.People.WorkRide[r] == ShopMode.Car);
        var loaded = Reloaded(w);
        Assert.Equal((w.HomeCarsAt(lot.Id), w.HaveCarsNear(home.Id)), (loaded.HomeCarsAt(lot.Id), loaded.HaveCarsNear(home.Id)));
    }

    [Fact]
    public void WithTheCarParkGoneOrFull_TheyHaveNoCar_AndWithADoorOnAStreetTheyNeedNone()
    {
        var (w, home, firm, lot) = HomeOnTheWalkway(true);
        w.Tuning.Carpool.Seats = 1;
        var people = Enumerable.Range(0, Specs.CarParkSpaces + 5).Select(_ => w.NewResident(home.Id, firm.Id)).ToArray();
        w.Prebuild(1);
        Assert.Equal(Specs.CarParkSpaces, people.Count(r => w.HomeSpace(r, home.Id) is not null));
        Assert.Equal(Specs.CarParkSpaces, w.HomeCarsAt(lot!.Id));
        Assert.True(w.Bulldoze(lot.Cell, lot.Cell));
        w.Prebuild(1);
        Assert.All(people, r => Assert.Null(w.HomeSpace(r, home.Id)));
        Assert.Equal(0, w.HaveCarsNear(home.Id));
        // the street is one for cars again
        w.PlaceRoad(new(72, Y - 4), new(72, Y - 20), 2);
        Assert.Null(w.HomeSpace(people[0], home.Id));
        Assert.NotEmpty(w.CarDoors(home.Id));
    }

    [Fact]
    public void AlongAWalkway_TwelveCellsAreAsNearAsEight_ThirteenAreNot()
    {
        var w = Town();
        Assert.True(w.PlaceWalkway(new(72, Y - 4), new(72, Y - 22)));
        var near = MallTown.Grow(w, new(73, Y - 17), ZoneType.Residential, 1);
        var far = MallTown.Grow(w, new(73, Y - 18), ZoneType.Residential, 1);
        Footing[] stop = [new(Grid.Index(72, Y - 5))];
        Assert.Equal([near.Id], w.ReachedByWalkway(stop, 8).Select(b => b.Id));
        w.PlaceRoad(new(72, Y - 4), new(72, Y - 22), 2);
        Assert.Empty(w.ReachedByWalkway(stop, 8));
        Assert.True(far.Id != near.Id);
    }

    [Fact]
    public void AFootbridge_CrossesSixLanesAndTheHighway()
    {
        var w = SimWorld.CreateNew(7);
        Array.Clear(w.Water);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(30, Y), new(60, Y), 6);
        var auto = Enumerable.Range(0, Grid.CellCount).Where(w.Crossings.Midway).Select(Grid.FromIndex).First(c => c.Y == Y && c.X > 35);
        var money = w.Budget.Money;
        Assert.Equal(Obstacle.None, w.WhyNoFootbridge(auto));
        Assert.True(w.ToggleFootbridge(auto));
        Assert.Equal(money - SimWorld.FootbridgeCost, w.Budget.Money);
        Assert.False(w.Crossings.Midway(Grid.Index(auto)));
        Assert.Equal(Obstacle.Footbridge, w.WhyNoCrosswalk(auto));
        Assert.Equal(Obstacle.Corner, w.WhyNoFootbridge(new(30, Y)));

        // on either side of the highway a walkway runs up to it
        Int2 west = new(SimWorld.HighwayX - 1, Y + 30), over = new(SimWorld.HighwayX, Y + 30), east = new(SimWorld.HighwayX + 1, Y + 30);
        Assert.Equal(Obstacle.NoWalkwayAcross, w.WhyNoFootbridge(over));
        Assert.True(w.PlaceWalkway(east, east + new Int2(6, 0)));
        Assert.True(w.PlaceWalkway(west + new Int2(-2, 0), west));
        Assert.Equal(Obstacle.None, w.WhyNoFootbridge(over));
        Doorway[] from = [new(Grid.Index(west + new Int2(-1, 0)), 1, false, true)], to = [new(Grid.Index(east + new Int2(1, 0)), 1, false, true)];
        Assert.False(float.IsFinite(w.SecondsOnFoot(from, to)));
        Assert.True(w.ToggleFootbridge(over));
        Assert.True(float.IsFinite(w.SecondsOnFoot(from, to)));
        Assert.True(w.ToggleFootbridge(over));
        Assert.False(float.IsFinite(w.SecondsOnFoot(from, to)));
    }

    [Fact]
    public void SavedAndLoaded_ItIsTheSame_AndTheBulldozerTakesTheBridgeFirst()
    {
        var w = Town();
        var point = Point(w);
        point.ServiceState.LoadsToday = 7;
        point.Garbage = 300;
        var over = Enumerable.Range(0, Grid.CellCount).Where(w.Crossings.Midway).Select(Grid.FromIndex).First(c => c.Y == Y);
        Assert.True(w.ToggleFootbridge(over));
        var again = Reloaded(w);
        Assert.Equal(w.Roads.Walkway, again.Roads.Walkway);
        Assert.True(again.Crossings.Bridge(Grid.Index(over)));
        Assert.Equal((7, 300), (again.Buildings[point.Id]!.ServiceState.LoadsToday, again.Buildings[point.Id]!.Garbage));
        Assert.Equal(point.Doors, again.Buildings[point.Id]!.Doors);
        w.Bulldoze(over, over, new Scope(Roads: true), byHand: true);
        Assert.False(w.Crossings.Bridge(Grid.Index(over)));
        Assert.True(w.Roads.IsRoad(over));
    }

    [Fact]
    public void ACityWithoutAny_SaysNothingOfThemInItsSave()
    {
        var d = JsonSerializer.Serialize(SaveGame.Capture(MallTown.Create(homes: 2, factories: 2)));
        Assert.DoesNotContain("Walkways", d);
        Assert.DoesNotContain("Footbridges", d);
        Assert.DoesNotContain("ServiceLoads", d);
    }
}
