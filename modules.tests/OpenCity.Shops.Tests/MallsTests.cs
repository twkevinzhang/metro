namespace OpenCity.Sim.Tests;

/// <summary>Which mall people pick, and what a mall's day makes of it.</summary>
public class MallsTests
{
    private static readonly int Home = ShopTown.Street(5);

    [Fact]
    public void Figures_PerLevel()
    {
        Assert.Equal((5, 25, 100), (ShopSpecs.CustomersNeeded(1), ShopSpecs.CustomersNeeded(2), ShopSpecs.CustomersNeeded(3)));
        Assert.Equal((1, 6, 25), (ShopSpecs.LoadSize(1), ShopSpecs.LoadSize(2), ShopSpecs.LoadSize(3)));
        Assert.Equal((4, 8, 14), (ShopSpecs.Capacity(1, low: true), ShopSpecs.Capacity(2, low: true), ShopSpecs.Capacity(3, low: true)));
    }

    [Fact]
    public void Pull_FallsWithTheSquareOfTheTrip_AndEndsAtTheLongestOne()
    {
        Assert.Equal(20 / 100f, ShopSpecs.Pull(20, 5));
        Assert.Equal(20 / 2500f, ShopSpecs.Pull(20, 45));
        Assert.Equal(0, ShopSpecs.Pull(20, 45.01f));
        Assert.Equal(0, ShopSpecs.Pull(20, float.PositiveInfinity));
    }

    // ---- picking ----

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.16, 0)]    // 4 of 24 parts are the small one's
    [InlineData(0.17, 1)]
    [InlineData(0.99, 1)]
    public void Pick_DrawsByPull_AndKeepsAPlace(double roll, int expected)
    {
        var t = new ShopTown();
        t.AddMall(50, level: 1);
        t.AddMall(60, level: 2);
        var dice = new Dice(roll);
        Assert.Equal(expected, t.Malls.Pick(Home, false, dice));
        Assert.Equal(1, dice.Thrown);
        Assert.Equal(1, t[expected].CustomersBound);
        Assert.Equal(0, t[1 - expected].CustomersBound);
    }

    [Fact]
    public void Pick_GoesByTheTimesOfThoseWithoutACar()
    {
        var t = new ShopTown();
        var (road, station) = (t.AddMall(50), t.AddMall(60));
        t.SetMinutes(0, 5, 5, carFree: float.PositiveInfinity);
        t.SetMinutes(0, 6, 50, carFree: 10);
        Assert.Equal(road, t.Malls.Pick(Home, false, new Dice(0.99)));
        Assert.Equal(station, t.Malls.Pick(Home, true, new Dice(0)));
    }

    [Fact]
    public void AllFull_NobodyIsPicked_AndOneIsCountedAsTurnedAway()
    {
        var t = new ShopTown();
        foreach (var id in new[] { t.AddMall(50), t.AddMall(60) }) t[id].CustomersBound = 8;   // 7.5 is full
        var dice = new Dice(0);
        Assert.Equal(-1, t.Malls.Pick(Home, true, dice));
        Assert.Equal(0, dice.Thrown);
        Assert.Equal((0, 1), (t.Malls.TurnedAway(0, carFree: false), t.Malls.TurnedAway(0, carFree: true)));
        t[0].CustomersBound = 7;
        Assert.Equal(0, t.Malls.Pick(Home, true, dice));
        Assert.Equal(1, t.Malls.TurnedAway(0, carFree: true));
    }

    [Fact]
    public void NoMallInReach_CountsNobodyAsTurnedAway()
    {
        var t = new ShopTown();
        Assert.Equal(-1, t.Malls.Pick(Home, false, new Dice(0)));
        t.AddMall(50);
        t.SetMinutes(0, 5, 46);
        var dice = new Dice(0);
        Assert.Equal(-1, t.Malls.Pick(Home, false, dice));
        Assert.Equal(-1, t.Malls.Pick(-1, false, dice));
        Assert.Equal((0, 0), (dice.Thrown, t.Malls.TurnedAway(0, false)));
    }

    [Fact]
    public void OnlyMallsInBusinessArePicked()
    {
        var t = new ShopTown();
        var (gone, derelict, dark, empty, cutOff, reused) = (t.AddMall(50), t.AddMall(51), t.AddMall(52), t.AddMall(53), t.AddMall(54), t.AddMall(55));
        t.All[gone] = null;
        t.All[derelict]!.Abandoned = true;
        t.All[dark]!.Dark = true;
        t.All[empty]!.People = 0;
        t.Rebuild(cutOff, ZoneType.Commercial, 54, access: -1);
        t.Rebuild(reused, ZoneType.Commercial, 55, low: true);
        Assert.Equal(-1, t.Malls.Pick(Home, false, new Dice(0)));
        Assert.Equal(0, t.Malls.TurnedAway(0, false));
        var open = t.AddMall(56);
        Assert.Equal(open, t.Malls.Pick(Home, false, new Dice(0)));
    }

    // ---- arriving ----

    [Fact]
    public void EachCustomer_TakesOne_AndIsCountedByTheWayTheyCame()
    {
        var t = new ShopTown();
        var mall = t.AddMall(50, stock: 2);
        t[mall].CustomersBound = 3;
        Assert.Equal(MallVisit.Served, t.Malls.Arrive(mall, ShopMode.Metro));
        Assert.Equal(MallVisit.Served, t.Malls.Arrive(mall, ShopMode.Car));
        Assert.Equal((0, 2, 3), (t[mall].Stock, t[mall].CustomersToday, t[mall].CustomersBound));
        Assert.Equal([1, 0, 1], t[mall].ArrivedBy);
    }

    [Fact]
    public void EmptyShelves_SendCustomersHome_AndFreeTheirPlace()
    {
        var t = new ShopTown();
        var mall = t.AddMall(50, stock: 0);
        t[mall].CustomersBound = 1;
        Assert.Equal(MallVisit.Empty, t.Malls.Arrive(mall, ShopMode.Car));
        Assert.Equal(MallVisit.Empty, t.Malls.Arrive(mall, ShopMode.Car));
        Assert.Equal((2, 0, 0), (t[mall].EmptyToday, t[mall].CustomersToday, t[mall].CustomersBound));
    }

    [Fact]
    public void MallGoneOrClosed_CreditsNobody()
    {
        var t = new ShopTown();
        var mall = t.AddMall(50);
        t.All[mall]!.Abandoned = true;
        Assert.Equal(MallVisit.Gone, t.Malls.Arrive(mall, ShopMode.Car));
        Assert.Equal((1000, 0), (t[mall].Stock, t[mall].CustomersToday));
        t.All[mall] = null;
        Assert.Equal(MallVisit.Gone, t.Malls.Arrive(mall, ShopMode.Car));
        Assert.Equal(MallVisit.Gone, t.Malls.Arrive(-1, ShopMode.Car));
    }

    [Fact]
    public void Miss_GivesThePlaceBack()
    {
        var t = new ShopTown();
        var mall = t.AddMall(50);
        t[mall].CustomersBound = 1;
        t.Malls.Miss(mall);
        t.Malls.Miss(mall);
        Assert.Equal(0, t[mall].CustomersBound);
        t.All[mall] = null;
        t.Malls.Miss(mall);
        t.Malls.Miss(-1);
    }

    // ---- midnight ----

    [Fact]
    public void CloseDay_KeepsThreeDays_AndLeavesOutOneItWasNotOpenAllOf()
    {
        var t = new ShopTown();
        var mall = t.AddMall(50);
        var s = t[mall];
        (s.CustomersToday, s.CustomersBound, s.EmptyToday, s.OutsideLoadsToday, s.ParkLoadsToday) = (9, 11, 2, 3, 4);
        s.ArrivedBy = [7, 0, 2];
        Assert.False(t.Malls.CloseDay(mall));
        Assert.Empty(s.RecentCustomers);
        Assert.Equal((0, 0, 0, 2), (s.CustomersToday, s.CustomersBound, s.EmptyToday, s.EmptyYesterday));
        Assert.Equal((3, 4, 0, 0), (s.RecentOutsideLoads[0], s.RecentParkLoads[0], s.OutsideLoadsToday, s.ParkLoadsToday));
        Assert.Equal([7, 0, 2], s.ArrivedByYesterday);
        Assert.Equal([0, 0, 0], s.ArrivedBy);

        foreach (var customers in new[] { 1, 2, 3, 4 })
        {
            s.CustomersToday = customers;
            Assert.True(t.Malls.CloseDay(mall));
        }
        Assert.Equal([4, 3, 2], s.RecentCustomers);
        Assert.Equal(3, s.RecentOutsideLoads.Length);
        t.All[mall]!.Dark = true;
        Assert.True(t.Malls.CloseDay(mall));
        Assert.False(t.Malls.CloseDay(mall));
    }

    [Fact]
    public void CustomerRate_WithoutAFullDay_IsEven()
    {
        Assert.Equal(1, Malls.CustomerRate(new(), 3));
        Assert.Equal(0.5f, Malls.CustomerRate(new() { RecentCustomers = [100, 50, 0] }, 3));
    }

    private static (ShopTown, int) Quiet(byte level, int weakDays, int grace = 0)
    {
        var t = new ShopTown();
        var mall = t.AddMall(50, level, stock: 0);
        (t[mall].Grace, t[mall].WeakDays, t[mall].RecentCustomers) = (grace, weakDays, [0, 0, 0]);
        return (t, mall);
    }

    [Theory]
    [InlineData(3, 0.24, MallVerdict.Shrink)]
    [InlineData(3, 0.25, MallVerdict.Keep)]
    [InlineData(1, 0.24, MallVerdict.Close)]
    public void FourthWeakDay_ShrinksByChance_AndTheSmallestCloses(byte level, double roll, MallVerdict verdict)
    {
        var (t, mall) = Quiet(level, weakDays: 3);
        var dice = new Dice(roll);
        Assert.Equal(verdict, t.Malls.Review(mall, dice));
        Assert.Equal((4, 1), (t[mall].WeakDays, dice.Thrown));
    }

    [Fact]
    public void BeforeThat_TheDiceStayWhereTheyAre()
    {
        var dice = new Dice(0);
        var (t, mall) = Quiet(3, weakDays: 2);
        Assert.Equal(MallVerdict.Keep, t.Malls.Review(mall, dice));
        Assert.Equal(3, t[mall].WeakDays);

        (t, mall) = Quiet(3, weakDays: 50, grace: 1);
        Assert.Equal(MallVerdict.Keep, t.Malls.Review(mall, dice));
        Assert.Equal((0, 50), (t[mall].Grace, t[mall].WeakDays));

        // half of what it needs is not weak
        (t, mall) = Quiet(3, weakDays: 50);
        t[mall].RecentCustomers = [50, 50, 50];
        Assert.Equal(MallVerdict.Keep, t.Malls.Review(mall, dice));
        Assert.Equal(0, t[mall].WeakDays);
        Assert.Equal(0, dice.Thrown);
    }

    [Fact]
    public void ShrunkMall_StartsOver()
    {
        var (t, mall) = Quiet(3, weakDays: 4);
        t.All[mall]!.Level = 2;
        t.Malls.Shrunk(mall);
        Assert.Equal((25, 4, 0), (t[mall].Stock, t[mall].Grace, t[mall].WeakDays));
    }

    // ---- saves ----

    [Fact]
    public void SavedMall_ComesBackAsItWas()
    {
        var s = new MallState
        {
            Stock = 40, OnTheWay = 25, EmptyToday = 1, EmptyYesterday = 2, OutsideLoadsToday = 3, ParkLoadsToday = 4, RecentOutsideLoads = [5, 6], RecentParkLoads = [7, 8, 9],
            CustomersToday = 6, CustomersBound = 9, ArrivedBy = [1, 2, 3], ArrivedByYesterday = [4, 5, 6], RecentCustomers = [10, 11], OpenAllDay = true, Grace = 1, WeakDays = 2,
        };
        var saved = s.Capture();
        Assert.Equal([3, 4, 5, 6, 0, 7, 8, 9], saved.Loads!);
        var back = new MallState();
        back.Restore(saved, level: 3);
        Assert.Equal((40, 0, 1, 2), (back.Stock, back.OnTheWay, back.EmptyToday, back.EmptyYesterday));
        // lorries and customers on their way are not saved
        Assert.Equal((6, 6), (back.CustomersToday, back.CustomersBound));
        Assert.Equal((true, 1, 2), (back.OpenAllDay, back.Grace, back.WeakDays));
        Assert.Equal([10, 11], back.RecentCustomers);
        Assert.Equal([4, 5, 6], back.ArrivedByYesterday);
        Assert.Equal([5, 6, 0], back.RecentOutsideLoads);
        back.Restore(saved, level: 1);
        Assert.Equal(5, back.Stock);
    }

    [Fact]
    public void OldSave_LeavesWhatItDoesNotKnow()
    {
        Assert.Null(new MallState().Capture().Loads);
        var s = new MallState { Stock = 100 };
        s.Restore(new(null, null, null, [], [], [], false, 0, 0), level: 3);
        Assert.Equal((100, 0, 0), (s.Stock, s.EmptyYesterday, s.CustomersToday));
        Assert.Empty(s.RecentOutsideLoads);
        Assert.Equal(3, s.ArrivedBy.Length);
    }
}
