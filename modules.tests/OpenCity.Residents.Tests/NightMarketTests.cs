namespace OpenCity.Sim.Tests;

/// <summary>Who goes to the night market, on which day and when.</summary>
public class NightMarketTests
{
    private const int Mall = 1, Night = 2;

    private static Town With(int people, bool jobs = false)
    {
        var t = new Town();
        var home = t.AddHome(30, capacity: people);
        t.Add(ZoneType.Commercial, 60, 100);
        t.Add(ZoneType.Commercial, 64, 100);
        var firm = t.AddFirm(70, capacity: people);
        for (var i = 0; i < people; i++) t.Life.Add(home, jobs ? firm : Residents.None, worker: jobs);
        return t;
    }

    private static void Plan(Town t, bool near = true) =>
        t.Life.PlanShopping([Mall], (_, _) => [1f], 0, Night, (_, _) => near);

    private static List<(int Minute, WantsToShop Who)> Day(Town t)
    {
        var asked = new List<(int, WantsToShop)>();
        for (var m = 0; m < 1440; m++)
        {
            t.Told.Clear();
            t.Life.ShoppingMinute(m);
            asked.AddRange(t.Told.OfType<WantsToShop>().Select(w => (m, w)));
        }
        return asked;
    }

    [Fact]
    public void Everybody_GoesOnceAWeek_ASeventhOfThemEachNight_AndToNoMallThatDay()
    {
        var t = With(700);
        var nights = new Dictionary<int, int>();
        for (var day = 0; day < 7; day++)
        {
            t.Clock.Tick = day * (long)SimClock.TicksPerDay;
            Plan(t);
            var asked = Day(t);
            Assert.Equal(100, asked.Count(a => a.Who.Mall == Night));
            Assert.Equal(asked.Count, asked.Select(a => a.Who.Resident).Distinct().Count());
            Assert.All(asked.Where(a => a.Who.Mall == Night), a => Assert.InRange(a.Minute, ResidentSpecs.NightFromMinute, ResidentSpecs.NightToMinute - 1));
            foreach (var a in asked.Where(a => a.Who.Mall == Night)) nights[a.Who.Resident] = nights.GetValueOrDefault(a.Who.Resident) + 1;
        }
        Assert.Equal((700, 1), (nights.Count, nights.Values.Max()));
    }

    [Fact]
    public void WhoeverLivesTooFar_ShopsAsEver()
    {
        var t = With(700);
        Plan(t, near: false);
        Assert.DoesNotContain(Day(t), a => a.Who.Mall == Night);
    }

    [Theory]
    [InlineData(1200, 1260)]    // home at eight, off again at nine at the earliest
    [InlineData(1300, -1)]      // home too late: it is a day like any other
    [InlineData(1420, -1)]
    public void AfterWork_TheyRestFirst(int home, int earliest)
    {
        var t = With(700, jobs: true);
        foreach (var r in t.Everybody) t.People.HomeMinute[r] = (short)home;
        Plan(t);
        var asked = Day(t).Where(a => a.Who.Mall == Night).ToList();
        if (earliest < 0) Assert.Empty(asked);
        else
        {
            Assert.Equal(100, asked.Count);
            Assert.All(asked, a => Assert.InRange(a.Minute, earliest, ResidentSpecs.NightToMinute - 1));
        }
    }

    [Fact]
    public void OnceItCloses_EverybodyThereGoesHome()
    {
        var t = With(700);
        t.Answer = e =>
        {
            if (e is WantsToShop who) t.Life.GoShopping(who.Resident, who.Mall);
            if (e is ReachedMall there) t.Life.StayAtMall(there.Resident, ResidentSpecs.NightStayMinutes);
        };
        Plan(t);
        for (var m = 0; m < 1100; m++) t.Life.ShoppingMinute(m);
        foreach (var r in t.Everybody.Where(r => t.People.State[r] == ResidentState.ToShop && t.People.ShopAt[r] == Night).ToList()) t.Arrive(r, 5);
        var there = t.Life.ShoppersIn(Night);
        Assert.True(there > 0);
        t.Life.LeaveMalls(Night);
        Assert.Equal(0, t.Life.ShoppersIn(Night));
        Assert.Equal(there, t.Everybody.Count(r => t.People.State[r] == ResidentState.FromShop));
    }
}
