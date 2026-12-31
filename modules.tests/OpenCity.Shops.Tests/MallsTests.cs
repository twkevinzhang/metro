namespace OpenCity.Sim.Tests;

/// <summary>Whom a mall lets in, and what a mall's day makes of it.</summary>
public class MallsTests
{
    private static readonly int Home = ShopTown.Street(5);

    [Fact]
    public void Figures_PerLevel()
    {
        Assert.Equal((5, 25, 100), (ShopSpecs.CustomersNeeded(1), ShopSpecs.CustomersNeeded(2), ShopSpecs.CustomersNeeded(3)));
        Assert.Equal((3, 18, 75), (ShopSpecs.LoadSize(1), ShopSpecs.LoadSize(2), ShopSpecs.LoadSize(3)));
        Assert.Equal((4, 8, 14), (ShopSpecs.Capacity(1, low: true), ShopSpecs.Capacity(2, low: true), ShopSpecs.Capacity(3, low: true)));
    }

    [Fact]
    public void Nearness_FallsEvenly_AndEndsAtTheLongestTrip()
    {
        Assert.Equal(1, ShopSpecs.Nearness(0));
        Assert.Equal(1, ShopSpecs.Nearness(18));
        Assert.Equal(0.5f, ShopSpecs.Nearness(31.5f));
        Assert.Equal(0, ShopSpecs.Nearness(45));
        Assert.Equal(0, ShopSpecs.Nearness(float.PositiveInfinity));
    }

    // ---- setting out ----

    [Fact]
    public void Nearness_IsToldForEachMall_ByTheTimesOfThoseWithAndWithoutACar()
    {
        var t = new ShopTown();
        t.AddMall(50);
        t.AddMall(60, level: 3);
        t.SetMinutes(0, 5, 31.5f, carFree: float.PositiveInfinity);
        t.SetMinutes(0, 6, 50, carFree: 31.5f);
        Assert.Equal([0.5f, 0], t.Malls.NearnessFrom(Home, false));
        Assert.Equal([0, 0.5f], t.Malls.NearnessFrom(Home, true));
        Assert.Equal([0, 0], t.Malls.NearnessFrom(-1, true));
        t.All[0] = null;
        Assert.Equal(0, t.Malls.NearnessFrom(Home, false)[0]);
    }

    [Fact]
    public void AFullMall_SendsPeopleToTheNext_UntilAllAreFull()
    {
        var t = new ShopTown();
        int full = t.AddMall(50), far = t.AddMall(40), other = t.AddMall(60);
        t.SetMinutes(0, 4, 50);
        t.Settle();
        t[full].CustomersBound = 24;     // 25 is full
        Assert.Equal(full, t.Malls.Admit(full, Home, false));
        Assert.Equal(other, t.Malls.Admit(full, Home, false));
        Assert.Equal((25, 0, 1), (t[full].CustomersBound, t[far].CustomersBound, t[other].CustomersBound));
        t[other].CustomersBound = 25;
        Assert.Equal(-1, t.Malls.Admit(full, Home, false));
    }

    [Fact]
    public void TooFar_OrWithoutAStreet_NobodyIsLetIn()
    {
        var t = new ShopTown();
        var mall = t.AddMall(50);
        Assert.Equal(-1, t.Malls.Admit(mall, -1, false));
        t.SetMinutes(0, 5, 45);
        Assert.Equal(-1, t.Malls.Admit(mall, Home, false));
        Assert.Equal(0, t[mall].CustomersBound);
    }

    [Fact]
    public void OnlyMallsInBusinessLetPeopleIn()
    {
        var t = new ShopTown();
        var (gone, derelict, dark, empty, cutOff, reused) = (t.AddMall(50), t.AddMall(51), t.AddMall(52), t.AddMall(53), t.AddMall(54), t.AddMall(55));
        t.All[gone] = null;
        t.All[derelict]!.Abandoned = true;
        t.All[dark]!.Dark = true;
        t.All[empty]!.People = 0;
        t.Rebuild(cutOff, ZoneType.Commercial, 54, access: -1);
        t.Rebuild(reused, ZoneType.Commercial, 55, low: true);
        Assert.All(new[] { gone, derelict, dark, empty, cutOff, reused }, id => Assert.Equal(-1, t.Malls.Admit(id, Home, false)));
        var open = t.AddMall(56);
        Assert.Equal(open, t.Malls.Admit(gone, Home, false));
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
        Assert.Equal([1, 0, 1, 0], t[mall].ArrivedBy);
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
        Assert.Equal([0, 0, 0, 0], s.ArrivedBy);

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
        Assert.Equal((75, 4, 0), (t[mall].Stock, t[mall].Grace, t[mall].WeakDays));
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
        Assert.Equal([4, 5, 6, 0], back.ArrivedByYesterday);
        Assert.Equal([5, 6, 0], back.RecentOutsideLoads);
        // no more than the shelves hold in a city with a wholesale market
        back.Restore(saved, level: 1);
        Assert.Equal(30, back.Stock);
    }

    [Fact]
    public void OldSave_LeavesWhatItDoesNotKnow()
    {
        Assert.Null(new MallState().Capture().Loads);
        var s = new MallState { Stock = 100 };
        s.Restore(new(null, null, null, [], [], [], false, 0, 0), level: 3);
        Assert.Equal((100, 0, 0), (s.Stock, s.EmptyYesterday, s.CustomersToday));
        Assert.Empty(s.RecentOutsideLoads);
        Assert.Equal(4, s.ArrivedBy.Length);
    }

    // ---- staff from outside, after work ----

    [Fact]
    public void AfterWork_EachMallHasAPlaceForSoMany_AndNoResidentLosesOne()
    {
        var t = new ShopTown();
        int first = t.AddMall(50, 1), next = t.AddMall(60, 1);
        t[first].CustomersBound = 25;
        var sent = Enumerable.Range(0, 12).Select(_ => t.Malls.AdmitAfterWork(first, _ => true)).ToList();
        Assert.Equal((5, 5, 2), (sent.Count(m => m == first), sent.Count(m => m == next), sent.Count(m => m == -1)));
        Assert.Equal((25, 0), (t[first].CustomersBound, t[next].CustomersBound));
        t.Malls.MissAfterWork(first);
        Assert.Equal(first, t.Malls.AdmitAfterWork(first, _ => true));
        Assert.Equal(-1, new ShopTown().Malls.AdmitAfterWork(0, _ => true));
    }

    [Fact]
    public void AfterWork_TheyCountAmongThoseFromOutside_AndASaveKeepsThem()
    {
        var t = new ShopTown();
        var mall = t.AddMall(50, 1);
        var s = t[mall];
        (s.Stock, s.OpenAllDay) = (1, true);
        Assert.Equal((mall, mall), (t.Malls.AdmitAfterWork(mall, _ => true), t.Malls.AdmitAfterWork(mall, _ => true)));
        Assert.Equal((MallVisit.Served, MallVisit.Empty), (t.Malls.ArriveAfterWork(mall, ShopMode.Walk), t.Malls.ArriveAfterWork(mall, ShopMode.Walk)));
        Assert.Equal((1, 1, 1, 0, 1), (s.AfterWork, s.AfterWorkBound, s.OutsideBy.Sum(), s.CustomersToday, s.EmptyToday));
        var copy = new MallState();
        copy.Restore(s.Capture(), 1);
        Assert.Equal((1, 1), (copy.AfterWork, copy.AfterWorkBound));
        t.Malls.CloseDay(mall);
        Assert.Equal((0, 1, 0, 1), (s.AfterWork, s.AfterWorkYesterday, s.AfterWorkBound, s.RecentCustomers[0]));
        Assert.Equal(MallVisit.Gone, t.Malls.ArriveAfterWork(-1, ShopMode.Car));
    }
}
