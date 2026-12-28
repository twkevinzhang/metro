namespace OpenCity.Sim.Tests;

public class CrowdTests
{
    private const int Venue = 7, Day = 12;

    /// <summary>A crowd, a clock to set and a list of everything the crowd asked for.</summary>
    private sealed class Hall
    {
        public readonly SimClock Clock = new();
        public readonly List<EventEvent> Events = [];
        public readonly Crowd Crowd;

        public Hall(int carFreePercent = 30) => Crowd = new Crowd(Clock, carFreePercent, Events.Add);

        public void At(int minute, int day = Day) => Clock.Tick = (day * 1440L + minute) * SimClock.TicksPerGameMinute - 18_000;

        /// <summary>Lives through the minutes from one to another, the last one not included.</summary>
        public void Run(int from, int to)
        {
            for (var m = from; m < to; m++)
            {
                At(m);
                Crowd.Minute(m);
            }
        }

        public List<GuestSetsOut> SetOut => [.. Events.OfType<GuestSetsOut>()];
        public List<GuestGoesHome> WentHome => [.. Events.OfType<GuestGoesHome>()];
        public long Paid => Events.OfType<Paid>().Sum(p => (long)p.Amount);

        /// <summary>Everybody who has set out gets there this minute.</summary>
        public void AllArrive()
        {
            foreach (var g in SetOut) Crowd.Arrived(g.Guest, failed: false);
        }
    }

    private static Booking Concert(EventSize size = EventSize.Small) => new(EventKind.Concert, size, Venue, Day);
    private static Booking Election() => new(EventKind.Election, EventSize.Small, -1, Day);
    private static HomeGuests Home(int id, int people, int venue = Venue, bool walks = false) => new(id, people, venue, walks);

    [Fact]
    public void SmallConcert_IsOneInFiveFromTheCity_AndTheRestFromOutside()
    {
        var h = new Hall();
        h.Crowd.Open(Concert(), [Home(1, 3_000), Home(2, 1_000)]);
        Assert.Equal((Concert(), 2_000, 0, 0, 0L), (h.Crowd.Running, h.Crowd.Planned, h.Crowd.Admitted, h.Crowd.Missed, h.Crowd.Income));
        h.Run(0, 1440);
        var out_ = h.SetOut;
        Assert.Equal(2_000, out_.Count);
        Assert.Equal((1_600, 300, 100), (out_.Count(g => g.Home == -1), out_.Count(g => g.Home == 1), out_.Count(g => g.Home == 2)));
        Assert.All(out_, g => Assert.Equal(Venue, g.Venue));
        Assert.Equal(2_000, out_.Select(g => g.Guest).Distinct().Count());
    }

    [Fact]
    public void Citizens_AreSharedOutByWhoLivesThere_ToTheLastOne()
    {
        var h = new Hall();
        h.Crowd.Open(new(EventKind.Sports, EventSize.Medium, Venue, Day), [Home(1, 10_000), Home(2, 10_000), Home(3, 10_010)]);
        h.Run(0, 1440);
        var by = h.SetOut.Where(g => g.Home >= 0).GroupBy(g => g.Home).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(2_000, by.Values.Sum()); // half of 4,000
        Assert.True(by.Values.Max() - by.Values.Min() <= 1);
        Assert.True(by[3] >= by[1]);
    }

    [Fact]
    public void ATownTooSmall_SendsWhoeverLivesThere_AndNoMoreComeFromOutsideForIt()
    {
        var h = new Hall();
        h.Crowd.Open(Concert(), [Home(1, 90), Home(2, 10)]);
        Assert.Equal(1_700, h.Crowd.Planned);
        h.Run(0, 1440);
        Assert.Equal((1_600, 90, 10), (h.SetOut.Count(g => g.Home == -1), h.SetOut.Count(g => g.Home == 1), h.SetOut.Count(g => g.Home == 2)));
    }

    [Fact]
    public void HomesWithNoWayThere_StayHome_AndACityWithoutHomesStillHasItsOutsiders()
    {
        var h = new Hall();
        h.Crowd.Open(Concert(), [Home(1, 5_000, venue: -1), Home(2, 5_000)]);
        h.Run(0, 1440);
        Assert.Equal((0, 400), (h.SetOut.Count(g => g.Home == 1), h.SetOut.Count(g => g.Home == 2)));

        h = new Hall();
        h.Crowd.Open(Concert(), []);
        Assert.Equal(1_600, h.Crowd.Planned);
        h.Run(0, 1440);
        Assert.Equal(1_600, h.SetOut.Count);
    }

    [Fact]
    public void Guests_SetOutFromAnHourBeforeTheDoorsOpen_ToHalfAnHourBeforeTheyClose()
    {
        var h = new Hall();
        h.Crowd.Open(Concert(), []);
        h.Run(0, 960);
        Assert.Empty(h.Events);
        h.Run(960, 1110);
        Assert.Equal(1_600, h.SetOut.Count);
        h.Events.Clear();
        h.Run(960, 990); // nobody sets out twice
        Assert.Empty(h.Events);
    }

    [Fact]
    public void Guests_ComeEvenlyOverThatTime()
    {
        var h = new Hall();
        h.Crowd.Open(Concert(), []);
        for (var quarter = 0; quarter < 10; quarter++)
        {
            h.Events.Clear();
            h.Run(960 + quarter * 15, 975 + quarter * 15);
            Assert.InRange(h.SetOut.Count, 130, 190); // 160 each
        }
    }

    [Fact]
    public void ThreeInTen_HaveNoCar()
    {
        var h = new Hall(carFreePercent: 30);
        h.Crowd.Open(Concert(), []);
        h.Run(0, 1440);
        Assert.InRange(h.SetOut.Count(g => g.CarFree), 430, 530); // 480 of 1,600
    }

    [Fact]
    public void InTime_Pays_Late_IsTurnedRound()
    {
        var h = new Hall();
        h.Crowd.Open(Concert(), [Home(1, 5_000)]);
        h.Run(0, 1139);
        var guests = h.SetOut;
        h.Events.Clear();

        h.At(1139);
        h.Crowd.Arrived(guests[0].Guest, failed: false);
        Assert.Equal((1, 0, 20L), (h.Crowd.Admitted, h.Crowd.Missed, h.Crowd.Income));
        Assert.Equal([new Paid(Venue, 20)], h.Events);

        h.At(1140);
        h.Crowd.Arrived(guests[1].Guest, failed: false);
        Assert.Equal((1, 1, 20L), (h.Crowd.Admitted, h.Crowd.Missed, h.Crowd.Income));
        Assert.Equal(new GuestGoesHome(guests[1].Guest, Venue, guests[1].Home, guests[1].CarFree), h.Events[^1]);
    }

    [Fact]
    public void ArrivingTwice_PaysOnce_AndStrangersAreNobody()
    {
        var h = new Hall();
        h.Crowd.Open(Concert(), []);
        h.Run(0, 1100);
        var guest = h.SetOut[0].Guest;
        h.Crowd.Arrived(guest, failed: false);
        h.Crowd.Arrived(guest, failed: false);
        h.Crowd.Arrived(999_999, failed: false);
        h.Crowd.Arrived(-5, failed: false);
        Assert.Equal((1, 0, 20L), (h.Crowd.Admitted, h.Crowd.Missed, h.Crowd.Income));
    }

    [Fact]
    public void ATripThatFailed_IsMissed_AndNobodyIsSentHome()
    {
        var h = new Hall();
        h.Crowd.Open(Concert(), []);
        h.Run(0, 1100);
        var guest = h.SetOut[0].Guest;
        h.Events.Clear();
        h.Crowd.Arrived(guest, failed: true);
        Assert.Equal((0, 1), (h.Crowd.Admitted, h.Crowd.Missed));
        Assert.Empty(h.Events);
    }

    [Fact]
    public void EveryoneLeaves_WithinHalfAnHourOfTheEnd_FewAtATime()
    {
        var h = new Hall();
        h.Crowd.Open(Concert(), [Home(1, 5_000)]);
        h.Run(0, 1120);
        h.AllArrive();
        var inside = h.Crowd.Admitted;
        Assert.True(inside > 1_800);
        h.Run(1120, 1320);
        Assert.Empty(h.WentHome);

        h.Events.Clear();
        h.Run(1320, 1335);
        Assert.InRange(h.WentHome.Count, inside / 2 - 40, inside / 2 + 40);
        h.Run(1335, 1350);
        Assert.Equal(inside, h.WentHome.Count);
        Assert.Equal(inside, h.WentHome.Select(g => g.Guest).Distinct().Count());
        Assert.Contains(h.WentHome, g => g.Home == 1);
        Assert.Contains(h.WentHome, g => g.Home == -1);
        h.Events.Clear();
        h.Run(1350, 1440);
        Assert.Empty(h.Events);
    }

    [Fact]
    public void CitizensWhoGotIn_CountAsOutForTheirHome()
    {
        var h = new Hall();
        h.Crowd.Open(Concert(), [Home(1, 3_000), Home(2, 1_000)]);
        h.Run(0, 1120);
        var fromOne = h.SetOut.Where(g => g.Home == 1).Take(5).ToList();
        foreach (var g in fromOne) h.Crowd.Arrived(g.Guest, failed: false);
        h.Crowd.Arrived(h.SetOut.First(g => g.Home == 2).Guest, failed: true);
        Assert.Equal((5, 0, 0), (h.Crowd.WentOutFrom(1), h.Crowd.WentOutFrom(2), h.Crowd.WentOutFrom(99)));
    }

    [Fact]
    public void Election_SixInTenVote_WalkersPayWithoutATrip_TheRestGoThereAndBack()
    {
        var h = new Hall();
        h.Crowd.Open(Election(), [Home(1, 100, venue: 20, walks: true), Home(2, 51, venue: 21), Home(3, 80, venue: -1)]);
        Assert.Equal(90, h.Crowd.Planned); // 60 on foot, 30 by road; nobody from the home with no school in reach
        h.Run(0, 480);
        Assert.Empty(h.Events);

        h.Run(480, 960);
        Assert.Equal(30, h.SetOut.Count);
        Assert.All(h.SetOut, g => Assert.Equal((2, 21), (g.Home, g.Venue)));
        Assert.All(h.Events.OfType<Paid>(), p => Assert.Equal(20, p.Venue));
        Assert.Equal((60, 120L, 120L), (h.Crowd.Admitted, h.Crowd.Income, h.Paid));
        Assert.Equal((60, 0), (h.Crowd.WentOutFrom(1), h.Crowd.WentOutFrom(2)));
        Assert.Empty(h.WentHome); // those on foot make no trip back either
    }

    [Fact]
    public void Voters_StayAQuarterOfAnHour()
    {
        var h = new Hall();
        h.Crowd.Open(Election(), [Home(2, 50, venue: 21)]);
        h.Run(0, 700);
        var voter = h.SetOut[0];
        h.Events.Clear();
        h.At(700);
        h.Crowd.Arrived(voter.Guest, failed: false);
        Assert.Equal([new Paid(21, 2)], h.Events);
        h.Events.Clear();
        h.Run(700, 715);
        Assert.Empty(h.WentHome);
        h.Run(715, 716);
        Assert.Equal([new GuestGoesHome(voter.Guest, 21, 2, voter.CarFree)], h.WentHome);
        Assert.Equal(1, h.Crowd.WentOutFrom(2));
    }

    [Fact]
    public void VenueGone_SendsEveryoneHomeNow_AndLetsNobodyElseIn()
    {
        var h = new Hall();
        h.Crowd.Open(Concert(), []);
        h.Run(0, 1050);
        var guests = h.SetOut;
        for (var i = 0; i < 10; i++) h.Crowd.Arrived(guests[i].Guest, failed: false);
        h.Events.Clear();

        h.Crowd.VenueGone(Venue + 1); // some other building
        Assert.Empty(h.Events);
        h.Crowd.VenueGone(Venue);
        Assert.Equal(10, h.WentHome.Count);

        h.Events.Clear();
        h.Crowd.Arrived(guests[10].Guest, failed: false); // was on the way: turned round at the gap in the fence
        Assert.Equal((10, 1), (h.Crowd.Admitted, h.Crowd.Missed));
        Assert.Single(h.WentHome);
        h.Events.Clear();
        h.Run(1050, 1440); // nobody else sets out, and nobody is left to leave at the end
        Assert.IsType<LatecomersTurnBack>(Assert.Single(h.Events));
    }

    [Fact]
    public void Close_CountsWhoeverNeverGotInAsMissed_AndClearsTheHall()
    {
        var h = new Hall();
        h.Crowd.Open(Concert(EventSize.Medium), [Home(1, 50_000)]);
        h.Run(0, 1100);
        var guests = h.SetOut;
        for (var i = 0; i < 100; i++) h.Crowd.Arrived(guests[i].Guest, failed: false);
        h.Crowd.Arrived(guests[100].Guest, failed: true);
        h.Run(1100, 1440);

        Assert.Equal(new EventReport(EventKind.Concert, EventSize.Medium, Day, Planned: 6_000, Admitted: 100, Missed: 5_900, Income: 2_000, Fee: 112_500), h.Crowd.Close());
        Assert.Null(h.Crowd.Running);
        Assert.Equal((0, 0, 0, 0L, 0), (h.Crowd.Planned, h.Crowd.Admitted, h.Crowd.Missed, h.Crowd.Income, h.Crowd.WentOutFrom(1)));
    }

    [Fact]
    public void WithNothingOn_NothingHappens()
    {
        var h = new Hall();
        h.Run(0, 1440);
        h.Crowd.Arrived(0, failed: false);
        h.Crowd.VenueGone(Venue);
        Assert.Empty(h.Events);
        Assert.Null(h.Crowd.Running);
    }

    [Fact]
    public void SavedDuringTheShow_LoadsWithItsTakings_AndThoseStillToComeStillCome()
    {
        HomeGuests[] homes = [Home(1, 5_000)];
        var h = new Hall();
        h.Crowd.Open(Concert(), homes);
        h.Run(0, 1040);
        var early = h.SetOut;
        foreach (var g in early.Take(300)) h.Crowd.Arrived(g.Guest, failed: false);
        var saved = h.Crowd.Capture()!;
        var (admitted, income, fromHome) = (h.Crowd.Admitted, h.Crowd.Income, h.Crowd.WentOutFrom(1));
        Assert.True(fromHome > 0);

        var l = new Hall();
        l.At(1039); // the last minute the city had lived through when it was saved
        l.Crowd.Restore(saved, Concert(), homes);
        Assert.Equal((Concert(), 2_000, admitted, income, fromHome), (l.Crowd.Running, l.Crowd.Planned, l.Crowd.Admitted, l.Crowd.Income, l.Crowd.WentOutFrom(1)));
        Assert.Empty(l.Events); // nobody pays or sets out a second time

        l.Run(1040, 1440);
        Assert.Equal(2_000 - early.Count, l.SetOut.Count);
        Assert.DoesNotContain(l.SetOut, g => early.Exists(e => e.Guest == g.Guest));
        // whoever was on the way or inside when it was saved is counted as not having come back out
        Assert.Empty(l.WentHome);
        Assert.Equal(2_000 - admitted, l.Crowd.Close().Missed);
    }

    [Fact]
    public void WithNothingOn_ThereIsNothingToSave()
    {
        var h = new Hall();
        Assert.Null(h.Crowd.Capture());
    }
}
