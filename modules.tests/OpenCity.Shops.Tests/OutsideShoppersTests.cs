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
