namespace OpenCity.Sim.Tests;

public class VisitorsTests
{
    [Fact]
    public void Walkers_ComeOverTheDay_WholePeopleOnly()
    {
        var t = new Town();
        var park = t.Add(BuildingKind.Playground, 70);
        t.AddHome(72, occupants: 90);
        t.AddHome(73, occupants: 10);
        t.AddHome(100, occupants: 500); // out of reach
        t.Houses[t.AddHome(68, occupants: 500)]!.Abandoned = true;
        t.LookOver();
        for (var m = 0; m < 1440; m++) t.Civic.VisitorsMinute(m);
        Assert.Equal(6, t.States[park]!.VisitorsToday); // 60 in a thousand
        Assert.Empty(t.Orders);
        Assert.Empty(t.Streets.Throws);

        Assert.Equal(6, t.Civic.Visitors.CloseDay(park));
        Assert.Equal((0, 6), (t.States[park]!.VisitorsToday, t.States[park]!.VisitorsYesterday));
    }

    [Fact]
    public void BigParks_DrawCars_ThatStayAnHourAndDriveHome()
    {
        var t = new Town();
        var park = t.Add(BuildingKind.AmusementPark, 70, size: 3);
        var home = t.AddHome(76);
        t.LookOver();
        t.AtMinute(599);
        t.Civic.VisitorsMinute(599);
        Assert.Empty(t.Orders);
        t.AtMinute(600);
        t.Civic.VisitorsMinute(600);
        var trip = Assert.Single(t.Trips);
        Assert.Equal(new TripRequest(new(TripPurpose.Visitor, 0), VehicleKinds.Visitor, Town.Street(76), Town.Street(70), FromLot: home, ToLot: park), trip);
        Assert.Equal(["next 529"], t.Streets.Throws); // a square of 3 + 2 * 10 cells
        Assert.Equal(1, t.Civic.Visitors.CarsOut);

        t.AtMinute(603);
        t.Civic.Visitors.Arrived(0, failed: false);
        Assert.Equal(1, t.States[park]!.VisitorsToday);
        Assert.Equal(0, t.Civic.Visitors.CarsOut);
        t.AtMinute(662);
        t.Civic.VisitorsMinute(662);
        Assert.Single(t.Trips);
        t.AtMinute(663);
        t.Civic.VisitorsMinute(663);
        Assert.Equal((Town.Street(70), Town.Street(76)), (t.Trips[^1].From, t.Trips[^1].To));
        t.Civic.Visitors.Arrived(t.Trips[^1].Owner.Id, failed: false);
        Assert.Equal(1, t.States[park]!.VisitorsToday);
    }

    [Fact]
    public void Dice_AreThrownForAParkNobodyLivesNear()
    {
        var t = new Town();
        t.Add(BuildingKind.SportsPark, 70, size: 2);
        t.LookOver();
        t.Civic.VisitorsMinute(610);
        Assert.Equal(["next 256"], t.Streets.Throws);
        Assert.Empty(t.Orders);
    }

    [Fact]
    public void Visitor_WhoLivesOnTheSameCell_IsThereWithinTheOrder()
    {
        var t = new Town();
        var park = t.Add(BuildingKind.AmusementPark, 70, size: 3);
        t.AddHome(70, 79, access: Town.Street(70));
        t.LookOver();
        t.OnOrder = order => t.Civic.Visitors.Arrived(((ServiceOrder.Go)order).Trip.Owner.Id, failed: false);
        t.Civic.VisitorsMinute(605);
        Assert.Equal(1, t.States[park]!.VisitorsToday);
        Assert.Equal(0, t.Civic.Visitors.CarsOut);
    }

    [Fact]
    public void TripThatFails_OrParkThatIsGone_CountsNobody()
    {
        var t = new Town();
        var park = t.Add(BuildingKind.AmusementPark, 70, size: 3);
        t.AddHome(76);
        t.LookOver();
        t.Civic.VisitorsMinute(605);
        t.Civic.VisitorsMinute(610);
        t.Civic.Visitors.Arrived(0, failed: true);
        Assert.Equal(0, t.States[park]!.VisitorsToday);
        t.Remove(park);
        t.Civic.Visitors.Arrived(1, failed: false);
        t.Civic.VisitorsMinute(615); // the list of parks is that of the last survey
        Assert.Equal(0, t.Civic.Visitors.CarsOut);
        Assert.Equal(2, t.Orders.Count);
    }

    [Fact]
    public void Park_TurnsPeopleAwayOnceFull()
    {
        var t = new Town();
        var park = t.Add(BuildingKind.SmallPark, 70);
        var home = t.AddHome(90);
        t.LookOver();
        for (var i = 0; i < 40; i++) Assert.True(t.Civic.Visitors.Admit(park));
        Assert.False(t.Civic.Visitors.Admit(park));
        Assert.Equal((40, 40, 1), (t.States[park]!.VisitorsNow, t.States[park]!.VisitorsToday, t.States[park]!.TurnedAwayToday));
        t.Civic.Visitors.Leave(park);
        Assert.True(t.Civic.Visitors.Admit(park));

        Assert.False(t.Civic.Visitors.Admit(999)); // gone
        Assert.False(t.Civic.Visitors.Admit(home)); // not a park
        t.Civic.Visitors.Leave(999);
        t.Civic.Visitors.Leave(home);
        Assert.Equal(0, t.States[home]!.VisitorsNow);

        Assert.Equal(41, t.Civic.Visitors.CloseDay(park));
        Assert.Equal((40, 0, 1), (t.States[park]!.VisitorsNow, t.States[park]!.TurnedAwayToday, t.States[park]!.TurnedAwayYesterday));
    }

    [Fact]
    public void Leave_NeverGoesBelowEmpty()
    {
        var t = new Town();
        var park = t.Add(BuildingKind.SmallPark, 70);
        t.Civic.Visitors.Leave(park);
        Assert.Equal(0, t.States[park]!.VisitorsNow);
    }

    [Fact]
    public void WalkIn_CountsAtTheGate_ButTakesNoPlace()
    {
        var t = new Town();
        var park = t.Add(BuildingKind.SmallPark, 70);
        t.Civic.Visitors.WalkIn(park);
        t.Civic.Visitors.WalkIn(999);
        Assert.Equal((1, 0), (t.States[park]!.VisitorsToday, t.States[park]!.VisitorsNow));
    }

    [Theory]
    [InlineData(BuildingKind.SmallPark, 40)]
    [InlineData(BuildingKind.Playground, 60)]
    [InlineData(BuildingKind.LargePark, 300)]
    [InlineData(BuildingKind.SportsPark, 400)]
    [InlineData(BuildingKind.AmusementPark, 1500)]
    [InlineData(BuildingKind.Clinic, 0)]
    public void ParkCapacity_ByKind(BuildingKind kind, int capacity) => Assert.Equal(capacity, CivicSpecs.ParkCapacity(kind));

    [Theory]
    [InlineData(2, 1)] // Wednesday
    [InlineData(5, 0)] // Saturday
    [InlineData(6, 0)] // Sunday
    [InlineData(7, 1)] // Monday again
    public void BigParks_SendNoCarsOfTheirOwnAtTheWeekend(int day, int cars)
    {
        var t = new Town();
        t.Add(BuildingKind.AmusementPark, 70, size: 3);
        t.AddHome(76);
        t.LookOver();
        t.AtDay(day);
        t.Civic.VisitorsMinute(600);
        Assert.Equal(cars, t.Trips.Count);
    }
}
