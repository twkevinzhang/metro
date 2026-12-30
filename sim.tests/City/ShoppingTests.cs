namespace OpenCity.Sim.Tests.City;

/// <summary>People go shopping once a day at most, taking turns with the malls in reach, and they go there for real.</summary>
public class ShoppingTests
{
    private static int Y => MallTown.Y;

    [Fact]
    public void AMallNextDoor_DrawsNearlyThreeInTen_HalfOfThemByFour()
    {
        var w = MallTown.Create(homes: 8, factories: 8, malls: [(33, 3)]);
        w.RunTo(3, 16);
        var byFour = w.At(33).CustomersToday;
        w.RunTo(4, 0);
        var all = w.At(33).ArrivedByYesterday.Sum();
        Assert.InRange(all / (float)w.Population, 0.25f, 0.35f);
        Assert.True(byFour > all * 0.45f, $"{byFour} of {all} before four");
    }

    /// <summary>Every drive to the shops ends with the hunt for a space, so that much must not count as distance.</summary>
    [Fact]
    public void ParkingAlone_IsNextDoor() => Assert.Equal(ShopSpecs.NextDoorMinutes, TripChooser.ShopParkingSeconds * SimClock.CalendarPerPhysics / 60, 3);

    /// <summary>A shop's staff time their trip to work as a firm's do: the commerce map shows it.</summary>
    [Fact]
    public void ShopStaff_CommuteIsRecorded()
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        w.RunTo(3, 0);
        var mall = w.Malls().Single();
        Assert.True(mall.Occupants > 0, "the mall has staff");
        Assert.InRange(mall.CommuteYesterday, 0.1f, Specs.CommuteFailMinutes);
    }

    [Fact]
    public void NobodyShopsInCornerShops()
    {
        var w = MallTown.Create();
        MallTown.Grow(w, new(46, Y - 1), ZoneType.Commercial, 3, low: true);
        for (var i = 0; i < MallTown.Day * 2; i++)
        {
            w.Step();
            if (i % 250 == 0) Assert.DoesNotContain(ResidentState.ToShop, w.People.State);
        }
    }

    [Fact]
    public void NearerMallGetsMore()
    {
        var w = MallTown.Create(homes: 12, factories: 12, malls: [(46, 3), (115, 3)]);
        w.RunTo(3, 0);
        Assert.True(w.At(46).RecentCustomers[0] > w.At(115).RecentCustomers[0] * 1.2, $"{w.At(46).RecentCustomers[0]} near, {w.At(115).RecentCustomers[0]} far");
        Assert.True(w.At(115).RecentCustomers[0] > 0);
    }

    /// <summary>A second and a third mall bring more people out, though never the whole town more than once a day.</summary>
    [Fact]
    public void MoreMalls_MoreShoppers_OnceADayAtMost()
    {
        SimWorld one = MallTown.Create(homes: 6, factories: 6, malls: [(46, 3)]), three = MallTown.Create(homes: 6, factories: 6, malls: [(46, 3), (47, 3), (48, 3)]);
        one.RunTo(4, 0);
        three.RunTo(4, 0);
        double alone = one.At(46).ArrivedByYesterday.Sum() / (double)one.Population, together = three.Malls().Sum(b => b.ArrivedByYesterday.Sum()) / (double)three.Population;
        Assert.InRange(together, alone * 1.5, 1);
    }

    [Fact]
    public void FullMall_TakesNoMore_ButForThoseFromOutside()
    {
        var w = MallTown.Create(malls: [(46, 1)]);
        w.At(46).Stock = 1_000_000;
        w.RunTo(3, 0);
        w.Step();
        var m = w.At(46);
        Assert.InRange(m.ArrivedByYesterday.Sum(), 20, 25);
        // as many shoppers, and as many again of the staff on their way out of town
        Assert.InRange(m.MallState.AfterWorkYesterday, 0, 5);
        Assert.InRange(m.MallState.OutsideByYesterday.Sum() - m.MallState.AfterWorkYesterday, 1, 5);
    }

    [Fact]
    public void TooFar_NobodyGoes()
    {
        var w = MallTown.Create();
        // the only way to the mall runs to the east edge of town, all the way back, and east again
        w.PlaceRoad(new(120, Y), new(120, Y + 12), 2);
        w.PlaceRoad(new(28, Y + 12), new(120, Y + 12), 2);
        w.PlaceRoad(new(28, Y + 12), new(28, Y + 24), 2);
        w.PlaceRoad(new(28, Y + 24), new(60, Y + 24), 2);
        var mall = MallTown.Grow(w, new(60, Y + 23), ZoneType.Commercial, 3);
        w.Prebuild(40);
        Assert.True(mall.Occupants > 0);
        w.RunTo(3, 0);
        Assert.Equal(0, mall.CustomersToday + mall.RecentCustomers.Sum());
    }

    [Fact]
    public void ArrivalsAreCountedByTheWayTheyCame()
    {
        var w = MallTown.Create(metro: true, malls: [(84, 3), (85, 3)]);
        w.RunTo(3, 18);
        Assert.All(w.Malls(), b => Assert.Equal(b.CustomersToday, b.ArrivedBy.Sum()));
        w.RunTo(4, 0);
        Assert.All(w.Malls(), b => Assert.Equal(b.RecentCustomers[0], b.ArrivedByYesterday.Sum() + b.MallState.OutsideByYesterday.Sum()));
        Assert.True(w.Malls().Sum(b => b.ArrivedByYesterday[(int)ShopMode.Metro]) > 0);
        Assert.True(w.Malls().Sum(b => b.ArrivedByYesterday[(int)ShopMode.Car]) > 0);
    }

    [Fact]
    public void SavedAtNoon_TheAfternoonStillShops()
    {
        var w = MallTown.Create(malls: [(46, 3), (47, 3), (48, 3), (49, 3)]);
        w.RunTo(2, 12);
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        var loaded = SaveGame.Load(ms);
        w.RunTo(3, 0);
        loaded.RunTo(3, 0);
        int left = w.Malls().Sum(b => b.RecentCustomers[0]), reloaded = loaded.Malls().Sum(b => b.RecentCustomers[0]);
        Assert.InRange(reloaded, left * 0.8, left * 1.2);
    }

    [Fact]
    public void MallOpenedToday_HasNoFullDayYet()
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        w.RunTo(1, 1);
        Assert.Empty(w.At(46).RecentCustomers);
        w.RunTo(5, 1);
        Assert.Equal(3, w.At(46).RecentCustomers.Length);
    }

    [Fact]
    public void MallGoneOnTheWay_ShopperGoesHome_AndNobodyElseIsCredited()
    {
        var w = MallTown.Create(malls: [(115, 3)]);
        w.RunTo(2, 11);
        var p = w.People;
        while (!p.State.Contains(ResidentState.ToShop)) w.Step();
        var id = w.At(115).Id;
        w.PaintZone(new(115, Y - 1), new(115, Y - 1), ZoneType.Residential);
        Assert.Null(w.Buildings[id]);
        Assert.Equal(id, w.Build(new(115, Y - 1)).Id);
        w.RunTo(2, 15);
        Assert.Equal(0, w.Buildings[id]!.CustomersToday);
        Assert.DoesNotContain(Enumerable.Range(0, p.Capacity), r => p.Alive[r] && p.State[r] is ResidentState.ToShop or ResidentState.Shop or ResidentState.FromShop);
    }

    // ---- what customers are worth ----

    /// <summary>A mall with all its staff at work and the customers of the last days set by hand.</summary>
    private static long TaxAt(SimWorld w, Building b, double rate)
    {
        (b.Occupants, b.ArrivalsToday) = (b.Capacity, b.Capacity);
        var each = (int)(CommerceSpecs.CustomersNeeded(b.Level) * rate);
        b.RecentCustomers = [each, each, each];
        return w.TaxOf(b);
    }

    [Fact]
    public void Tax_FollowsCustomers()
    {
        var w = MallTown.Create(homes: 2, factories: 2, malls: [(46, 3)]);
        var mall = w.At(46);
        var full = TaxAt(w, mall, 1);
        mall.RecentCustomers = [];
        Assert.Equal(full, w.TaxOf(mall));
        Assert.InRange(TaxAt(w, mall, 0.5), full / 2 - 1, full / 2 + 1);
        Assert.InRange(TaxAt(w, mall, 1.5), full * 3 / 2 - 1, full * 3 / 2 + 1);
        Assert.Equal(TaxAt(w, mall, 1.5), TaxAt(w, mall, 3));
        var corner = MallTown.Grow(w, new(47, Y - 1), ZoneType.Commercial, 1, low: true);
        Assert.Equal(TaxAt(w, corner, 1), TaxAt(w, corner, 0));
        var factory = w.At(62);
        Assert.Equal(TaxAt(w, factory, 1), TaxAt(w, factory, 0));
    }

    [Fact]
    public void QuietMall_ShrinksStepByStep_ThenCloses()
    {
        // staff of a factory would come by after work
        var w = MallTown.Create(homes: 0, factories: 0, malls: [(46, 3)]);
        var mall = w.At(46);
        var seen = new List<int> { 3 };
        while (!mall.Abandoned && w.Clock.Day < 80)
        {
            w.RunTo(w.Clock.Day + 1, 0);
            if (mall.Level != seen[^1]) seen.Add(mall.Level);
            if (w.Clock.Day <= 8) Assert.Equal(3, mall.Level);
        }
        Assert.Equal([3, 2, 1], seen);
        Assert.True(mall.Abandoned);
        Assert.Equal(ExitReason.Customers, mall.Exit);
    }

    /// <summary>Makes a mall one that has been empty for long, so any midnight may shrink it.</summary>
    private static void EmptyForLong(Building mall)
    {
        (mall.Grace, mall.WeakDays, mall.OpenAllDay) = (0, 50, true);
        mall.RecentCustomers = [0, 0, 0];
    }

    [Fact]
    public void ShrinkingLaysOffTheSurplus()
    {
        var w = MallTown.Create(homes: 0, factories: 2, malls: [(46, 3)]);
        var mall = w.At(46);
        // a family that lives in town and works there, among the staff from outside
        var home = MallTown.Grow(w, new(40, Y - 1), ZoneType.Residential, 2);
        w.Prebuild(20);
        w.RunTo(1, 23);
        Assert.True(mall.Occupants > 70, $"staff {mall.Occupants}"); // outsiders leave the last few places open
        var p = w.People;
        var staff = Enumerable.Range(0, p.Capacity).Where(r => p.Alive[r] && p.Job[r] == mall.Id).ToList();
        while (mall.Level == 3)
        {
            EmptyForLong(mall);
            w.RunTo(w.Clock.Day + 1, 0);
        }
        Assert.Equal((2, 20), (mall.Level, mall.Occupants));
        Assert.Equal(20, Enumerable.Range(0, p.Capacity).Count(r => p.Alive[r] && p.Job[r] == mall.Id));
        Assert.All(staff.Where(r => p.Alive[r] && p.Job[r] != mall.Id), r => Assert.Equal(Residents.None, p.Job[r]));
        Assert.Equal((CommerceSpecs.GraceDays, 0), (mall.Grace, mall.WeakDays));
        Assert.False(home.Abandoned);
    }

    [Fact]
    public void GoodDay_ResetsTheCount()
    {
        var w = MallTown.Create(homes: 0, factories: 2, malls: [(46, 3)]);
        var mall = w.At(46);
        (mall.Grace, mall.WeakDays, mall.OpenAllDay) = (0, 3, true);
        mall.RecentCustomers = [100, 100, 100];
        w.RunTo(1, 0);
        Assert.Equal(0, mall.WeakDays);
    }

    [Fact]
    public void RivalsDoNotAllShrinkOnOneDay()
    {
        var w = MallTown.Create(homes: 0, factories: 2, malls: [.. Enumerable.Range(28, 20).Select(x => (x, 2))]);
        var malls = w.Malls().ToList();
        w.RunTo(1, 0);
        foreach (var m in malls) EmptyForLong(m);
        int most = 0, total = 0;
        for (var day = 2; day < 8; day++)
        {
            var before = malls.Select(m => m.Level).ToList();
            // the staff of one would keep the next one going
            w.RunTo(day - 1, 6);
            foreach (var m in malls) m.MallState.AfterWorkBound = 1000;
            w.RunTo(day, 0);
            var shrunk = malls.Where((m, i) => m.Level < before[i]).Count();
            most = Math.Max(most, shrunk);
            total += shrunk;
        }
        Assert.InRange(most, 1, 12);
        Assert.True(total >= 10, $"{total} shrank in six days");
    }
}
