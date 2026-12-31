namespace OpenCity.Sim.Tests;

/// <summary>What the wholesale market buys, whom it takes it to and what it is paid.</summary>
public class WholesaleTests
{
    private const int Hall = 900;
    private static readonly int Door = ShopTown.Street(80), Gate = 80 * Grid.Size;

    private sealed class Night
    {
        public readonly ShopTown Town = new();
        public readonly SimClock Clock = new();
        public readonly Wholesale Market;

        public Night()
        {
            Market = new(Town, new States(Town), Town.Restocking, Clock);
            Town.Restocking.Bulk = true;
            At(MarketSpecs.BuysFrom);
        }

        public void At(int minute, int day = 1) => Clock.Tick = (day * 1440L - 360 + minute) * SimClock.TicksPerGameMinute;

        /// <summary>All that is wanted is bought from outside and gets there.</summary>
        public int Fill()
        {
            var loads = 0;
            At(MarketSpecs.BoughtBy);
            for (; Market.Buys(MarketSpecs.BoughtBy); loads++)
                Market.Finish(Market.Buy(Hall, Offer.FromOutside(Gate, 100), Door).Trip.Owner.Id, false, 100);
            return loads;
        }

        public int Send(int mall, int shares) => Market.Send(Hall, mall, shares, Door, ShopTown.Street(50)).Owner.Id;

        public void Unload(int id, bool lost = false) => Market.Unloaded(Market.Finish(id, lost, 100)!.Value, lost);
    }

    private sealed class States(ShopTown t) : IReadOnlyList<MallState?>
    {
        public int Count => t.Count;
        public MallState? this[int id] => t.Exists(id) ? t[id] : null;
        public IEnumerator<MallState?> GetEnumerator() => Enumerable.Range(0, Count).Select(i => this[i]).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void WithIt_ShelvesAreTwiceAsLarge_AndMallsSendForMoreOnlyWithLessThanALoad()
    {
        var t = new ShopTown();
        var mall = t.AddMall(50, 3, 100);
        Assert.True(t.Restocking.IsDue(mall));
        Assert.Equal(200, t.Restocking.Lacks(mall));
        t.Restocking.Bulk = true;
        Assert.False(t.Restocking.IsDue(mall));
        Assert.Equal(500, t.Restocking.Lacks(mall));
        t[mall].Stock = 74;
        Assert.True(t.Restocking.IsDue(mall));
        // what is on the shelves stays there when it closes, and no more than usual is put on top
        t[mall].Stock = 500;
        t.Restocking.Bulk = false;
        t.Restocking.Expect(mall);
        t.Restocking.Receive(mall, 75, failed: false);
        Assert.Equal(500, t[mall].Stock);
    }

    [Fact]
    public void ItBuysWhatTheMallsLack_BitByBit_AndNoMore()
    {
        var n = new Night();
        var mall = n.Town.AddMall(50, 3, 0);
        n.Market.NightFalls([mall]);
        Assert.Equal(600, n.Market.Owed);
        Assert.True(n.Market.Buys(MarketSpecs.BuysFrom));
        Assert.Equal(300, Bought(n.Market.Buy(Hall, Offer.FromOutside(Gate, 100), Door)));
        Assert.False(n.Market.Buys(MarketSpecs.BuysFrom));  // the next one a while later
        Assert.True(n.Market.Buys(MarketSpecs.BoughtBy));
        Assert.Equal(75, Bought(n.Market.Buy(Hall, new Offer(7, 77, ShopTown.Street(100), 50), Door)));
        Assert.False(n.Market.Buys(MarketSpecs.BuysTo));

        int Bought(Shipment s)
        {
            var before = n.Market.Stock;
            n.Market.Finish(s.Trip.Owner.Id, false, 100);
            return n.Market.Stock - before;
        }
    }

    [Fact]
    public void ALoadThatNeverArrives_IsSentForAgain()
    {
        var n = new Night();
        n.Market.NightFalls([n.Town.AddMall(50, 3, 300)]);
        var lost = n.Market.Buy(Hall, Offer.FromOutside(Gate, 100), Door);
        Assert.False(n.Market.Buys(MarketSpecs.BoughtBy));
        n.Market.Finish(lost.Trip.Owner.Id, true, 0);
        Assert.Equal((0, 0), (n.Market.Stock, n.Market.Coming));
        Assert.True(n.Market.Buys(MarketSpecs.BoughtBy));
    }

    [Fact]
    public void TheMallThatLacksMost_ComesFirst_UntilAllAreFull()
    {
        var n = new Night();
        int small = n.Town.AddMall(50, 3, 500), empty = n.Town.AddMall(60, 3, 400);
        n.Market.NightFalls([small, empty]);
        Assert.Equal(1, n.Fill());
        var first = n.Market.Next()!.Value;
        Assert.Equal((empty, 75), first);
        var loads = 0;
        while (n.Market.Next() is var (mall, shares))
        {
            n.Unload(n.Send(mall, shares));
            loads++;
        }
        Assert.Equal((600, 600), (n.Town[small].Stock, n.Town[empty].Stock));
        Assert.Equal((5, 0, 0), (loads, n.Market.Stock, n.Market.Owed));   // 75 + 75 + 50 and 75 + 25
    }

    [Theory]
    [InlineData(359, 1, 0, 37)]     // 75 shares are $37.50
    [InlineData(360, 0, 1, 0)]
    public void GoodsThatAreThereBySix_ArePaidFor(int minute, int early, int late, int paid)
    {
        var n = new Night();
        var mall = n.Town.AddMall(50, 3, 0);
        n.Market.NightFalls([mall]);
        n.Fill();
        var id = n.Send(mall, 75);
        n.At(minute);
        n.Unload(id);
        Assert.Equal((early, late, 75), (n.Market.InTime, n.Market.Late, n.Town[mall].Stock));
        Assert.Equal(paid, n.Market.CloseDay());
        Assert.Equal(0, n.Market.CloseDay());
    }

    [Fact]
    public void GoodsLostOnTheWay_AreBackInTheHall_AndNotPaidFor()
    {
        var n = new Night();
        var mall = n.Town.AddMall(50, 3, 0);
        n.Market.NightFalls([mall]);
        n.Fill();
        n.Unload(n.Send(mall, 75), lost: true);
        Assert.Equal((600, 0, 0, 0L), (n.Market.Stock, n.Town[mall].Stock, n.Town[mall].OnTheWay, n.Market.CloseDay()));
    }

    [Fact]
    public void AMallThatIsGone_GetsNothingMore_AndItsLorryBringsTheGoodsBack()
    {
        var n = new Night();
        var mall = n.Town.AddMall(50, 3, 0);
        n.Market.NightFalls([mall]);
        n.Fill();
        var id = n.Send(mall, 75);
        Assert.Equal([new TripOwner(TripPurpose.Wholesale, id)], n.Market.Cancel(mall));
        n.Town.All[mall] = null;
        Assert.True(n.Market.Finish(id, false, 100)!.Value.CalledOff);
        Assert.Equal((600, 0), (n.Market.Stock, n.Market.Owed));
        Assert.Null(n.Market.Next());
    }

    [Fact]
    public void ItHasSixtyLorries_AndEachIsLoadedForAWhile()
    {
        var n = new Night();
        List<int> malls = [.. Enumerable.Range(0, 10).Select(i => n.Town.AddMall(40 + i, 3, 0))];
        n.Market.NightFalls(malls);
        n.Fill();
        List<int> sent = [];
        while (n.Market.Next() is var (mall, shares)) sent.Add(n.Send(mall, shares));
        Assert.Equal((60, 0), (sent.Count, n.Market.FreeLorries));
        n.Unload(sent[0]);
        Assert.Equal(0, n.Market.FreeLorries);
        // back the way it came, and loaded
        n.Clock.Tick += (long)(100 / SimClock.PhysicsPerTick) + MarketSpecs.LoadMinutes * SimClock.TicksPerGameMinute + 1;
        Assert.Equal(1, n.Market.FreeLorries);
    }

    [Fact]
    public void ASave_KeepsWhatIsStillToBeTakenRound()
    {
        var n = new Night();
        var mall = n.Town.AddMall(50, 3, 0);
        n.Market.NightFalls([mall]);
        n.Fill();
        n.Unload(n.Send(mall, 75));
        n.Send(mall, 75);
        var again = new Wholesale(n.Town, new States(n.Town), n.Town.Restocking, n.Clock);
        again.Restore(n.Market.Capture());
        Assert.Equal((525, 525, 1, 75), (again.Stock, again.Owed, again.InTime, again.SharesInTime));
        Assert.Equal(37, again.CloseDay());
    }
}
