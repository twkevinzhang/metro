using System.Text.Json.Nodes;
using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class PastDayTests
{
    private const int Mall = 50;
    private static int Y => MallTown.Y;

    /// <summary>A town with a mall late in the evening of a working day on which everybody went about their business.</summary>
    private static SimWorld Evening() => Load(LateEvening.Value);

    private static readonly Lazy<byte[]> LateEvening = new(() =>
    {
        var w = MallTown.Create(homes: 16, factories: 12, malls: (Mall, 1));
        w.BeginLeap();
        while (w.Clock.Day < 2 || w.Clock.HourOfDay < 23.5) w.Step();
        w.EndLeap();
        return Save(w);
    });

    private static byte[] Save(SimWorld w)
    {
        using var s = new MemoryStream();
        SaveGame.Save(w, s);
        return s.ToArray();
    }

    private static SimWorld Load(byte[] saved)
    {
        using var s = new MemoryStream(saved);
        return SaveGame.Load(s);
    }

    /// <summary>The factory most people came to, as if it had done well until today.</summary>
    private static Building Firm(SimWorld w)
    {
        var firm = w.Buildings.Where(b => b is { Zone: ZoneType.Industrial }).MaxBy(b => b!.ArrivalsToday)!;
        firm.Past.Clear();
        firm.LandState.BadDays = 0;
        return firm;
    }

    /// <summary>One more night on which far too few of the staff have come.</summary>
    private static void BadNight(SimWorld w, Building b)
    {
        b.DueToday = b.ArrivalsToday * 10 + 100;
        HappinessTests.ToMidnight(w);
    }

    /// <summary>One night on which those who live there took so long to work.</summary>
    private static void Night(SimWorld w, Building home, float commute)
    {
        (home.CommuteSumToday, home.CommuteCountToday) = (commute * 1000, 1000);
        HappinessTests.ToMidnight(w);
    }

    [Fact]
    public void FourBadDays_AreAllKept_AndTheFirstHasThoseWhoQuitLater()
    {
        var w = Evening();
        var firm = Firm(w);
        var (came, day) = (firm.ArrivalsToday, w.Clock.Day);
        Assert.True(came > 0);
        BadNight(w, firm);
        var first = Assert.Single(w.PastDaysOf(firm));
        Assert.Equal((day, ExitReason.Attendance, came * 10 + 100, came), (first.Day, first.Why, first.Due, first.Trips.Arrived));
        Assert.Equal(first.Due, first.Trips.Arrived + first.Trips.Late + first.NeverLeft);
        Assert.Equal(firm.Attendance, first.Attendance);
        var ways = first.Trips.Ways(TripView.Commute);
        Assert.Equal(came + first.Trips.Late, ways.ByMode.Sum());
        Assert.NotEmpty(ways.Stretches);
        Assert.NotEmpty(ways.Ends);
        for (var i = 0; i < MoveOut.Days - 1; i++) BadNight(w, firm);
        Assert.True(firm is { Abandoned: true, Occupants: 0, Exit: ExitReason.Attendance });
        var days = w.PastDaysOf(firm);
        Assert.Equal([day, day + 1, day + 2, day + 3], days.Select(d => d.Day));
        Assert.Same(first, days[0]);
        Assert.Same(ways, days[0].Trips.Ways(TripView.Commute));
        Assert.Equal(came, days[0].Trips.Arrived);
    }

    [Fact]
    public void AHome_RemembersWhoTriedToGetToWork()
    {
        var w = Evening();
        var home = w.Buildings.Where(b => b is { Zone: ZoneType.Residential }).MaxBy(b => w.Trips.Work.Count(t => t.Home == b!.Id))!;
        var went = w.Trips.Work.Count(t => t.Home == home.Id);
        Night(w, home, 60);
        var day = Assert.Single(w.PastDaysOf(home));
        Assert.Equal((ExitReason.Commute, 60f, went, 0), (day.Why, day.Commute, day.Due, day.NeverLeft));
        Assert.Equal(went, day.Trips.Arrived + day.Trips.Late);
        Assert.NotEmpty(day.Trips.Ways(TripView.Commute).Stretches);
    }

    [Fact]
    public void OneGoodDay_ForgetsThem()
    {
        var w = Evening();
        var home = w.Buildings.First(b => b is { Zone: ZoneType.Residential, Occupants: > 0 })!;
        Night(w, home, 40);
        Night(w, home, 41);
        Assert.Equal([40f, 41f], home.Past.Select(d => d.Commute));
        Night(w, home, 20);
        Assert.Empty(home.Past);
    }

    [Fact]
    public void ComingBack_ForgetsThem_AndSoDoesPullingItDown()
    {
        var w = Evening();
        w.Budget.Money = 1_000_000;
        var firm = Firm(w);
        for (var i = 0; i < MoveOut.Days; i++) BadNight(w, firm);
        Assert.True(firm.Abandoned);
        Assert.Equal(MoveOut.Days, firm.Past.Count);
        for (var i = 0; i < 12 && firm.Abandoned; i++)
        {
            foreach (var b in w.Buildings)
                if (b is { Zone: ZoneType.Industrial }) (b.DueToday, b.ArrivalsToday) = (10, 10);
            HappinessTests.ToMidnight(w);
        }
        Assert.False(firm.Abandoned);
        Assert.Empty(firm.Past);

        BadNight(w, firm);
        var (id, cell) = (firm.Id, firm.Cell);
        w.Bulldoze(cell, cell);
        Assert.DoesNotContain(w.Trips.Work, t => t.Job == id);
        Assert.DoesNotContain(w.Trips.HaulsYesterday, t => t.From == id || t.To == id);
        var next = MallTown.Grow(w, cell, ZoneType.Industrial, 1);
        Assert.Equal(id, next.Id);
        Assert.Empty(w.PastDaysOf(next));
    }

    [Fact]
    public void RoadsPulledDownLater_ChangeNothingInTheRecord()
    {
        var w = Evening();
        w.Budget.Money = 1_000_000;
        var firm = Firm(w);
        BadNight(w, firm);
        var before = w.PastDaysOf(firm)[0].Trips.Ways(TripView.Commute).Stretches.ToArray();
        w.Bulldoze(new(40, Y), new(44, Y));
        Assert.Equal(before, w.PastDaysOf(firm)[0].Trips.Ways(TripView.Commute).Stretches);
    }

    [Fact]
    public void AnEndThatIsGone_StillCounts()
    {
        var w = Evening();
        w.Budget.Money = 1_000_000;
        var firm = Firm(w);
        var trips = w.Trips.Work.Count(t => t.Job == firm.Id);
        var home = w.Buildings[w.Trips.Work.First(t => t.Job == firm.Id && t.Home >= 0).Home]!;
        w.Bulldoze(home.Cell, home.Cell);
        BadNight(w, firm);
        var day = w.PastDaysOf(firm)[0];
        Assert.Equal(trips, day.Trips.Arrived + day.Trips.Late);
        Assert.True(day.Trips.Ways(TripView.Commute).ByMode.Sum() < trips);
        Assert.DoesNotContain(Grid.Index(home.Cell), day.Trips.Ways(TripView.Commute).Ends);
    }

    [Fact]
    public void AMallThatIsShortOfStaffAndCustomers_KeepsOneRecordANight()
    {
        var w = Evening();
        var mall = w.At(Mall);
        Assert.Contains(w.Trips.Visits, v => v.Mall == mall.Id);
        (mall.Grace, mall.WeakDays, mall.OpenAllDay) = (0, 0, true);
        mall.CustomersToday = 0;
        BadNight(w, mall);
        var day = Assert.Single(w.PastDaysOf(mall));
        Assert.Equal(ExitReason.Attendance, day.Why);
        Assert.Equal(CommerceSpecs.CustomersNeeded(1), day.Needed);
        Assert.NotEmpty(day.Trips.Ways(TripView.Customers).Stretches);
    }

    [Fact]
    public void AMallShortOfCustomersAlone_KeepsTheDayToo()
    {
        var w = Evening();
        var mall = w.At(Mall);
        (mall.Grace, mall.WeakDays, mall.OpenAllDay) = (0, 0, true);
        mall.CustomersToday = 0;
        (mall.DueToday, mall.ArrivalsToday) = (10, 10);
        mall.RecentCustomers = [0, 0, 0];
        HappinessTests.ToMidnight(w);
        Assert.Equal(ExitReason.None, mall.Exit);
        Assert.Equal(ExitReason.Customers, Assert.Single(w.PastDaysOf(mall)).Why);
    }

    [Fact]
    public void TheJamsOfTheHour_ShowAlongTheWays()
    {
        var w = Evening();
        var firm = Firm(w);
        var hour = w.Trips.Work.First(t => t.Job == firm.Id && t.Way == ShopMode.Car).Hour;
        var links = Enumerable.Range(0, RoadNetwork.LinkCount).ToArray();
        w.Jams.Today.At[hour] = (links, [.. links.Select(_ => (byte)204)]);
        BadNight(w, firm);
        var stretches = w.PastDaysOf(firm)[0].Trips.Ways(TripView.Commute).Stretches;
        Assert.Contains(stretches, s => s.Mode == ShopMode.Car && Math.Abs(s.Jam - 0.8f) < 0.01f);
        Assert.All(stretches.Where(s => s.Mode == ShopMode.Walk), s => Assert.Equal(0, s.Jam));
    }

    [Fact]
    public void StretchesInARow_BecomeOne()
    {
        CommuteStretch At(float x, int people, float jam = 0) => new(ShopMode.Car, new(x, 0, 12), new(x + 24, 0, 12), people, jam);
        var joined = Strokes.Join([At(12, 3), At(60, 3), At(36, 3), At(84, 4), At(108, 4, 0.7f), At(156, 3)]).OrderBy(s => s.A.X).ToArray();
        Assert.Equal([(12f, 84f, 3), (84f, 108f, 4), (108f, 132f, 4), (156f, 180f, 3)], joined.Select(s => (s.A.X, s.B.X, s.People)));
        Assert.Equal(0.7f, joined[2].Jam, 3);
    }

    [Fact]
    public void ASave_KeepsTheTripsOfTheDay_AndTheRecords()
    {
        var w = Evening();
        var d = SaveGame.Capture(w);
        Assert.NotNull(d.Trips);
        var again = SaveGame.Capture(SimWorld.Restore(d));
        Assert.Equal(d.Trips, again.Trips);
        Assert.Equal(d.Jams, again.Jams);

        var firm = Firm(w);
        foreach (var b in w.Buildings)
            if (b is { Zone: ZoneType.Industrial }) b.DueToday = 1000;
        BadNight(w, firm);
        // nobody has looked yet and most of the ways are not laid
        Assert.Contains(w.Buildings, b => b is { Past.Count: > 0 } && b.Past[^1].Pending is not null);
        var loaded = Load(Save(w));
        var (was, now) = (w.PastDaysOf(firm)[0], loaded.PastDaysOf(loaded.Buildings[firm.Id]!)[0]);
        Assert.Equal((was.Day, was.Why, was.Due, was.NeverLeft, was.Attendance, was.Powered, was.Watered), (now.Day, now.Why, now.Due, now.NeverLeft, now.Attendance, now.Powered, now.Watered));
        Assert.Equal((was.Trips.Arrived, was.Trips.Late, was.Trips.Delivered, was.Trips.Undelivered), (now.Trips.Arrived, now.Trips.Late, now.Trips.Delivered, now.Trips.Undelivered));
        foreach (var view in SimWorld.ViewsOf(firm))
        {
            var (a, b) = (was.Trips.Ways(view), now.Trips.Ways(view));
            Assert.Equal(a.Ends, b.Ends);
            Assert.Equal(a.ByMode, b.ByMode);
            Assert.Equal(a.Stretches.Length, b.Stretches.Length);
            foreach (var (s, t) in a.Stretches.Zip(b.Stretches))
            {
                Assert.Equal((s.Mode, s.People), (t.Mode, t.People));
                Assert.InRange((s.A - t.A).Length() + (s.B - t.B).Length() + Math.Abs(s.Jam - t.Jam), 0, 1.5f);
            }
        }
    }

    [Fact]
    public void AnOldSave_HasNone()
    {
        var w = Evening();
        BadNight(w, Firm(w));
        var d = SaveGame.Capture(w);
        (d.Trips, d.Jams) = (null, null);
        foreach (var b in d.Buildings) b.Past = null;
        var old = SimWorld.Restore(d);
        Assert.All(old.Buildings, b => Assert.True(b is null || b.Past.Count == 0));
        Assert.Empty(old.Trips.Work);
        HappinessTests.ToMidnight(old);
    }

    [Fact]
    public void LayingTheWays_ChangesNothingInTheCity()
    {
        string Run(bool look)
        {
            var w = Evening();
            foreach (var b in w.Buildings)
                if (b is { Zone: ZoneType.Industrial }) b.DueToday = 1000;
            HappinessTests.ToMidnight(w);
            if (!look)
                foreach (var b in w.Buildings) b?.Past.Clear();
            for (var i = 0; i < MallTown.Day * 9 / 24; i++) w.Step();
            var d = SaveGame.Capture(w);
            foreach (var b in d.Buildings) b.Past = null;
            return System.Text.Json.JsonSerializer.Serialize(d);
        }

        Assert.Equal(Run(look: false), Run(look: true));
    }

    [Fact]
    public void EveryKindOfBuilding_HasItsViews()
    {
        TripView[] Of(ZoneType zone, IndustryKind industry = IndustryKind.None, bool low = false) => SimWorld.ViewsOf(new Building { Kind = BuildingKind.Zoned, Zone = zone, Industry = industry, Low = low });
        Assert.Equal([TripView.Commute], Of(ZoneType.Residential));
        Assert.Equal([TripView.Commute], Of(ZoneType.Commercial, low: true));
        Assert.Equal([TripView.Commute, TripView.Freight, TripView.Customers], Of(ZoneType.Commercial));
        foreach (var kind in Enum.GetValues<IndustryKind>().Where(k => k != IndustryKind.None))
            Assert.Equal(IndustrySpecs.RunsLorries(kind) ? [TripView.Commute, TripView.Freight] : [TripView.Commute], Of(ZoneType.Industrial, kind));
        Assert.Empty(SimWorld.ViewsOf(new Building { Kind = BuildingKind.PowerPlant }));
    }

    [Fact]
    public void TheWatch_ShowsTheLastDayOfAMall_AndTheRecordOfADerelictFirm()
    {
        var w = Evening();
        var (mall, firm) = (w.At(Mall), Firm(w));
        var watch = new BuildingWatch();
        watch.Follow(w, mall.Id, TripView.Commute);
        Assert.Equal(BuildingWatch.Nobody, watch.Centre); // that is for the other watch
        watch.Follow(w, mall.Id, TripView.Customers);
        Assert.Equal((mall.Id, null), (watch.Centre, watch.Day));
        Assert.True(watch.Trips!.Served > 0);
        Assert.NotEmpty(watch.Stretches);
        var version = watch.Version;
        watch.Follow(w, mall.Id, TripView.Customers);
        Assert.Equal(version, watch.Version);

        for (var i = 0; i < MoveOut.Days; i++) BadNight(w, firm);
        watch.Follow(w, firm.Id, TripView.Commute);
        Assert.Equal((MoveOut.Days, firm.Past[0]), (watch.Days.Length, watch.Day));
        Assert.NotEmpty(watch.Ends);
        watch.Index = 3;
        watch.Follow(w, firm.Id, TripView.Commute);
        Assert.Same(firm.Past[3], watch.Day);
        w.Budget.Money = 1_000_000;
        w.Bulldoze(firm.Cell, firm.Cell);
        watch.Follow(w, firm.Id, TripView.Commute);
        Assert.Equal((BuildingWatch.Nobody, 0), (watch.Centre, watch.Stretches.Count));
    }
}
