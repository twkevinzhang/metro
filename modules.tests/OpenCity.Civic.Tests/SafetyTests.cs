namespace OpenCity.Sim.Tests;

public class SafetyTests
{
    private const int Minute = SimClock.TicksPerGameMinute;

    [Fact]
    public void Crime_FollowsLandJobsPoliceAndDerelictNeighbours()
    {
        var t = new Town { People = new(5_000, 5_000, 95, 5) };
        int home = t.AddHome(70), rich = t.AddHome(100), shop = t.AddZoned(ZoneType.Commercial, 110);
        t.Houses[rich]!.LandValue = 1;
        t.LookOver();
        // 0.25 + 0.35 * 0.5 + 2 * 5 / 100 + 0.15
        Assert.Equal(0.675f, t.States[home]!.Crime, 5);
        Assert.Equal(0.5f, t.States[rich]!.Crime, 5);
        Assert.Equal(0.525f, t.States[shop]!.Crime, 5); // nobody goes to school in a shop
        Assert.Equal((0.675f + 0.5f + 0.525f) / 3, t.Civic.Safety.CrimeRate, 5);

        var ruin = t.AddHome(73);
        t.Houses[ruin]!.Abandoned = true;
        t.Add(BuildingKind.PoliceStation, 98, size: 2);
        t.LookOver();
        Assert.Equal(0.675f + 0.3f / 3, t.States[home]!.Crime, 5);
        Assert.Equal(0.05f, t.States[rich]!.Crime, 5);

        t.People = t.People with { Employed = 50, Unemployed = 50 };
        t.LookOver();
        Assert.Equal(0.675f + 0.3f / 3 + 0.1f, t.States[home]!.Crime, 5); // no more than 0.2 for lost jobs
    }

    [Fact]
    public void Crimes_ThrowTheirDiceInOrder_EvenWhenNothingComesOfThem()
    {
        var t = new Town { People = new(5_000, 5_000, 0, 0) };
        var home = t.AddHome(70);
        t.LookOver();
        t.Civic.Safety.Minute(1);
        Assert.Equal(["double"], t.Streets.Throws); // whether there is one at all

        t.Streets.Throws.Clear();
        t.Streets.Doubles.Enqueue(0);
        t.Streets.Doubles.Enqueue(0.5);
        t.Streets.Ints.Enqueue(91);
        t.Civic.Safety.Minute(2);
        Assert.Equal(["double", "double", "next 100"], t.Streets.Throws);
        Assert.Equal(new CrimeEvent(new(70, 81), CrimeEvent.Vandalism, 0), Assert.Single(t.Civic.Safety.Crimes));

        // whoever lived there has left: the dice are thrown all the same
        t.Houses[home]!.Occupants = 0;
        t.Streets.Throws.Clear();
        t.Streets.Doubles.Enqueue(0);
        t.Civic.Safety.Minute(3);
        Assert.Equal(["double", "double", "next 100"], t.Streets.Throws);
        Assert.Equal(1, t.Civic.Safety.CrimesToday);
        Assert.Empty(t.Emergencies.Throws);
    }

    [Fact]
    public void Village_ThrowsNoDice()
    {
        var t = new Town();
        t.AddHome(70);
        t.LookOver();
        for (var m = 0; m < 1440; m++) t.Civic.Safety.Minute(m);
        Assert.Empty(t.Streets.Throws);
        Assert.Equal(0, t.Civic.Safety.CrimesToday);
        Assert.Equal(0, t.Civic.Safety.CrimeRate);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void Crime_EndsCaughtInSightOfAPatrol_ElseGetsAway(int distance, bool caught)
    {
        var t = new Town();
        t.Add(BuildingKind.PoliceStation, 60, size: 2);
        var home = t.AddHome(90, 80 + distance);
        t.Civic.Safety.Minute(0);
        Assert.Equal(3, t.Civic.Safety.CarsOut);
        Assert.True(t.Civic.Safety.StartCrime(new(90, 80 + distance), CrimeEvent.Burglary));
        Assert.False(t.Civic.Safety.StartCrime(new(90, 80 + distance), CrimeEvent.Theft));
        t.Civic.Safety.StepPatrols([(1, Town.Street(90))]);
        Assert.Equal(caught ? 0 : 1, t.Civic.Safety.Crimes.Count);
        Assert.Equal(caught ? 1 : 0, t.Civic.Safety.CaughtToday);

        t.Clock.Tick = 40 * Minute - 1;
        t.Civic.Safety.Minute(1);
        Assert.Equal(caught ? 0 : 1, t.Civic.Safety.Crimes.Count);
        t.Clock.Tick = 40 * Minute;
        t.Civic.Safety.Minute(1);
        Assert.Empty(t.Civic.Safety.Crimes);
        Assert.Equal(caught ? -0.03f : 0.03f, t.States[home]!.CrimeHeat);

        t.Civic.Safety.CloseDay();
        Assert.Equal((0, 0, 1, caught ? 1 : 0), (t.Civic.Safety.CrimesToday, t.Civic.Safety.CaughtToday, t.Civic.Safety.CrimesYesterday, t.Civic.Safety.CaughtYesterday));
        Assert.Equal((caught ? -0.03f : 0.03f) * 0.7f, t.States[home]!.CrimeHeat);
    }

    [Fact]
    public void Shops_PayLessForEachTheftNobodyStopped_UpToALimit()
    {
        var t = new Town();
        int shop = t.AddZoned(ZoneType.Commercial, 90), home = t.AddHome(95);
        void Rob(int x, byte kind)
        {
            Assert.True(t.Civic.Safety.StartCrime(new(x, 81), kind));
            t.Clock.Tick += 40 * Minute;
            t.Civic.Safety.Minute(1);
        }
        float Lost(int id) => CivicServices.TheftLoss(t.States[id]!);
        Rob(90, CrimeEvent.Vandalism);
        Rob(95, CrimeEvent.Burglary);
        Assert.Equal((0f, 0f), (Lost(shop), Lost(home)));
        Rob(90, CrimeEvent.Theft);
        Assert.Equal(0.1f, Lost(shop), 5);
        Rob(90, CrimeEvent.Burglary);
        Assert.Equal(0.2f, Lost(shop), 5);
        for (var i = 0; i < 3; i++) Rob(90, CrimeEvent.Theft);
        Assert.Equal(0.3f, Lost(shop), 5);

        // one that is stopped costs nothing
        t.States[shop]!.Thefts = 0;
        Assert.True(t.Civic.Safety.StartCrime(new(90, 81), CrimeEvent.Theft));
        t.Civic.Safety.StepPatrols([(1, Town.Street(90))]);
        Assert.Equal(0f, Lost(shop));
    }

    [Fact]
    public void Streets_RememberAPatrol_ForThreeHours()
    {
        var t = new Town();
        t.Add(BuildingKind.PoliceStation, 60, size: 2);
        t.Civic.Safety.Minute(0);
        t.Civic.Safety.StepPatrols([(0, Town.Street(90))]);
        Assert.Equal(1, t.Civic.Safety.PatrolAt(new(92, 82)));
        Assert.Equal(0, t.Civic.Safety.PatrolAt(new(93, 80)));
        t.Clock.Tick = 90 * Minute;
        Assert.Equal(0.5f, t.Civic.Safety.PatrolAt(new(92, 82)));
        t.Clock.Tick = 180 * Minute;
        Assert.Equal(0, t.Civic.Safety.PatrolAt(new(92, 82)));
    }

    [Fact]
    public void PatrolCar_ChasesACrimeInReach_OneCarOnly_AndTheOthersCruise()
    {
        var t = new Town();
        var station = t.Add(BuildingKind.PoliceStation, 60, size: 2);
        var home = t.AddHome(68, 81);
        t.AddHome(110, 81);
        t.Civic.Safety.Minute(0);
        t.Civic.Safety.StartCrime(new(68, 81), CrimeEvent.Theft);
        t.Civic.Safety.StartCrime(new(110, 81), CrimeEvent.Theft); // too far from the station
        t.Civic.Safety.StepPatrols([]);
        Assert.Equal(new TripRequest(new(TripPurpose.Patrol, 0), VehicleKinds.Police, Town.Street(60), Town.Street(68), FromLot: station, ToLot: home), t.Trips[0]);
        Assert.DoesNotContain(t.Trips.Skip(1), trip => trip.To == Town.Street(68));
        Assert.All(t.Trips.Skip(1), trip => Assert.InRange(Grid.FromIndex(trip.To).X, 46, 75));
        Assert.NotEmpty(t.Streets.Throws); // only cruising is left to the dice
        Assert.All(t.Streets.Throws, x => Assert.Equal("next 30", x));
    }

    [Fact]
    public void PatrolCar_ThatFindsNoWay_CruisesBeforeItChasesAgain()
    {
        var t = new Town();
        t.Add(BuildingKind.PoliceStation, 60, size: 2);
        t.AddHome(68, 81);
        t.Civic.Safety.Minute(0);
        t.Civic.Safety.StartCrime(new(68, 81), CrimeEvent.Theft);
        t.Civic.Safety.StepPatrols([]);
        t.Civic.Safety.Arrived(0, failed: true);
        t.Orders.Clear();
        t.Streets.Ints.Enqueue(5);
        t.Streets.Ints.Enqueue(13); // y = 80
        t.Civic.Safety.StepPatrols([]);
        Assert.Equal(Town.Street(51), t.Trips.Single(trip => trip.Owner.Id == 0).To);
    }

    [Fact]
    public void PatrolCar_AlreadyAtTheScene_ArrivesWithinItsOrder()
    {
        var t = new Town();
        t.Add(BuildingKind.PoliceStation, 60, size: 2);
        t.AddHome(60, 77, access: Town.Street(60)); // out of sight, but it opens onto the station's own street cell
        t.Civic.Safety.Minute(0);
        t.Civic.Safety.StartCrime(new(60, 77), CrimeEvent.Theft);
        t.OnOrder = order =>
        {
            if (order is ServiceOrder.Go { Trip: var trip } && trip.From == trip.To) t.Civic.Safety.Arrived(trip.Owner.Id, failed: false);
        };
        t.Civic.Safety.StepPatrols([]);
        Assert.Equal(Town.Street(60), t.Trips[0].To);
        // it is free again, so on the next look it sets out anew instead of waiting for a word that came long ago
        var before = t.Trips.Count(trip => trip.Owner.Id == 0);
        t.Civic.Safety.StepPatrols([]);
        Assert.Equal(before + 1, t.Trips.Count(trip => trip.Owner.Id == 0));
    }

    [Fact]
    public void Station_KeepsItsCarsOut_UntilItIsGoneOrLosesItsRoad()
    {
        var t = new Town();
        int station = t.Add(BuildingKind.PoliceStation, 60, size: 2), other = t.Add(BuildingKind.PoliceStation, 100, size: 2);
        t.Civic.Safety.Minute(1);
        Assert.Equal(0, t.Civic.Safety.CarsOut); // only every five minutes
        t.Civic.Safety.Minute(5);
        t.Civic.Safety.Minute(10);
        Assert.Equal(6, t.Civic.Safety.CarsOut);

        t.Civic.Safety.Recall(station);
        Assert.Equal(3, t.Civic.Safety.CarsOut);
        var recalled = Assert.IsType<ServiceOrder.Recall>(Assert.Single(t.Orders)).Owners;
        Assert.Equal([0, 1, 2], recalled.Select(o => o.Id).Order());
        Assert.All(recalled, o => Assert.Equal(TripPurpose.Patrol, o.Purpose));

        t.SetAccess(other, -1);
        t.Remove(station);
        t.Civic.Safety.Minute(15);
        Assert.Equal(0, t.Civic.Safety.CarsOut);
        Assert.Equal(2, t.Orders.Count);
        t.Civic.Safety.Recall(station); // no cars, no order
        Assert.Equal(2, t.Orders.Count);
    }
}
