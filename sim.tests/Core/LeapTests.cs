using OpenCity.Sim.Tests.City;

namespace OpenCity.Sim.Tests.Core;

/// <summary>A jump through time estimates every journey instead of driving it; the city itself goes by its usual rules.</summary>
public class LeapTests
{
    private const int Day = SimClock.TicksPerDay;

    private static SimWorld Town()
    {
        var w = MallTown.Create(homes: 16, factories: 12, malls: [(50, 2), (56, 1)]);
        MallTown.Grow(w, new(37, MallTown.Y - 1), ZoneType.Commercial, 1, low: true);
        w.Prebuild(5);
        return w;
    }

    private static void Jump(SimWorld w, long to)
    {
        var h = new SimHost(w);
        h.SkipTo(to);
        while (h.SkipProgress is not null) h.Pump(0.01);
        Assert.Null(h.LastError);
    }

    private static void Live(SimWorld w, long to)
    {
        while (w.Clock.Tick < to) w.Step();
    }

    [Fact]
    public void WhileLeaping_NobodyIsOnTheRoad_AndPeopleStillGetToWork()
    {
        var w = Town();
        w.BeginLeap();
        while (w.Clock.Tick < 4 * 60 * SimClock.TicksPerGameMinute)
        {
            w.Step();
            Assert.Equal(0, w.Traffic.Count);
        }
        Assert.Contains(w.Buildings, b => b is { ArrivalsToday: > 0 });
    }

    /// <summary>Seconds each of these trips takes, sent off one after the other; a failed one counts as endless.</summary>
    private static List<float> Drive(bool leap, int cars, double every)
    {
        var w = Town();
        w.Traffic.RemoveOwners(_ => true);
        var took = new List<float>();
        w.Traffic.OnArrive = (o, failed, s) => { if (o >= 0) took.Add(failed ? float.PositiveInfinity : s); };
        int from = Grid.Index(new(30, MallTown.Y)), to = Grid.Index(new(50, MallTown.Y));
        if (leap) w.Traffic.BeginLeap(0);
        var sent = 0;
        for (var now = 0.0; took.Count < cars; now += 0.2)
        {
            Assert.True(now < 4000, $"{took.Count} of {cars} arrived");
            while (sent < cars && sent * every <= now) w.Traffic.Spawn(from, to, sent++, SimWorld.KindCar, now);
            w.Traffic.Step(now, 0.2f);
        }
        return took;
    }

    [Fact]
    public void OnAnEmptyRoad_AnEstimatedDriveTakesAsLongAsARealOne()
    {
        float real = Drive(leap: false, 1, 1)[0], estimated = Drive(leap: true, 1, 1)[0];
        Assert.InRange(estimated / real, 0.75f, 1.35f);
    }

    /// <summary>More cars than the road takes: they queue, some give up, and none is left standing for ever.</summary>
    [Fact]
    public void ARush_JamsTheEstimatedRoadToo()
    {
        var alone = Drive(leap: true, 1, 1)[0];
        var rush = Drive(leap: true, 400, 0.2);
        var real = Drive(leap: false, 400, 0.2);
        static int Arrived(List<float> trips) => trips.Count(float.IsFinite);
        static string Say(List<float> trips) => $"{Arrived(trips)} arrived, {trips.Where(float.IsFinite).Average():F0} s";
        var got = $"estimated {Say(rush)}; real {Say(real)}; alone {alone:F0} s";
        Assert.InRange(Arrived(rush) / (float)Arrived(real), 0.7f, 1.35f);
        Assert.True(rush.Where(float.IsFinite).Average() > alone * 1.5f, got);
    }

    /// <summary>Cars that get over a crossing of two four-lane streets in ten minutes, with more waiting on every side than it takes; a third each go straight on, right and left if they turn at all.</summary>
    private static int Crossed(bool leap, bool turning)
    {
        var w = SimWorld.CreateEmpty(1);
        w.PlaceRoad(new(30, 50), new(70, 50), 4);
        w.PlaceRoad(new(50, 30), new(50, 70), 4);
        int[] ends = [Grid.Index(30, 50), Grid.Index(50, 30), Grid.Index(70, 50), Grid.Index(50, 70)];
        foreach (var e in ends) w.Traffic.Exits[e] = true;
        var rng = new Random(5);
        var under = new int[4];
        int sent = 0, over = 0;
        var now = 0.0;
        w.Traffic.OnArrive = (o, failed, _) =>
        {
            under[o % 4]--;
            if (!failed && now > 300) over++;
        };
        if (leap) w.Traffic.BeginLeap(0);
        while (now < 900)
        {
            for (var a = 0; a < 4; a++)
                for (; under[a] < 120; under[a]++) w.Traffic.Spawn(ends[a], ends[(a + (turning ? 1 + rng.Next(3) : 2)) % 4], sent++ * 4 + a, SimWorld.KindCar, now);
            now += 0.2;
            w.Traffic.Step(now, 0.2f);
        }
        return over;
    }

    /// <summary>Turning cars leave by one lane and hold up the other side: a crossing takes far fewer of them, estimated or not.</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public void AFullCrossing_LetsAboutAsManyOverAsARealOne(bool turning)
    {
        int estimated = Crossed(leap: true, turning), real = Crossed(leap: false, turning);
        Assert.True(estimated / (float)real is > 0.6f and < 1.6f, $"estimated {estimated}, real {real}");
    }

    /// <summary>Whoever is under way when the leap begins arrives once, with the time already lost counted.</summary>
    [Fact]
    public void JourneysUnderWay_AreFinished_NotForgotten()
    {
        var w = Town();
        Live(w, 2 * 60 * SimClock.TicksPerGameMinute);
        while (w.Traffic.Count < 5) w.Step();
        var left = w.Traffic.Count + w.Traffic.PendingCount;
        var arrived = 0;
        var before = w.Traffic.OnArrive;
        w.Traffic.OnArrive = (o, f, s) => { arrived++; Assert.False(f); };
        w.Traffic.BeginLeap(w.Clock.PhysicsSeconds);
        Assert.Equal(0, w.Traffic.Count);
        for (var t = 0.0; t < 2000; t += 0.2) w.Traffic.Step(w.Clock.PhysicsSeconds + t, 0.2f);
        Assert.Equal(left, arrived);
        w.Traffic.OnArrive = before;
    }

    [Fact]
    public void AfterTheJump_CarsAreOnTheStreets()
    {
        var w = Town();
        // a quarter past eight on the second morning
        Jump(w, Day + (2 * 60 + 15) * SimClock.TicksPerGameMinute);
        Assert.False(w.Leaping);
        Assert.True(w.Traffic.Count > 0);
    }

    /// <summary>The jump must end about where waiting would have: people, money, shops.</summary>
    [Fact]
    public void ThreeDaysAhead_TheCityIsNearlyAsIfLived()
    {
        SimWorld jumped = Town(), lived = Town();
        const long to = 3 * Day + Day / 4;
        Jump(jumped, to);
        Live(lived, to);
        static float Off(double a, double b) => (float)(Math.Abs(a - b) / Math.Max(1, Math.Abs(b)));
        static int Customers(SimWorld w) => w.Buildings.Where(b => b is { IsMall: true }).Sum(b => b!.RecentCustomers.Sum());
        var got = $"population {jumped.Population}/{lived.Population}, jobs filled {jumped.Employed}/{lived.Employed}, money {jumped.Budget.Money}/{lived.Budget.Money}, customers {Customers(jumped)}/{Customers(lived)}";
        Assert.True(Customers(lived) > 50, got);
        Assert.True(Off(jumped.Population, lived.Population) < 0.05, got);
        Assert.True(Off(jumped.Employed, lived.Employed) < 0.05, got);
        Assert.True(Off(jumped.Budget.Money, lived.Budget.Money) < 0.05, got);
        Assert.True(Off(Customers(jumped), Customers(lived)) < 0.15, got);
    }

    /// <summary>The demo city jams badly in its second rush hour; there the estimate is furthest off.</summary>
    [Fact]
    public void EvenAJammedCity_IsFoundAboutAsItWouldHaveBeen()
    {
        SimWorld jumped = DemoCity.Create(3), lived = DemoCity.Create(3);
        const long to = Day + 6 * 60 * SimClock.TicksPerGameMinute;
        Jump(jumped, to);
        Live(lived, to);
        static float Off(double a, double b) => (float)(Math.Abs(a - b) / Math.Max(1, Math.Abs(b)));
        var got = $"population {jumped.Population}/{lived.Population}, money {jumped.Budget.Money}/{lived.Budget.Money}, cars {jumped.Traffic.Count}/{lived.Traffic.Count}";
        Assert.True(Off(jumped.Population, lived.Population) < 0.05, got);
        Assert.True(Off(jumped.Budget.Money, lived.Budget.Money) < 0.1, got);
        Assert.True(jumped.Traffic.Count > lived.Traffic.Count / 4, got);
    }

    /// <summary>Roads torn out under those who are on them: their trips fail or go another way, and the city lives on.</summary>
    [Theory]
    [InlineData(1), InlineData(2), InlineData(3), InlineData(4), InlineData(5), InlineData(6)]
    public void RoadsChangedDuringALeap_StrandNobody(int seed)
    {
        var w = DemoCity.Create(3);
        Live(w, 60 * SimClock.TicksPerGameMinute);
        w.BeginLeap();
        Live(w, 2 * 60 * SimClock.TicksPerGameMinute);
        var rng = new Random(seed);
        var roads = Enumerable.Range(0, Grid.CellCount).Where(c => w.Roads.Lanes[c] > 0 && !w.Roads.Highway[c]).ToArray();
        for (var i = 0; i < 12; i++)
        {
            w.BeginLeap();
            var c = Grid.FromIndex(roads[rng.Next(roads.Length)]);
            w.Bulldoze(c, new(c.X + 1, c.Y + 1));
            for (var k = 0; k < 500; k++) w.Step();
        }
        w.EndLeap();
        // three in the morning: whoever set out has arrived or given up
        Live(w, 21 * 60 * SimClock.TicksPerGameMinute);
        var p = w.People;
        var under = Enumerable.Range(0, p.Capacity).Count(r => p.Alive[r] && p.State[r] is ResidentState.ToWork or ResidentState.ToHome);
        Assert.True(under < w.Population / 50, $"{under} of {w.Population} still under way");
    }

    [Fact]
    public void BankruptcyOnTheWay_EndsTheJumpThere()
    {
        var w = Town();
        w.Budget.Money = -10_000_000;
        Jump(w, 20 * Day);
        Assert.True(w.Budget.Bankrupt);
        Assert.InRange(w.Clock.Tick, 1, 19 * Day);
        Assert.False(w.Leaping);
    }

    [Fact]
    public void ACitySavedRightAfterAJump_Loads()
    {
        var w = Town();
        Jump(w, Day);
        using var s = new MemoryStream();
        SaveGame.Save(w, s);
        s.Position = 0;
        var back = SaveGame.Load(s);
        Assert.Equal(w.Clock.Tick, back.Clock.Tick);
        Assert.Equal(w.Population, back.Population);
    }
}
