using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class EventTests
{
    private static readonly int Y = MallTown.Y;

    /// <summary>The town of <see cref="MallTown"/> with an amusement park east of its homes.</summary>
    private static (SimWorld w, Building park) ParkTown(int homes = 32, params (int X, int Level)[] malls)
    {
        var w = MallTown.Create(homes, factories: 8, malls: malls);
        Assert.True(w.PlaceUtility(new(50, Y + 1), BuildingKind.AmusementPark));
        var park = w.BuildingOn(new(50, Y + 1))!;
        Assert.True(park.AccessCell >= 0);
        w.Events.Clear();
        return (w, park);
    }

    /// <summary>Steps until an hour of a day, which need not be a whole one.</summary>
    private static void RunTo(SimWorld w, int day, double hour)
    {
        while (w.Clock.Day < day || w.Clock.HourOfDay < hour) w.Step();
    }

    private static int VisitorCars(SimWorld w)
    {
        var views = new List<VehicleView>();
        w.SnapshotVehicles(views);
        return views.Count(v => v.Kind == SimWorld.KindVisitor);
    }

    [Fact]
    public void Booking_TakesTheFeeAtOnce_AndIsRefusedWithItsReason()
    {
        var w = MallTown.Create(homes: 8, factories: 4);
        var today = w.Clock.Day;
        Assert.Empty(w.EventVenues(EventKind.Concert));
        Assert.Equal(BookRefusal.NoVenue, w.CanBook(new(EventKind.Concert, EventSize.Small, 0, today + 2))); // building 0 is no amusement park
        Assert.Equal(BookRefusal.NoVenue, w.CanBook(new(EventKind.Concert, EventSize.Small, 9_999, today + 2)));
        Assert.Equal(BookRefusal.NoVenue, w.CanBook(new(EventKind.Election, EventSize.Small, -1, today + 2)));

        Assert.True(w.PlaceUtility(new(50, Y + 1), BuildingKind.AmusementPark));
        Assert.True(w.PlaceUtility(new(46, Y + 1), BuildingKind.ElementarySchool));
        var park = w.BuildingOn(new(50, Y + 1))!.Id;
        Assert.Equal([park], w.EventVenues(EventKind.Concert).Select(b => b.Id));
        Assert.Equal(BookRefusal.NoVenue, w.CanBook(new(EventKind.Sports, EventSize.Small, park, today + 5))); // a match wants a sports park
        Assert.Equal(BookRefusal.TooSoon, w.CanBook(new(EventKind.Concert, EventSize.Small, park, today + 1)));
        Assert.Equal(BookRefusal.None, w.CanBook(new(EventKind.Concert, EventSize.Small, park, today + 2)));
        Assert.Equal(BookRefusal.None, w.CanBook(new(EventKind.Election, EventSize.Small, -1, today + 3)));

        w.Events.Clear();
        w.Budget.Money = 37_499;
        Assert.Equal(BookRefusal.NoMoney, w.CanBook(new(EventKind.Concert, EventSize.Small, park, today + 2)));
        new BookEvent(EventKind.Concert, EventSize.Small, park, today + 2).Apply(w);
        Assert.Equal([SimEvent.NotEnoughMoney], w.Events);
        Assert.Equal(37_499, w.Budget.Money);
        Assert.Empty(w.Bookings.Booked);

        w.Events.Clear();
        w.Budget.Money = 42_500;
        new BookEvent(EventKind.Concert, EventSize.Small, park, today + 2).Apply(w);
        Assert.Equal([SimEvent.EventBooked], w.Events);
        Assert.Equal(5_000, w.Budget.Money);
        Assert.Equal([new Booking(EventKind.Concert, EventSize.Small, park, today + 2)], w.Bookings.Booked);

        w.Events.Clear();
        w.Budget.Money = 1_000_000;
        new BookEvent(EventKind.Election, EventSize.Large, 123, today + 2).Apply(w); // the same day
        new BookEvent(EventKind.Concert, EventSize.Large, park, today + 5).Apply(w); // too soon after the other concert
        Assert.Equal([SimEvent.Invalid, SimEvent.Invalid], w.Events);
        Assert.Equal(1_000_000, w.Budget.Money);
        // an election has neither a size nor a place of its own, whatever is asked for
        new BookEvent(EventKind.Election, EventSize.Large, 123, today + 3).Apply(w);
        Assert.Equal(new Booking(EventKind.Election, EventSize.Small, -1, today + 3), w.Bookings.On(today + 3));
        Assert.Equal(998_000, w.Budget.Money);
    }

    [Fact]
    public void VenueDemolishedBeforeTheDay_CancelsWithoutRefund()
    {
        var (w, park) = ParkTown(homes: 8);
        w.Budget.Money = 122_500;
        Assert.True(w.BookEvent(EventKind.Concert, EventSize.Small, park.Id, w.Clock.Day + 2));
        Assert.Equal(85_000, w.Budget.Money);
        Assert.True(w.Bulldoze(park.Cell, park.Cell));
        Assert.Empty(w.Bookings.Booked);
        // the fee of 37,500 does not come back: pulling the park down costs, if anything
        Assert.InRange(w.Budget.Money, 70_001, 85_000);
        Assert.Equal(BookRefusal.NoVenue, w.CanBook(new(EventKind.Concert, EventSize.Small, park.Id, w.Clock.Day + 2)));
    }

    [Fact]
    public void SmoothTown_SmallConcert_SellsOut_PaysAtOnce_AndSurvivesASave()
    {
        var (w, park) = ParkTown();
        Assert.True(w.Population >= 2_000 / 5, $"population {w.Population}");
        // smooth means the park has a road of its own to the edge of the map: by the highway alone, four hundred cars of guests
        // meet the evening traffic at the town's only junction and the last of them are late
        w.PlaceRoad(new(46, MallTown.Y - 1), new(46, 0), 4);
        var day = w.Clock.Day + 1;
        w.Bookings.Book(new(EventKind.Concert, EventSize.Small, park.Id, day)); // without the two days' notice, to save the test a day

        RunTo(w, day, 15.9);
        Assert.Equal((new Booking(EventKind.Concert, EventSize.Small, park.Id, day), 2_000, 0), (w.Crowd.Running, w.Crowd.Planned, w.Crowd.Admitted));

        // a quarter to six: people are coming in, some have yet to set out, and what was paid is the city's already
        RunTo(w, day, 17.75);
        Assert.InRange(w.Crowd.Admitted, 500, 2_000);
        Assert.Equal(w.Crowd.Admitted * 20L, w.Budget.EventsToday);
        var atSave = w.Crowd.Admitted;
        var loaded = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal((w.Crowd.Running, w.Crowd.Planned, w.Crowd.Admitted, w.Crowd.Income), (loaded.Crowd.Running, loaded.Crowd.Planned, loaded.Crowd.Admitted, loaded.Crowd.Income));
        Assert.Equal((w.Budget.EventsToday, w.Budget.Money), (loaded.Budget.EventsToday, loaded.Budget.Money));
        Assert.Equal(w.Bookings.Booked, loaded.Bookings.Booked);

        RunTo(w, day, 21);
        Assert.Equal((2_000, 0, 40_000L), (w.Crowd.Admitted, w.Crowd.Missed, w.Budget.EventsToday));
        var before = VisitorCars(w);
        // everybody has set off within half an hour; how many are on the road by then is up to how fast the one car park lets them out
        RunTo(w, day, 22.5);
        Assert.Equal(2_000, w.GuestsSentHome);
        Assert.True(VisitorCars(w) > before + 20, $"{before} cars of guests at nine, {VisitorCars(w)} after the show");

        w.Events.Clear();
        RunTo(w, day + 1, 0.1);
        Assert.Null(w.Crowd.Running);
        Assert.Empty(w.Bookings.Booked);
        Assert.Equal(new EventReport(EventKind.Concert, EventSize.Small, day, Planned: 2_000, Admitted: 2_000, Missed: 0, Income: 40_000, Fee: 37_500), w.Bookings.Recent[0]);
        Assert.Equal((40_000L, 0L), (w.Budget.LastEvents, w.Budget.EventsToday));
        Assert.Contains(SimEvent.EventOver, w.Events);

        // the city that was loaded in the middle of it carries on to the end as well
        RunTo(loaded, day + 1, 0.1);
        // whoever was on the road when it was saved never arrives, the others still do
        Assert.InRange(loaded.Bookings.Recent[0].Admitted, atSave + 1, 1_999);
        Assert.Equal(loaded.Bookings.Recent[0].Income, loaded.Budget.LastEvents);
        var again = SimWorld.Restore(SaveGame.Capture(loaded));
        Assert.Equal(loaded.Bookings.Recent, again.Bookings.Recent);
        Assert.Equal(loaded.Budget.LastEvents, again.Budget.LastEvents);
    }

    [Fact]
    public void Election_HomesBesideASchool_VoteWithoutACarOnTheRoad()
    {
        var w = MallTown.Create(homes: 16, factories: 8);
        Assert.True(w.PlaceUtility(new(38, Y + 1), BuildingKind.ElementarySchool));
        var homes = w.Buildings.Where(b => b is { Zone: ZoneType.Residential, Abandoned: false, Occupants: > 0 }).ToList();
        Assert.All(homes, b => Assert.True(w.ElementaryNear(b!.Cell)));
        var voters = homes.Sum(b => b!.Occupants * 6 / 10);
        var day = w.Clock.Day + 1;
        w.Bookings.Book(new(EventKind.Election, EventSize.Small, -1, day));

        RunTo(w, day, 7.9);
        Assert.Equal((voters, 0), (w.Crowd.Planned, w.Crowd.Admitted));
        var cars = 0;
        while (w.Clock.HourOfDay < 16.1)
        {
            w.Run(500);
            cars = Math.Max(cars, VisitorCars(w));
        }
        Assert.Equal(0, cars);
        Assert.Equal((voters, voters * 2L), (w.Crowd.Admitted, w.Budget.EventsToday));
        RunTo(w, day + 1, 0.1);
        Assert.Equal(new EventReport(EventKind.Election, EventSize.Small, day, voters, voters, 0, voters * 2L, 2_000), w.Bookings.Recent[0]);
    }

    [Fact]
    public void ShowOver_WhoeverIsStillOnTheWayTurnsBack_AndPaysNothing()
    {
        var (w, park) = ParkTown();
        var day = w.Clock.Day + 1;
        w.Bookings.Book(new(EventKind.Concert, EventSize.Large, park.Id, day));
        int Coming() => w.Traffic.Cars.Count(c => c.Kind == SimWorld.KindVisitor && c.Dest == park.AccessCell && c.Pull != Pull.In);

        RunTo(w, day, 21.9);
        Assert.True(Coming() > 0, "nobody was late: the test proves nothing");
        var admitted = w.Crowd.Admitted;

        RunTo(w, day, 22.1);
        Assert.Equal(0, Coming());
        // nor does anybody who was waiting for company set out for it after all
        RunTo(w, day, 22.5);
        Assert.Equal(0, Coming());
        RunTo(w, day + 1, 0.1);
        Assert.Equal(admitted, w.Bookings.Recent[0].Admitted);
    }

    [Fact]
    public void Concert_HasShopsPayMore_ByHowManyGotIn_ForThatDayOnly()
    {
        var (w, park) = ParkTown(malls: [(47, 2)]);
        var day = w.Clock.Day + 1;
        w.Bookings.Book(new(EventKind.Concert, EventSize.Small, park.Id, day));
        RunTo(w, day + 1, 0.1);
        var report = w.Bookings.Recent[0];
        long Paid() => w.Buildings.Where(b => b is { Zone: ZoneType.Commercial, Kind: BuildingKind.Zoned }).Sum(b => b!.TaxPaid);
        var boost = EventSpecs.ShopBoost(report.Kind, report.Size, report.Admitted, report.Planned);
        Assert.True(report.Admitted > 0 && report.Trade > 0, $"{report}");
        Assert.Equal(Paid() * (1 - 1 / boost), report.Trade, 2.0);

        var onTheDay = Paid();
        RunTo(w, day + 2, 0.1);
        Assert.Single(w.Bookings.Recent);
        Assert.True(Paid() < onTheDay, $"{Paid()} the day after, {onTheDay} on the day");
    }

    [Fact]
    public void TownWithNoWayIn_HoldsAnEmptyConcert_AndCarriesOn()
    {
        var w = SimWorld.CreateEmpty(5);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(new(30, 80), new(60, 80), 2));
        Assert.True(w.PlaceUtility(new(40, 81), BuildingKind.AmusementPark));
        var park = w.BuildingOn(new(40, 81))!;
        var day = w.Clock.Day + 1;
        w.Bookings.Book(new(EventKind.Concert, EventSize.Small, park.Id, day));
        RunTo(w, day + 1, 0.1);
        Assert.Equal(new EventReport(EventKind.Concert, EventSize.Small, day, Planned: 1_600, Admitted: 0, Missed: 1_600, Income: 0, Fee: 37_500), w.Bookings.Recent[0]);
        Assert.Equal(0, w.Budget.LastEvents);
    }

    [Fact]
    public void VenueDemolishedDuringTheShow_EverybodyGoesHome_AndNothingBreaks()
    {
        var (w, park) = ParkTown(homes: 16);
        var day = w.Clock.Day + 1;
        w.Bookings.Book(new(EventKind.Concert, EventSize.Small, park.Id, day));
        RunTo(w, day, 18);
        var inside = w.Crowd.Admitted;
        Assert.True(inside > 0);
        Assert.True(w.Bulldoze(park.Cell, park.Cell));
        Assert.Equal(inside, w.GuestsSentHome); // those inside leave at once
        // the lot stays empty: whoever was on the way turns round where the gate was, and drives home from there
        RunTo(w, day, 23.8);
        var turnedRound = w.Crowd.Missed;
        Assert.True(turnedRound > 0);
        Assert.Equal(inside + turnedRound, w.GuestsSentHome);
        RunTo(w, day + 1, 0.1);
        var report = w.Bookings.Recent[0];
        Assert.Equal((inside, report.Planned - inside), (report.Admitted, report.Missed));
        Assert.Equal(inside * 20L, w.Budget.LastEvents);
    }

    [Fact]
    public void AGuestOfNoEvent_OnTheMetroOrDrivingOn_IsNobodyTheResidentsKnow()
    {
        var w = MallTown.Create(homes: 8, factories: 4, metro: true);
        Int2 a = new(36, Y - 2), b = new(86, Y - 2);
        int from = w.BuildingOn(a)!.Id, to = w.BuildingOn(b)!.Id;
        int door = w.BuildingOn(a)!.AccessCell, far = w.BuildingOn(b)!.AccessCell;
        var states = w.People.State.ToArray();
        const int guest = ~7; // below zero, as every guest's trip is

        // rides to the end of the line: nobody is at a gate to meet them, and no resident is taken for them
        w.StartMetroTrip(guest, door, far, from, to, w.Clock.PhysicsSeconds);
        Assert.Equal(1, w.MetroTripsInProgress);
        Assert.True(w.RunUntil(() => w.MetroTripsInProgress == 0, 40_000));
        Assert.Equal(0, w.MetroRidersGaveUp);

        // waits on a platform that is taken away: drives on, in a car of the guests' kind
        w.StartMetroTrip(guest, door, far, from, to, w.Clock.PhysicsSeconds);
        var driving = w.PeopleInCars + w.WaitingForCompany;
        w.Budget.Money = 10_000_000;
        Assert.True(w.Bulldoze(a, a));
        Assert.True(w.RunUntil(() => w.PeopleInCars + w.WaitingForCompany > driving, 2_000));
        var seen = false;
        for (var i = 0; i < 3_000; i++)
        {
            w.Step();
            if (i % 50 == 0) seen |= VisitorCars(w) > 0;
        }
        Assert.True(seen);
        Assert.Equal(states.Length, w.People.State.Length);
    }

    // ---- beside the outings of design section 28 ----

    /// <summary>A town with neither mall nor park but an amusement park far from its homes, which holds a small concert on Saturday. Run once, to Sunday.</summary>
    private static readonly Lazy<(SimWorld w, Building park, Dictionary<int, int> wentIn)> ConcertSaturday = new(() =>
    {
        var w = MallTown.Create(homes: 16, factories: 8);
        Assert.True(w.PlaceUtility(new(104, Y + 1), BuildingKind.AmusementPark));
        var park = w.BuildingOn(new(104, Y + 1))!;
        new BookEvent(EventKind.Concert, EventSize.Small, park.Id, 5).Apply(w);
        Assert.Equal(park.Id, w.Bookings.On(5)?.Venue);
        RunTo(w, 5, 23.9);
        var wentIn = w.Buildings.Where(b => b is { Zone: ZoneType.Residential }).ToDictionary(b => b!.Id, b => w.Crowd.WentOutFrom(b!.Id));
        RunTo(w, 6, 0.05);
        return (w, park, wentIn);
    });

    [Fact]
    public void OnTheDay_TheVenueTakesNoOrdinaryVisitors()
    {
        var (w, park, _) = ConcertSaturday.Value;
        Assert.Equal(0, park.VisitorsYesterday);
        Assert.Equal(0, w.Budget.LastTickets);
        Assert.True(w.Budget.LastEvents > 0, "the concert itself took place");
    }

    [Fact]
    public void ConcertGoers_CountAsOut()
    {
        var (w, _, wentIn) = ConcertSaturday.Value;
        var homes = w.Buildings.Where(b => b is { Zone: ZoneType.Residential, Abandoned: false, Occupants: > 0 } && wentIn.GetValueOrDefault(b.Id) > 0).ToList();
        Assert.NotEmpty(homes);
        // nothing else got anybody out: no mall, and the only park was taken
        Assert.All(homes, h => Assert.Equal(Math.Min(1f, wentIn[h!.Id] / (float)h.Occupants), h.OutShareYesterday, 2));
    }
}
