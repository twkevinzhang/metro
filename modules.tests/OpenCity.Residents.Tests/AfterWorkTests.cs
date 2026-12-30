namespace OpenCity.Sim.Tests;

/// <summary>People who work here and live outside go by a mall on their way home; the malls are played by the test.</summary>
public class AfterWorkTests
{
    private const int Firm = 0, Mall = 1;

    /// <summary>Staff from outside at work on a day for which plans have been made.</summary>
    private static Town AtWork(int people, float near = 1, ShopMode by = ShopMode.Car)
    {
        var t = new Town();
        Assert.Equal(Firm, t.AddFirm(30, capacity: people));
        Assert.Equal(Mall, t.Add(ZoneType.Commercial, 60, 100));
        for (var i = 0; i < people; i++) t.People.WorkRide[t.Life.Add(Residents.Outside, Firm)] = by;
        t.PlanShopping(near: near, malls: Mall);
        foreach (var r in t.Everybody) t.People.State[r] = ResidentState.Work;
        return t;
    }

    private static List<WantsToShopAfterWork> Asked(Town t) => [.. t.Told.OfType<WantsToShopAfterWork>()];

    [Fact]
    public void AsManyGoAsOfTheWorkersWhoLiveHere_AndTheOthersStraightHome()
    {
        var t = AtWork(1000);
        t.CommuteDay();
        Assert.InRange(Asked(t).Count, 170, 190);
        Assert.All(Asked(t), w => Assert.Equal((Firm, Mall), (w.Firm, w.Mall)));
        // nobody was sent to a mall, so everybody has set out for home
        Assert.Equal(1000, t.Told.OfType<SetsOut>().Count(s => s is { From: Firm, To: Residents.Outside }));
    }

    [Fact]
    public void WithNoMallInReach_OrACarAtACarPark_NobodyAsks()
    {
        foreach (var t in new[] { AtWork(200, near: 0), AtWork(200, near: 9, by: ShopMode.ParkRide) })
        {
            t.CommuteDay();
            Assert.Empty(Asked(t));
        }
    }

    /// <summary>From work to the mall, half an hour there, and out of town.</summary>
    [Fact]
    public void TheyGoFromWork_StayAWhile_AndLeaveTheCity()
    {
        var t = AtWork(1, near: 9);
        t.Answer = e =>
        {
            if (e is WantsToShopAfterWork w) t.Life.GoShopping(w.Resident, w.Mall);
            if (e is ReachedMall m) t.Life.StayAtMall(m.Resident);
        };
        var r = t.Everybody.Single();
        t.CommuteDay();
        Assert.Equal((Firm, Mall, VehicleKinds.Commuter), Assert.Single(t.Told.OfType<SetsOut>()) is var there ? (there.From, there.To, there.Kind) : default);
        t.Arrive(r, 5);
        Assert.Equal(ResidentState.Shop, t.People.State[r]);
        for (var m = 0; m < 1440; m++) t.Life.ShoppingMinute(m);
        Assert.Equal((Mall, Residents.Outside, false), t.Told.OfType<SetsOut>().Last() is var back ? (back.From, back.To, back.Commute) : default);
        t.Arrive(r, 5);
        Assert.Equal((ResidentState.Home, 0f), (t.People.State[r], t.People.LastDrive[r]));
    }

    [Fact]
    public void WhoeverLosesTheJobOnTheWay_GetsHomeFirst()
    {
        foreach (var failed in new[] { false, true })
        {
            var t = AtWork(1, near: 9);
            t.Answer = e =>
            {
                if (e is WantsToShopAfterWork w) t.Life.GoShopping(w.Resident, w.Mall);
                if (e is ReachedMall m) t.Life.LeaveMall(m.Resident);
            };
            var r = t.Everybody.Single();
            t.CommuteDay();
            t.Life.LayOff(Firm, keep: 0);
            Assert.True(t.People.Alive[r]);
            if (failed) t.Fail(r);
            else
            {
                t.Arrive(r, 5);
                Assert.Equal(ResidentState.FromShop, t.People.State[r]);
                t.Arrive(r, 5);
            }
            Assert.Equal(failed, t.Told.OfType<MissedMall>().Any());
            Assert.False(t.People.Alive[r]);
        }
    }

    [Fact]
    public void AfterALoad_OnlyThoseStillAtWorkGo()
    {
        var t = AtWork(300, near: 9);
        t.PlanShopping(fromMinute: 1050, near: 9, malls: Mall);
        t.CommuteDay();
        Assert.Equal(t.Everybody.Count(r => t.People.HomeMinute[r] >= 1050), Asked(t).Count);
        Assert.InRange(Asked(t).Count, 1, 299);
    }

    [Fact]
    public void NobodyGoesShoppingWhereTheyWork()
    {
        var t = AtWork(200);
        t.PlanShopping(near: 9, malls: [Firm]);
        t.CommuteDay();
        Assert.Empty(Asked(t));
    }
}
