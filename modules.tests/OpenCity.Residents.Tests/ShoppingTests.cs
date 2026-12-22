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
        t.Life.PlanShopping();
        return t;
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
    public void WithoutAJob_LessThanHalfGo_BetweenTenAndFour()
    {
        var t = WithShoppers(1000);
        RunTo(t, 599);
        Assert.Empty(t.Told);
        RunTo(t, 960);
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
        t.Life.PlanShopping();
        t.Answer = e => Assert.True(t.Clock.MinuteOfDay >= t.People.HomeMinute[((WantsToShop)e).Resident] + 60);
        RunTo(t, 1199);
        Assert.InRange(t.Told.Count, 300, 420);
    }

    [Fact]
    public void ALoadedCity_PlansOnlyWhatIsLeftOfTheDay()
    {
        var t = WithShoppers(0);
        for (var i = 0; i < 1000; i++) t.Life.Add(0, Residents.None, worker: false);
        t.Life.PlanShopping(fromMinute: 780);
        RunTo(t, 779);
        Assert.Empty(t.Told);
        RunTo(t, 960);
        Assert.InRange(t.Told.Count, 180, 270);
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
        t.Life.GoesByTransit(0, ShopMode.Bus);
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
        Assert.Equal(new MissedMall(Mall), t.Told[^1]);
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
        RunTo(t, 1200);
        foreach (var r in t.Everybody) t.People.State[r] = ResidentState.Home;
        RunTo(t, 1439);
        Assert.Empty(t.Told);
    }
}
