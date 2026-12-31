namespace OpenCity.Sim.Tests.City;

/// <summary>The two landmarks of the third stage in a running city.</summary>
public class PortTests
{
    private static readonly int Y = MallTown.Y;
    private const int East = Grid.Size - 6;
    private const BuildingKind Station = BuildingKind.FreightStation, Airport = BuildingKind.Airport;

    /// <summary>A street from the highway to a freight station's lot at the east edge, with a mall and a logistics park near that end.</summary>
    private static (SimWorld W, Building Mall, Building Park) Town()
    {
        var w = SimWorld.CreateNew(7);
        Array.Clear(w.Water);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(East - 1, Y), 4);
        foreach (var (x, kind) in new[] { (90, BuildingKind.PowerPlant), (92, BuildingKind.WaterPump), (94, BuildingKind.SewagePlant) })
            Assert.True(w.PlaceUtility(new(x, Y + 1), kind));
        var mall = MallTown.Grow(w, new(120, Y - 1), ZoneType.Commercial, 3);
        for (var i = 0; i < 4; i++) w.NewResident(Residents.Outside, mall.Id);
        var park = MallTown.GrowIndustry(w, new(124, Y - 1), IndustryKind.Logistics, 3);
        for (var i = 0; i < 4; i++) w.NewResident(Residents.Outside, park.Id);
        w.Milestones.Reached[2] = 20;
        w.LightUp();
        w.Events.Clear();
        return (w, mall, park);
    }

    private static SimWorld Reload(SimWorld w) => SimWorld.Restore(SaveGame.Capture(w));

    private static Building Put(SimWorld w, BuildingKind kind, Int2 lot)
    {
        Assert.Equal(Obstacle.None, w.WhyNoLot(lot, kind));
        Assert.True(w.PlaceUtility(lot, kind));
        w.LightUp();
        return w.LandmarkOf(2)!;
    }

    private static Building PutStation(SimWorld w) => Put(w, Station, new(East, Y - 2));

    // ---- one of the two, once ----

    [Theory]
    [InlineData(Station, Airport)]
    [InlineData(Airport, Station)]
    public void OpensWithTheThirdStage_AndTheOtherIsGoneForGood(BuildingKind chosen, BuildingKind other)
    {
        var (w, _, _) = Town();
        Int2 LotOf(BuildingKind k) => k == Station ? new(East, Y - 2) : new(100, Y + 1);
        w.Milestones.Reached[2] = 0;
        Assert.False(w.PlaceUtility(LotOf(chosen), chosen));
        w.Milestones.Reached[2] = 20;
        var money = w.Budget.Money;
        w.Obey(new PlaceUtility(LotOf(chosen), chosen));
        Assert.Equal((money - 750_000, 4_500), (w.Budget.Money, Specs.UtilityUpkeep(chosen, 3f)));
        w.Obey(new Undo());
        w.Bulldoze(LotOf(chosen), LotOf(chosen) + new Int2(3, 3));
        w = Reload(w);
        Assert.Equal(chosen, w.LandmarkOf(2)?.Kind);
        Assert.False(w.MayChoose(2));
        Assert.False(w.PlaceUtility(LotOf(other), other));
        // the second stage may be skipped, and the fourth opens along with this one and is no part of it
        Assert.Null(w.Signature);
        Assert.True(w.MayChooseLast);
        var id = w.LandmarkOf(2)!.Id;
        money = w.Budget.Money;
        var to = LotOf(chosen) + (chosen == Station ? new Int2(0, 1) : new Int2(3, 0));
        w.Obey(new MoveBuilding(id, to));
        Assert.Equal((money - 150_000, to), (w.Budget.Money, w.LandmarkOf(2)!.Cell));
    }

    // ---- the freight station ----

    [Fact]
    public void TheStationStandsAtTheEdge_WithItsStreetOnTheTownSide()
    {
        var (w, _, _) = Town();
        Assert.Equal(Obstacle.OffEdge, w.WhyNoLot(new(East - 8, Y + 1), Station));
        Assert.Equal(Obstacle.NoStreet, w.WhyNoLot(new(East, Y + 20), Station));
        // a street along its side does not do
        w.PlaceRoad(new(East - 1, Y), new(East - 1, Y + 30), 2);
        w.PlaceRoad(new(East - 1, Y + 30), new(East + 3, Y + 30), 2);
        Assert.Equal(Obstacle.None, w.WhyNoLot(new(East, Y + 31 - 7), Station));
        Assert.Equal(Obstacle.NoStreetInward, w.WhyNoLot(new(East, Y + 31), Station));
        var station = Put(w, Station, new(East, Y + 31 - 7));
        Assert.Equal(East - 1, Grid.FromIndex(station.AccessCell).X);
        Assert.True(station.Doors.Length > 1);
    }

    [Fact]
    public void GoodsLeaveTownByRail_WhereThatIsQuicker_ForTwiceTheMoney()
    {
        var (w, _, park) = Town();
        var station = PutStation(w);
        park.LoadsWaiting = 12;
        Assert.True(w.RunUntil(() => w.Rail.Exports >= 3, MallTown.Day / 2));
        Assert.All(w.FreightDestinations, d => Assert.True(station.Doors.At(d)));
        Assert.Equal(w.Rail.Exports, w.ExportsToday);
        Assert.InRange(w.Rail.Out, 3, 12);

        // full: the rest go by the highway
        w.FreightDestinations.Clear();
        while (w.Rail.TakesOut) w.Rail.Leaves(1_000_000 + w.Rail.Taken, inbound: false);
        park.LoadsWaiting = 12;
        Assert.True(w.RunUntil(() => w.FreightDestinations.Count >= 2, MallTown.Day / 4));
        Assert.All(w.FreightDestinations, d => Assert.True(w.IsGate(d)));
        Assert.Equal(PortSpecs.Lorries, w.Rail.Taken);

        var day = w.Clock.Day;
        while (w.Clock.Day == day)
        {
            Assert.True(w.Rail.Taken <= PortSpecs.Lorries);
            w.Step();
        }
        Assert.True(w.Budget.LastRail >= 300 && w.Budget.LastRail % 100 == 0, $"{w.Budget.LastRail}");
        Assert.Equal(park.ExportsYesterday, w.Budget.LastRail / 100 + w.Budget.LastExports / 50);
        Assert.Equal(0, w.Rail.Exports);

        // dark: nobody goes there
        w.FreightDestinations.Clear();
        station.Powered = false;
        Assert.Null(w.OpenStation);
        w = Reload(w);
        Assert.True(w.Budget.LastRail >= 300 && w.Rail.OutYesterday > 0);
    }

    [Fact]
    public void GoodsComeInByRailToo_AHundredLorriesAtMost_AndBringNothing()
    {
        var (w, mall, park) = Town();
        var station = PutStation(w);
        park.LoadsWaiting = 0;
        park.Abandoned = true;
        mall.Stock = 0;
        w.Step();
        Assert.True(w.RunUntil(() => w.Rail.In > 0, MallTown.Day / 8));
        Assert.True(w.RunUntil(() => mall.OutsideLoadsToday >= 1, MallTown.Day / 8));
        Assert.Equal(0, w.Rail.Exports);

        while (w.Rail.TakesIn) w.Rail.Leaves(1_000_000 + w.Rail.Taken, inbound: true);
        mall.Stock = 0;
        var before = mall.OutsideLoadsToday;
        Assert.True(w.RunUntil(() => mall.OutsideLoadsToday > before + mall.OnTheWay / 75, MallTown.Day / 2));
        Assert.Equal(PortSpecs.LorriesIn, w.Rail.In);
        Assert.True(w.Rail.TakesOut);
        Assert.True(station.HasUtilities);
    }

    [Fact]
    public void ThePreview_CountsTheParksItWouldServe()
    {
        var (w, _, _) = Town();
        var (parks, minutes, sooner) = w.StationReach(new(East, Y - 2));
        Assert.Equal((1, 1), (parks, sooner));
        Assert.InRange(minutes, 1, 60);
    }

    // ---- the airport ----

    [Fact]
    public void PeopleFlyInToShop_FromTheSecondDayOn_AndLeaveAgain()
    {
        var (w, mall, _) = Town();
        var airport = Put(w, Airport, new(130, Y + 1));
        Assert.InRange(w.FlightGuestsAt(new(134, Y + 1)), 50, 100);
        w.BeginLeap();
        w.RunTo(1, 6);
        w.LightUp();
        mall.Stock = 10_000;
        Assert.Equal(0, w.Flights.LandedYesterday);
        Assert.InRange(mall.MallState.FlownPlanned, 50, 100);
        w.RunTo(1, 10);
        Assert.Equal(0, w.Flights.Landed);
        w.RunTo(1, 15);
        Assert.True(w.Flights.Landed > 0 && mall.MallState.Flown > 0);
        var kept = Reload(w);
        Assert.Equal((w.Flights.Landed, mall.MallState.Flown), (kept.Flights.Landed, kept.Buildings[mall.Id]!.MallState.Flown));
        Assert.InRange(kept.Flights.Landed + kept.Outsiders.StillToLand, mall.MallState.FlownPlanned - 1, mall.MallState.FlownPlanned);

        w.RunTo(2, 0);
        w.Step();
        Assert.InRange(w.Flights.LandedYesterday, 50, 100);
        Assert.InRange(w.Flights.WaysYesterday.Sum(), 25, w.Flights.LandedYesterday);
        Assert.Equal(w.Flights.WaysYesterday.Sum() * 4L, w.Budget.LastAirport);
        // the services have them to look after as well, and the others pay as before
        Assert.Equal(mall.MallState.OutsideByYesterday.Sum() * 4L, w.Budget.LastAirport + w.Budget.LastOutsideTrade);
        w.RunTo(2, 5);
        Assert.Equal((0, 0), (w.Outsiders.Count, w.ParkingOf(mall.Id).Taken));
        // no staff comes that way
        Assert.DoesNotContain(airport.Id, w.People.Home);
    }

    [Fact]
    public void ADarkAirport_BringsNobody()
    {
        var (w, mall, _) = Town();
        var airport = Put(w, Airport, new(130, Y + 1));
        w.BeginLeap();
        w.RunTo(1, 6);
        Assert.True(mall.MallState.FlownPlanned > 0);
        while (w.Clock.HourOfDay < 21)
        {
            airport.Powered = false;
            w.Step();
        }
        Assert.Equal(0, w.Flights.Landed);
    }

    [Fact]
    public void GuestsOfAFairFlyIn_WhereThatIsQuicker_AndCountAmongTheSeats()
    {
        var (w, _, _) = Town();
        w.Milestones.Reached[1] = 20;
        Assert.True(w.PlaceUtility(new(40, Y + 1), BuildingKind.ConventionCenter));
        var expected = SimWorld.FairVisitors(w.FairMinutes);
        Assert.True(expected > 500, $"{w.FairMinutes} minutes");
        Put(w, Airport, new(46, Y + 1));
        w.BeginLeap();
        w.RunTo(0, 13);
        Assert.True(w.Flights.GuestsFly);
        // how many come goes by the highway, whether or not they fly
        w.RunTo(1, 6);
        w.LightUp();
        Assert.InRange(w.Fair.Planned, 1, EventSpecs.FairAudience);
        var planned = w.Fair.Planned;
        w.RunTo(1, 12);
        w.LightUp();
        Assert.InRange(w.Flights.Landed, planned / 2, PortSpecs.Seats);
        w.RunTo(2, 0);
        w.Step();
        Assert.InRange(w.Flights.LandedYesterday, 1, PortSpecs.Seats);
        Assert.True(w.LastFair!.Value.Admitted > 0);
    }

    [Fact]
    public void HomesNextToIt_AreAsUnhealthyAsBesideADump()
    {
        var w = MallTown.Create(homes: 8, factories: 4);
        w.Milestones.Reached[2] = 20;
        var home = w.At(28);
        Assert.Contains(home, w.DirtiedByAirport(new(28, Y + 1)));
        // three cells from its edge, and one more is out of reach
        Assert.Contains(w.BuildingOn(new(31, Y + 1)), w.DirtiedByAirport(new(34, Y + 1)));
        Assert.DoesNotContain(w.BuildingOn(new(30, Y + 1)), w.DirtiedByAirport(new(34, Y + 1)));
        w.Bulldoze(new(28, Y + 1), new(37, Y + 1));
        w.LightUp();
        var before = home.Health;
        Put(w, Airport, new(28, Y + 1));
        Assert.Equal(before - CivicSpecs.HealthFromIndustry, home.Health, 3);
    }
}
