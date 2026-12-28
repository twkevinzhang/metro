namespace OpenCity.Sim.Tests;

/// <summary>Who goes shopping and when; the malls themselves are played by the test.</summary>
public class ShoppingTests
{
    private const int Mall = 1;

    /// <summary>A home, a shop, and people without a job who have made their plans.</summary>
    private static Town WithShoppers(int people)
    {
        var t = new Town();
        var home = t.AddHome(30, capacity: people);
        Assert.Equal(Mall, t.Add(ZoneType.Commercial, 60, 100));
        for (var i = 0; i < people; i++) t.Life.Add(home, Residents.None, worker: false);
        t.PlanShopping(malls: Mall);
        return t;
    }

    /// <summary>A home full of people without a job, two shops, and no plans yet.</summary>
    private static Town WithTwoMalls(int people)
    {
        var t = new Town();
        var home = t.AddHome(30, capacity: people);
        t.Add(ZoneType.Commercial, 60, 100);
        t.Add(ZoneType.Commercial, 61, 100);
        for (var i = 0; i < people; i++) t.Life.Add(home, Residents.None, worker: false);
        return t;
    }

    private static int Asked(Town t, int mall) => t.Told.OfType<WantsToShop>().Count(w => w.Mall == mall);

    /// <summary>One mall draws 45 in 100 of those at home, two draw 90, and from three on everybody goes, once.</summary>
    [Fact]
    public void MoreMalls_BringMorePeopleOut_ToOnceADay()
    {
        foreach (var (malls, low, high) in new[] { (1, 440, 460), (2, 890, 910), (3, 1000, 1000), (9, 1000, 1000) })
        {
            var t = WithTwoMalls(1000);
            t.PlanShopping(malls: [.. Enumerable.Range(Mall, malls)]);
            RunTo(t, Shared.ShopToMinute - 1);
            Assert.InRange(t.Told.Count, low, high);
            Assert.Equal(t.Told.Count, t.Told.OfType<WantsToShop>().Select(w => w.Resident).Distinct().Count());
            Assert.All(t.Told.OfType<WantsToShop>().GroupBy(w => w.Mall), g => Assert.InRange(g.Count(), t.Told.Count / malls * 0.9, t.Told.Count / malls * 1.1 + 1));
        }
    }

    /// <summary>With ten malls next door somebody sees them all in about as many days, and no mall over and over.</summary>
    [Fact]
    public void Everybody_TakesTurnsWithTheMalls()
    {
        var t = WithTwoMalls(100);
        for (var day = 0; day < 30; day++)
        {
            t.Clock.Tick = day * (long)SimClock.TicksPerDay;
            t.PlanShopping(malls: [.. Enumerable.Range(Mall, 10)]);
            for (var m = 0; m < 1440; m++) t.Life.ShoppingMinute(m);
        }
        Assert.All(t.Told.OfType<WantsToShop>().GroupBy(w => w.Resident), g =>
        {
            Assert.Equal(30, g.Count());
            Assert.Equal(10, g.Select(w => w.Mall).Distinct().Count());
            Assert.All(g.GroupBy(w => w.Mall), m => Assert.InRange(m.Count(), 1, 6));
        });
    }

    /// <summary>As at Zhongxiao Fuxing: a day has its own busy hours, from Monday to Sunday and over again.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(12)]
    public void TheHours_AreAsBusyAsTheStation(int day)
    {
        var t = WithTwoMalls(10_000);
        t.Clock.Tick = day * (long)SimClock.TicksPerDay;
        t.PlanShopping(malls: [Mall, Mall + 1, Mall + 2]);
        var perHour = new int[18];
        for (var m = 0; m < 1080; m++)
        {
            t.Told.Clear();
            t.Life.ShoppingMinute(m);
            perHour[m / 60] += t.Told.Count;
        }
        // the last half hour before those without a job stay at home
        var station = ResidentSpecs.ShopHours[day % 7].Take(8).Select((n, h) => h == 7 ? n / 2.0 : n).ToList();
        for (var h = 0; h < station.Count; h++) Assert.InRange(perHour[10 + h] / 10_000.0, station[h] / station.Sum() - 0.01, station[h] / station.Sum() + 0.01);
    }

    [Fact]
    public void TheFurtherAway_TheLessOften()
    {
        var t = WithTwoMalls(1000);
        t.PlanShopping(near: 0.5f, malls: Mall);
        RunTo(t, Shared.ShopToMinute - 1);
        Assert.InRange(Asked(t, Mall), 215, 235);
    }

    /// <summary>Without dice: in twenty days everybody has been there nine times, one after the other.</summary>
    [Fact]
    public void Everybody_TakesTheirTurn()
    {
        var t = WithTwoMalls(100);
        for (var day = 0; day < 20; day++)
        {
            t.Clock.Tick = day * (long)SimClock.TicksPerDay;
            t.PlanShopping(malls: Mall);
            for (var m = 0; m < 1440; m++) t.Life.ShoppingMinute(m);
        }
        Assert.All(t.Told.OfType<WantsToShop>().GroupBy(w => w.Resident), g => Assert.InRange(g.Count(), 8, 10));
        Assert.Equal(100, t.Told.OfType<WantsToShop>().Select(w => w.Resident).Distinct().Count());
    }

    [Fact]
    public void WhoeverMissesTheShopsToday_GoesTomorrow()
    {
        var t = WithTwoMalls(200);
        t.PlanShopping(malls: Mall);
        foreach (var r in t.Everybody) t.People.State[r] = ResidentState.Shop; // busy at another mall all day
        for (var m = 0; m < 1440; m++) t.Life.ShoppingMinute(m);
        Assert.Empty(t.Told);
        foreach (var r in t.Everybody) t.People.State[r] = ResidentState.Home;
        t.PlanShopping(near: 0, malls: Mall);   // nobody's turn
        for (var m = 0; m < 1440; m++) t.Life.ShoppingMinute(m);
        Assert.InRange(t.Told.Count, 80, 100);
        t.Told.Clear();
        t.PlanShopping(near: 0, malls: Mall);
        for (var m = 0; m < 1440; m++) t.Life.ShoppingMinute(m);
        Assert.Empty(t.Told);
    }

    private static void RunTo(Town t, int minute)
    {
        while (t.Clock.MinuteOfDay < minute)
        {
            t.Clock.Tick += SimClock.TicksPerGameMinute;
            t.Life.ShoppingMinute(t.Clock.MinuteOfDay);
        }
    }

    [Fact]
    public void WithoutAJob_LessThanHalfGo_BetweenTenAndHalfPastFive()
    {
        var t = WithShoppers(1000);
        RunTo(t, 599);
        Assert.Empty(t.Told);
        RunTo(t, 1050);
        var asked = t.Told.Count;
        Assert.InRange(asked, 400, 500);
        RunTo(t, 1439);
        Assert.Equal(asked, t.Told.Count);
        Assert.All(t.Told, e => Assert.IsType<WantsToShop>(e));
        Assert.Equal(asked, t.Told.Distinct().Count());
    }

    [Fact]
    public void WithAJob_FewerGo_OnceTheyHaveRested()
    {
        var t = new Town();
        int home = t.AddHome(30), firm = t.AddFirm(60);
        for (var i = 0; i < 2000; i++) t.Life.Add(home, firm);
        t.PlanShopping(malls: Mall);
        t.Answer = e => Assert.True(t.Clock.MinuteOfDay >= t.People.HomeMinute[((WantsToShop)e).Resident] + 60);
        RunTo(t, Shared.ShopToMinute - 1);
        Assert.InRange(t.Told.Count, 300, 420);
    }

    [Fact]
    public void ALoadedCity_PlansOnlyWhatIsLeftOfTheDay()
    {
        var t = WithShoppers(0);
        for (var i = 0; i < 1000; i++) t.Life.Add(0, Residents.None, worker: false);
        t.PlanShopping(fromMinute: 780, malls: Mall);
        RunTo(t, 779);
        Assert.Empty(t.Told);
        RunTo(t, 1050);
        Assert.InRange(t.Told.Count, 235, 285); // on a Monday 58 in 100 come after one o'clock
    }

    /// <summary>The answer is asked for person by person, and the trip starts before the next one is asked.</summary>
    [Fact]
    public void WhoeverGetsAMall_SetsOutBeforeTheNextOneAsks()
    {
        var t = WithShoppers(200);
        var places = 3;
        t.Answer = e => { if (e is WantsToShop w) t.Life.GoShopping(w.Resident, places-- > 0 ? Mall : -1); };
        RunTo(t, 960);
        for (var i = 0; i < t.Told.Count; i++)
        {
            var trip = t.Told[i] as SetsOut;
            Assert.Equal(i is 1 or 3 or 5, trip is not null);
            if (trip is null) continue;
            Assert.Equal((((WantsToShop)t.Told[i - 1]).Resident, 0, Mall, VehicleKinds.Car, false, 0f), (trip.Resident, trip.From, trip.To, trip.Kind, trip.Commute, trip.RememberedDrive));
            Assert.Equal((ResidentState.ToShop, Mall), (t.People.State[trip.Resident], t.People.ShopAt[trip.Resident]));
        }
        Assert.Equal(200 - 3, t.Everybody.Count(r => t.People.State[r] == ResidentState.Home));
    }

    /// <summary>Sends one person to the mall and has them arrive there by bus.</summary>
    private static (Town Town, int Resident) AtTheDoor(Action<Town, ReachedMall> answer, Action<Town>? onTheWay = null)
    {
        var t = WithShoppers(1);
        t.Answer = e => { if (e is ReachedMall m) answer(t, m); };
        t.Life.GoShopping(0, Mall);
        t.Life.GoesWithoutCar(0, ShopMode.Bus);
        onTheWay?.Invoke(t);
        t.Arrive(0, 10);
        return (t, 0);
    }

    [Fact]
    public void ACustomer_StaysHalfAnHour_ThenGoesHome()
    {
        var (t, r) = AtTheDoor((t, m) => t.Life.StayAtMall(m.Resident));
        Assert.Equal(new ReachedMall(r, Mall, ShopMode.Bus), t.Told[^1]);
        Assert.Equal(ResidentState.Shop, t.People.State[r]);
        var until = t.Clock.MinuteOfDay + 30;
        RunTo(t, until - 1);
        Assert.Equal(ResidentState.Shop, t.People.State[r]);
        RunTo(t, until);
        Assert.Equal((Mall, 0), t.Told[^1] is SetsOut s ? (s.From, s.To) : default);
        t.Arrive(r, 10);
        Assert.Equal(ResidentState.Home, t.People.State[r]);
    }

    [Fact]
    public void NothingToBuy_TheyTurnBackAtOnce()
    {
        var (t, r) = AtTheDoor((t, m) => t.Life.LeaveMall(m.Resident));
        Assert.Equal(ResidentState.FromShop, t.People.State[r]);
        Assert.IsType<SetsOut>(t.Told[^1]);
    }

    [Fact]
    public void ADemolishedMall_IsForgotten()
    {
        var (t, _) = AtTheDoor((t, m) => t.Life.LeaveMall(m.Resident), onTheWay: t => t.Life.ForgetMall(Mall));
        Assert.Equal(-1, t.Told.OfType<ReachedMall>().Single().Mall);
        Assert.Equal((-1, 0), t.Told[^1] is SetsOut s ? (s.From, s.To) : default);
    }

    [Fact]
    public void NeverGotThere_ThePlaceIsFreeAgain()
    {
        var t = WithShoppers(1);
        t.Life.GoShopping(0, Mall);
        t.Fail(0);
        Assert.Equal((0, Mall), t.Told[^1] is MissedMall m ? (m.Resident, m.Mall) : default);
        Assert.Equal(ResidentState.Home, t.People.State[0]);
    }

    [Fact]
    public void LateFromWork_TheyTryAgainHalfAnHourLater_UntilTheShopsClose()
    {
        var t = WithShoppers(400);
        foreach (var r in t.Everybody) t.People.State[r] = ResidentState.ToHome;
        RunTo(t, 960);
        Assert.Empty(t.Told);
        foreach (var r in t.Everybody) t.People.State[r] = ResidentState.Home;
        RunTo(t, 990);
        Assert.InRange(t.Told.Count, 150, 210);

        t = WithShoppers(400);
        foreach (var r in t.Everybody) t.People.State[r] = ResidentState.ToHome;
        RunTo(t, Shared.ShopToMinute);
        foreach (var r in t.Everybody) t.People.State[r] = ResidentState.Home;
        RunTo(t, 1439);
        Assert.Empty(t.Told);
    }
}
