namespace OpenCity.Sim.Tests;

/// <summary>People from outside the map: how many come to a mall, and what becomes of them there.</summary>
public class OutsideShoppersTests
{
    private sealed class Outside
    {
        public readonly ShopTown Town = new();
        public readonly SimClock Clock = new();
        public readonly List<OutsideShopperEvent> Told = [];
        public readonly OutsideShoppers People;

        public Outside() => People = new(Town, new States(Town), Clock, (from, to, share) => from + (int)(share * (to - from)), Told.Add);

        public void At(int minute) => Clock.Tick = ((minute - 360 + 1440) % 1440) * SimClock.TicksPerGameMinute;

        /// <summary>Everybody who is to come today sets out at once.</summary>
        public int[] AllSetOut()
        {
            for (var m = 0; m < 1440; m++) People.Minute(m);
            return [.. Told.OfType<OutsiderSetsOut>().Where(e => !e.Home).Select(e => e.Shopper)];
        }

        public int WentHome => Told.OfType<OutsiderSetsOut>().Count(e => e.Home);
    }

    private sealed class States(ShopTown t) : IReadOnlyList<MallState?>
    {
        public int Count => t.All.Count;
        public MallState? this[int id] => t.All[id]?.State;
        public IEnumerator<MallState?> GetEnumerator() => t.All.Select(p => p?.State).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static (Outside, int Mall) Planned(byte level = 3, float minutes = 10, int stock = 1000)
    {
        var o = new Outside();
        var mall = o.Town.AddMall(50, level, stock);
        o.People.Measured(mall, minutes);
        o.People.PlanDay([mall], 1);
        return (o, mall);
    }

    [Theory]
    [InlineData(1, 10, 5)]
    [InlineData(3, 18, 100)]
    [InlineData(3, 31.5f, 50)]
    [InlineData(3, 45, 0)]
    [InlineData(3, float.PositiveInfinity, 0)]
    public void AsManyComeAsItNeeds_FewerFromFurtherAway(byte level, float minutes, int come) =>
        Assert.Equal(come, Planned(level, minutes).Item1.AllSetOut().Length);

    // ---- by air ----

    private static (Outside, int[] Malls) Airport(int seats, params float[] minutes)
    {
        var o = new Outside();
        int[] malls = [.. minutes.Select((m, i) =>
        {
            var mall = o.Town.AddMall(50 + 10 * i, 3);
            o.People.MeasuredFlight(mall, m);
            return mall;
        })];
        o.People.Flying = true;
        o.People.PlanDay(malls, 1, seats);
        return (o, malls);
    }

    [Theory]
    [InlineData(5000, 100, 50, 0)]
    [InlineData(90, 60, 30, 0)]
    [InlineData(1, 0, 1, 0)]
    [InlineData(0, 0, 0, 0)]
    public void AsManyFlyInAsThereAreSeats_EachMallGetsItsShare(int seats, int near, int half, int far)
    {
        var (o, malls) = Airport(seats, 18, 31.5f, 45);
        Assert.Equal([near, half, far], malls.Select(m => o.Town[m].FlownPlanned));
        Assert.Equal(near + half, o.People.StillToLand);
        Assert.Equal(near + half, o.AllSetOut().Length);
        Assert.Equal(0, o.People.StillToLand);
    }

    [Fact]
    public void TheyLandEvenlyBetweenTenAndEight_AndGoBackTheSameWay()
    {
        var (o, malls) = Airport(5000, 10);
        var s = o.Town[malls[0]];
        for (var m = 0; m < 1440; m++)
        {
            o.People.Minute(m);
            if (m == 599) Assert.Empty(o.Told);
            if (m == 899) Assert.InRange(o.Told.Count, 45, 55);
            if (m == 1199) Assert.Equal(100, o.Told.Count);
        }
        Assert.All(o.Told.OfType<OutsiderSetsOut>(), e => Assert.True(e.Flown));
        o.People.GoesBy(0, ShopMode.Metro);
        o.People.TripEnded(0, failed: false);
        Assert.Equal((1, 1), (s.Flown, s.OutsideBy[(int)ShopMode.Metro]));
        s.Stock = 0;
        o.People.TripEnded(1, failed: false);
        Assert.Equal((1, true), (s.Flown, o.Told.OfType<OutsiderSetsOut>().Last() is { Home: true, Flown: true }));
        var back = new MallState();
        back.Restore(s.Capture(), 3);
        Assert.Equal((100, 1, 10f), (back.FlownPlanned, back.Flown, back.FlightMinutes));
        o.Town.Malls.CloseDay(malls[0]);
        Assert.Equal(0, s.Flown);
    }

    [Fact]
    public void WhileNoPlanesLand_NobodyComes()
    {
        var (o, _) = Airport(5000, 10);
        o.People.Flying = false;
        Assert.Empty(o.AllSetOut());
        Assert.Equal(0, o.People.StillToLand);
    }

    [Fact]
    public void NobodyComesBeforeTheWayIsKnown_OrToAMallThatIsClosed()
    {
        var o = new Outside();
        int fresh = o.Town.AddMall(50, 3), dark = o.Town.AddMall(60, 3);
        o.People.Measured(dark, 10);
        o.Town.All[dark]!.Dark = true;
        o.People.PlanDay([fresh, dark], 1);
        Assert.Empty(o.AllSetOut());
    }

    [Fact]
    public void TheyComeInTime_AndThoseDueBeforeALoadDoNotComeAgain()
    {
        var (o, mall) = Planned();
        for (var m = 0; m < 1440; m++)
        {
            o.People.Minute(m);
            if (m == Shared.ShopFromMinute - 1) Assert.Empty(o.Told);
            if (m == Shared.ShopToMinute - 45) Assert.Equal(100, o.Told.Count);
        }
        var late = new Outside();
        late.Town.AddMall(50, 3);
        late.Town[0].Restore(o.Town[mall].Capture(), 3);
        late.People.Schedule([0], 1, fromMinute: 900);
        Assert.InRange(late.AllSetOut().Length, 1, 99);
    }

    [Fact]
    public void AFullMallTakesThemToo_AndCountsThemAmongItsCustomers()
    {
        var (o, mall) = Planned(level: 1);
        var s = o.Town[mall];
        (s.CustomersBound, s.CustomersToday, s.OpenAllDay) = (25, 25, true);
        foreach (var who in o.AllSetOut())
        {
            o.People.GoesBy(who, ShopMode.Bus);
            o.People.TripEnded(who, failed: false);
        }
        Assert.Equal((25, 25, 5, 995), (s.CustomersBound, s.CustomersToday, s.OutsideBy[(int)ShopMode.Bus], s.Stock));
        Assert.True(o.Town.Malls.CloseDay(mall));
        Assert.Equal([30], s.RecentCustomers);
        Assert.Equal((0, 5), (s.OutsideBy.Sum(), s.OutsideByYesterday.Sum()));
    }

    [Fact]
    public void TheyStayForAWhile_UnlessThereIsNothingToBuy()
    {
        var (o, mall) = Planned(level: 1, stock: 1);
        var who = o.AllSetOut();
        o.At(700);
        o.People.TripEnded(who[0], failed: false);
        Assert.Equal((0, -1), (o.WentHome, o.People.BoundFor(who[0])));
        o.People.TripEnded(who[1], failed: false);
        Assert.Equal((1, 1), (o.WentHome, o.Town[mall].EmptyToday));
        o.People.TripEnded(who[2], failed: true);
        Assert.False(o.People.IsAbout(who[2]));
        o.People.Minute(729);
        Assert.Equal(1, o.WentHome);
        o.People.Minute(730);
        Assert.Equal(2, o.WentHome);
        o.People.TripEnded(who[0], failed: false);
        o.People.TripEnded(who[1], failed: true);
        Assert.Equal(2, o.People.Count);
        Assert.Equal([MallVisit.Served, MallVisit.Empty, MallVisit.Gone], o.Told.OfType<OutsiderCame>().Select(c => c.Found));
    }

    [Fact]
    public void WhenAMallIsPulledDown_ThoseInsideGoHome_AndNobodyElseComes()
    {
        var (o, mall) = Planned(level: 1);
        var who = o.AllSetOut();
        o.People.TripEnded(who[0], failed: false);
        o.People.PlanDay([mall], 2);
        o.Told.Clear();
        o.People.MallGone(mall);
        Assert.Equal(1, o.WentHome);
        o.Town.All[mall] = null;
        foreach (var w in who) o.People.TripEnded(w, failed: false);
        Assert.Equal(0, o.People.Count);
        o.Told.Clear();
        Assert.Empty(o.AllSetOut());
    }
}
