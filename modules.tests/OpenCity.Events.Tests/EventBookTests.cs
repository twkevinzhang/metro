namespace OpenCity.Sim.Tests;

public class EventBookTests
{
    private const int Today = 30; // a Wednesday
    private const int Venue = 7;
    private const long Rich = 1_000_000;

    private static Booking Concert(int day, EventSize size = EventSize.Small, int venue = Venue) => new(EventKind.Concert, size, venue, day);
    private static Booking Sports(int day, EventSize size = EventSize.Small) => new(EventKind.Sports, size, Venue, day);
    private static Booking Election(int day) => new(EventKind.Election, EventSize.Small, -1, day);

    private static EventReport Held(in Booking b) => new(b.Kind, b.Size, b.Day, Planned: 10, Admitted: 8, Missed: 2, Income: 160, Fee: EventSpecs.Fee(b.Kind, b.Size));

    [Fact]
    public void Specs_AreTheNumbersOfTheSpec()
    {
        Assert.Equal((2, 14, 7, 30, 10), (EventSpecs.BookFromDays, EventSpecs.BookToDays, EventSpecs.CooldownDays, EventSpecs.LeaveMinutes, EventSpecs.RecentEvents));
        Assert.Equal((0.6f, 15), (EventSpecs.ElectionTurnout, EventSpecs.ElectionStayMinutes));

        Assert.Equal((2_000, 6_000, 15_000), (EventSpecs.Audience(EventKind.Concert, EventSize.Small), EventSpecs.Audience(EventKind.Concert, EventSize.Medium), EventSpecs.Audience(EventKind.Concert, EventSize.Large)));
        Assert.Equal((37_500, 112_500, 250_000), (EventSpecs.Fee(EventKind.Concert, EventSize.Small), EventSpecs.Fee(EventKind.Concert, EventSize.Medium), EventSpecs.Fee(EventKind.Concert, EventSize.Large)));
        Assert.Equal((20, 0.8f, (1020, 1140), 1320),
            (EventSpecs.PerHead(EventKind.Concert), EventSpecs.OutsiderShare(EventKind.Concert), EventSpecs.Doors(EventKind.Concert), EventSpecs.EndsAt(EventKind.Concert)));

        Assert.Equal((1_500, 4_000, 10_000), (EventSpecs.Audience(EventKind.Sports, EventSize.Small), EventSpecs.Audience(EventKind.Sports, EventSize.Medium), EventSpecs.Audience(EventKind.Sports, EventSize.Large)));
        Assert.Equal((20_000, 50_000, 125_000), (EventSpecs.Fee(EventKind.Sports, EventSize.Small), EventSpecs.Fee(EventKind.Sports, EventSize.Medium), EventSpecs.Fee(EventKind.Sports, EventSize.Large)));
        Assert.Equal((12, 0.5f, (720, 840), 1020),
            (EventSpecs.PerHead(EventKind.Sports), EventSpecs.OutsiderShare(EventKind.Sports), EventSpecs.Doors(EventKind.Sports), EventSpecs.EndsAt(EventKind.Sports)));

        // an election has no size: it goes by who lives in the city
        foreach (var size in Enum.GetValues<EventSize>()) Assert.Equal((0, 2_000), (EventSpecs.Audience(EventKind.Election, size), EventSpecs.Fee(EventKind.Election, size)));
        Assert.Equal((2, 0f, (480, 960), 960),
            (EventSpecs.PerHead(EventKind.Election), EventSpecs.OutsiderShare(EventKind.Election), EventSpecs.Doors(EventKind.Election), EventSpecs.EndsAt(EventKind.Election)));
    }

    [Fact]
    public void AnEvent_CanBeBookedFromTheDayAfterTomorrow_ToTwoWeeksAhead()
    {
        var book = new EventBook();
        Assert.Equal(BookRefusal.TooSoon, book.Check(Concert(Today + 1), Today, Rich, true));
        Assert.Equal(BookRefusal.None, book.Check(Concert(Today + 2), Today, Rich, true));
        Assert.Equal(BookRefusal.None, book.Check(Concert(Today + 14), Today, Rich, true));
        Assert.Equal(BookRefusal.TooLate, book.Check(Concert(Today + 15), Today, Rich, true));
    }

    [Fact]
    public void ShopsGain_ByHowManyGotIn_AndNothingFromAnElection()
    {
        Assert.Equal((2, 3, 5), (EventSpecs.ShopBoost(EventKind.Concert, EventSize.Small), EventSpecs.ShopBoost(EventKind.Sports, EventSize.Medium), EventSpecs.ShopBoost(EventKind.Concert, EventSize.Large)));
        Assert.Equal(5, EventSpecs.ShopBoost(EventKind.Concert, EventSize.Large, 15_000, 15_000));
        Assert.Equal(3, EventSpecs.ShopBoost(EventKind.Concert, EventSize.Large, 7_500, 15_000));
        Assert.Equal(1, EventSpecs.ShopBoost(EventKind.Concert, EventSize.Large, 0, 15_000));
        Assert.Equal(1, EventSpecs.ShopBoost(EventKind.Sports, EventSize.Large, 0, 0));
        Assert.Equal(1, EventSpecs.ShopBoost(EventKind.Election, EventSize.Small, 900, 900));
    }

    [Fact]
    public void AReportFromBeforeShopsGained_StillLoads()
    {
        var book = new EventBook();
        book.Restore(new([], [], [[2, 0, 5, 2_000, 1_000, 1_000, 20_000, 15_000], [2, 0, 5, 2_000, 1_000, 1_000, 20_000, 37_500, 30_000]]));
        Assert.Equal((0L, 5_000L), (book.Recent[0].Trade, book.Recent[0].Net));
        Assert.Equal((30_000L, 12_500L), (book.Recent[1].Trade, book.Recent[1].Net));
        Assert.Equal(30_000, book.Capture().Recent[1][8]);
    }

    [Fact]
    public void TheFee_HasToBeThere()
    {
        var book = new EventBook();
        Assert.Equal(BookRefusal.NoMoney, book.Check(Concert(Today + 2, EventSize.Large), Today, 249_999, true));
        Assert.Equal(BookRefusal.None, book.Check(Concert(Today + 2, EventSize.Large), Today, 250_000, true));
        Assert.Equal(250_000, book.Book(Concert(Today + 2, EventSize.Large)));
        Assert.Equal([Concert(Today + 2, EventSize.Large)], book.Booked);
    }

    [Fact]
    public void WithoutAPlaceForIt_NothingElseMatters()
    {
        var book = new EventBook();
        Assert.Equal(BookRefusal.NoVenue, book.Check(Concert(Today + 1), Today, 0, venueFits: false));
        // the day comes before the money: a player is told what to change first
        Assert.Equal(BookRefusal.TooSoon, book.Check(Concert(Today + 1), Today, 0, true));
    }

    [Fact]
    public void Sports_OnlyAtTheWeekend()
    {
        var book = new EventBook();
        Assert.Equal(BookRefusal.None, book.Check(Sports(40), Today, Rich, true)); // day 40 is a Saturday
        Assert.Equal(BookRefusal.None, book.Check(Sports(41), Today, Rich, true));
        Assert.Equal(BookRefusal.NotWeekend, book.Check(Sports(42), Today, Rich, true));
        Assert.Equal(BookRefusal.NotWeekend, book.Check(Sports(Today + 1), Today, Rich, true)); // too soon as well, but no day would do
        Assert.Equal(BookRefusal.None, book.Check(Concert(42), Today, Rich, true));
    }

    [Fact]
    public void WhereThereAreFairs_TheirDaysAreTaken()
    {
        var book = new EventBook();
        Assert.Equal(BookRefusal.FairDay, book.Check(Concert(36), Today, Rich, true, holdsFairs: true)); // a Tuesday
        Assert.Equal(BookRefusal.None, book.Check(Concert(36), Today, Rich, true));
        Assert.Equal(BookRefusal.None, book.Check(Concert(39), Today, Rich, true, holdsFairs: true));
        Assert.Equal(BookRefusal.NotWeekend, book.Check(Sports(36), Today, Rich, true, holdsFairs: true));
    }

    [Fact]
    public void OneEventADay()
    {
        var book = new EventBook();
        book.Book(Concert(40));
        Assert.Equal(BookRefusal.DayTaken, book.Check(Sports(40), Today, Rich, true));
        Assert.Equal(BookRefusal.DayTaken, book.Check(Election(40), Today, Rich, true));
        Assert.Equal(BookRefusal.None, book.Check(Sports(41), Today, Rich, true));
        Assert.Equal(Concert(40), book.On(40));
        Assert.Null(book.On(41));
    }

    [Fact]
    public void SameKind_CoolsDownSevenDays()
    {
        var book = new EventBook();
        book.Book(Concert(20));
        book.Close(Held(Concert(20)));
        Assert.Empty(book.Booked);
        Assert.Equal(BookRefusal.CoolingDown, book.Check(Concert(26), 22, Rich, true));
        Assert.Equal(BookRefusal.None, book.Check(Concert(27), 22, Rich, true));
        Assert.Equal(BookRefusal.None, book.Check(Election(24), 22, Rich, true)); // another kind does not mind
        Assert.Equal((5, 0, 0), (book.CooldownLeft(EventKind.Concert, 22), book.CooldownLeft(EventKind.Concert, 27), book.CooldownLeft(EventKind.Election, 22)));
    }

    [Fact]
    public void SameKind_BookedAhead_KeepsSevenDaysEitherSide()
    {
        var book = new EventBook();
        book.Book(Concert(40));
        Assert.Equal(BookRefusal.CoolingDown, book.Check(Concert(34), Today, Rich, true));
        Assert.Equal(BookRefusal.None, book.Check(Concert(33), Today, Rich, true));
        Assert.Equal(BookRefusal.CoolingDown, book.Check(Concert(44), Today, Rich, true));
        Assert.Equal(BookRefusal.None, book.Check(Sports(41), Today, Rich, true));
    }

    [Fact]
    public void DemolishedVenue_LosesItsBookings_ElectionsStay()
    {
        var book = new EventBook();
        book.Book(Concert(34));
        book.Book(Concert(42, venue: 9));
        book.Book(Election(36));
        book.CancelAt(Venue);
        Assert.Equal([Election(36), Concert(42, venue: 9)], book.Booked);
        // what was cancelled was never held: nothing cools down
        Assert.Equal(BookRefusal.None, book.Check(Concert(35), Today, Rich, true));
    }

    [Fact]
    public void Booked_AreInTheOrderTheyComeUp()
    {
        var book = new EventBook();
        book.Book(Concert(42));
        book.Book(Election(33));
        book.Book(Sports(40));
        Assert.Equal([33, 40, 42], book.Booked.Select(b => b.Day));
    }

    [Fact]
    public void Recent_KeepsTheLastTen_NewestFirst()
    {
        var book = new EventBook();
        for (var day = 0; day < 12; day++)
        {
            book.Book(Election(day * 7));
            book.Close(Held(Election(day * 7)));
        }
        Assert.Equal(10, book.Recent.Count);
        Assert.Equal((77, 14), (book.Recent[0].Day, book.Recent[^1].Day));
        Assert.Equal(Held(Election(77)), book.Recent[0]);
    }

    [Fact]
    public void SaveAndLoad_KeepsBookingsCooldownsAndReports()
    {
        var book = new EventBook();
        book.Book(Concert(20, EventSize.Medium));
        book.Close(Held(Concert(20, EventSize.Medium)));
        book.Book(Sports(40, EventSize.Large));
        book.Book(Election(36));

        var loaded = new EventBook();
        loaded.Restore(book.Capture());
        Assert.Equal(book.Booked, loaded.Booked);
        Assert.Equal(book.Recent, loaded.Recent);
        Assert.Equal(BookRefusal.CoolingDown, loaded.Check(Concert(26), 22, Rich, true));
        Assert.Equal(BookRefusal.None, loaded.Check(Concert(27), 22, Rich, true));
    }

    [Fact]
    public void ACityThatNeverHeldAnything_LoadsEmpty()
    {
        var book = new EventBook();
        book.Restore(null);
        Assert.Empty(book.Booked);
        Assert.Empty(book.Recent);
        Assert.Equal(BookRefusal.None, book.Check(Concert(Today + 2), Today, Rich, true));
    }
}
