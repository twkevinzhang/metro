using OpenCity.Sim;

namespace OpenCity.Sim.Tests.TrafficTests;

public class TrafficTests
{
    private sealed class Run
    {
        public readonly SimWorld W = SimWorld.CreateEmpty(1);
        public readonly List<(int owner, bool failed, float t)> Arrivals = [];
        public double Now;

        public Run() => W.Traffic.OnArrive = (o, f, t) => Arrivals.Add((o, f, t));

        public void Steps(int n)
        {
            for (var i = 0; i < n; i++)
            {
                Now += SimClock.PhysicsPerTick;
                W.Traffic.Step(Now, (float)SimClock.PhysicsPerTick);
            }
        }
    }

    [Fact]
    public void Car_TravelsStraightRoad_Arrives()
    {
        var r = new Run();
        r.W.PlaceRoad(new(10, 10), new(30, 10), 2);
        r.W.Traffic.Spawn(Grid.Index(10, 10), Grid.Index(30, 10), 7, 0, r.Now);
        r.Steps(400); // 80 s, 480 m at <=11 m/s needs ~45 s
        Assert.Single(r.Arrivals);
        Assert.Equal(7, r.Arrivals[0].owner);
        Assert.False(r.Arrivals[0].failed);
        Assert.InRange(r.Arrivals[0].t, 40, 60);
    }

    [Fact]
    public void Queue_FollowingCarRespectsGap()
    {
        var r = new Run();
        r.W.PlaceRoad(new(10, 10), new(30, 10), 2);
        for (var i = 0; i < 5; i++) r.W.Traffic.Spawn(Grid.Index(10, 10), Grid.Index(30, 10), i, 0, r.Now);
        var views = new List<VehicleView>();
        for (var k = 0; k < 100; k++)
        {
            r.Steps(1);
            r.W.Traffic.Snapshot(views);
            var xs = views.Select(v => v.X).OrderBy(x => x).ToArray();
            for (var i = 1; i < xs.Length; i++) Assert.True(xs[i] - xs[i - 1] >= SolidTraffic.LengthOf(SimWorld.KindCar), $"gap {xs[i] - xs[i - 1]}");
        }
        r.Steps(600);
        Assert.Equal(5, r.Arrivals.Count(a => !a.failed));
    }

    [Fact]
    public void Signal_RedBlocksEntry()
    {
        var r = new Run();
        // cross at (20,10)
        r.W.PlaceRoad(new(10, 10), new(30, 10), 2);
        r.W.PlaceRoad(new(20, 5), new(20, 15), 2);
        var cross = Grid.Index(20, 10);
        Assert.True(r.W.Roads.IsIntersection(cross));
        // two streams; both must eventually get through
        for (var i = 0; i < 4; i++)
        {
            r.W.Traffic.Spawn(Grid.Index(10, 10), Grid.Index(30, 10), i, 0, r.Now);
            r.W.Traffic.Spawn(Grid.Index(20, 5), Grid.Index(20, 15), 100 + i, 0, r.Now);
        }
        var crossedWhileRed = false;
        var views = new List<VehicleView>();
        for (var k = 0; k < 1500; k++)
        {
            r.Steps(1);
            r.W.Traffic.Snapshot(views);
            foreach (var v in views)
            {
                // vertical car inside the box while horizontal is green, ahead of its stop line
                var inBoxY = v.Z > 10 * 24 + 4 && v.Z < 11 * 24 - 4;
                if (v.Dir == (byte)Dir4.S && inBoxY && Math.Abs(v.X - 20.5f * 24) < 8 && r.W.Traffic.IsGreen(cross, (int)Dir4.E) && v.Speed > 0 && v.Z < 10 * 24 + 12 + 1)
                    crossedWhileRed = true;
            }
        }
        Assert.Equal(8, r.Arrivals.Count(a => !a.failed));
        Assert.False(crossedWhileRed);
    }

    [Fact]
    public void Congestion_RaisesLinkCost_PathfinderAvoids()
    {
        var r = new Run();
        // two parallel routes from (10,10) to (30,10): direct y=10, detour via y=14
        r.W.PlaceRoad(new(10, 10), new(30, 10), 2);
        r.W.PlaceRoad(new(10, 10), new(10, 14), 2);
        r.W.PlaceRoad(new(10, 14), new(30, 14), 2);
        r.W.PlaceRoad(new(30, 10), new(30, 14), 2);
        var start = Grid.Index(10, 10);
        var dest = Grid.Index(30, 10);
        Assert.Equal(RoadNetwork.LinkId(start, (int)Dir4.E), r.W.Traffic.Paths.NextLink(start, dest));
        // jam the direct road by forcing its links to crawl
        var ema = typeof(OpenCity.Sim.Traffic).GetField("_linkSpeedEma", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var arr = (float[])ema.GetValue(r.W.Traffic)!;
        for (var x = 11; x < 30; x++) arr[RoadNetwork.LinkId(Grid.Index(x, 10), (int)Dir4.E)] = 0.5f;
        r.W.Traffic.Paths.Epoch++;
        Assert.Equal(RoadNetwork.LinkId(start, (int)Dir4.S), r.W.Traffic.Paths.NextLink(start, dest));
    }

    [Fact]
    public void Bulldoze_UnderTraffic_ReroutesOrRemoves()
    {
        var r = new Run();
        r.W.PlaceRoad(new(10, 10), new(40, 10), 2);
        for (var i = 0; i < 10; i++) r.W.Traffic.Spawn(Grid.Index(10, 10), Grid.Index(40, 10), i, 0, r.Now);
        r.Steps(100);
        r.W.Bulldoze(new(25, 10), new(25, 10));
        r.Steps(1000);
        Assert.Equal(0, r.W.Traffic.Count);
        Assert.Equal(0, r.W.Traffic.PendingCount);
        Assert.Equal(10, r.Arrivals.Count);
        Assert.All(r.Arrivals, a => Assert.True(a.failed));
    }

    [Fact]
    public void Unreachable_MarksCommuteFailed()
    {
        var r = new Run();
        r.W.PlaceRoad(new(10, 10), new(15, 10), 2);
        r.W.PlaceRoad(new(30, 10), new(35, 10), 2);
        r.W.Traffic.Spawn(Grid.Index(10, 10), Grid.Index(35, 10), 1, 0, r.Now);
        Assert.Single(r.Arrivals);
        Assert.True(r.Arrivals[0].failed);
        Assert.Equal(0, r.W.Traffic.Count);
    }

    [Fact]
    public void OneWay_CarsUseDetour()
    {
        var r = new Run();
        r.W.PlaceRoad(new(10, 10), new(30, 10), 2);
        r.W.ToggleOneWay(new(20, 10)); // eastbound only
        r.W.Traffic.Spawn(Grid.Index(30, 10), Grid.Index(10, 10), 1, 0, r.Now);
        Assert.True(r.Arrivals.Single().failed);
    }

    [Fact]
    public void Paths_ToAThousandPlaces_AreNotRebuiltWhileTrafficIsUnchanged()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 100_000_000;
        for (var y = 20; y < 120; y += 5) Assert.True(w.PlaceRoad(new Int2(40, y), new Int2(110, y), 2));
        Assert.True(w.PlaceRoad(new Int2(40, 20), new Int2(40, 115), 2));
        var places = Enumerable.Range(0, Grid.CellCount).Where(c => w.Roads.Lanes[c] > 0).Take(1200).ToList();
        Assert.Equal(1200, places.Count);
        foreach (var d in places) w.Traffic.Paths.NextLink(places[0], d);
        var built = w.Traffic.Paths.TreesBuilt;
        foreach (var d in places) w.Traffic.Paths.NextLink(places[0], d);
        Assert.Equal(built, w.Traffic.Paths.TreesBuilt);
    }

    /// <summary>Mean seconds of trips over a crossing, one every 7.3 s, driven or estimated, under fixed lights or not.</summary>
    private static double OverACrossing(bool leap, bool fixedSignals)
    {
        var w = SimWorld.CreateEmpty(1);
        w.PlaceRoad(new(10, 10), new(30, 10), 2);
        w.PlaceRoad(new(20, 5), new(20, 15), 2);
        w.Traffic.FixedSignals = fixedSignals;
        var took = new List<float>();
        w.Traffic.OnArrive = (_, failed, t) => took.Add(failed ? float.PositiveInfinity : t);
        if (leap) w.Traffic.BeginLeap(0);
        var sent = 0;
        for (var now = 0.0; took.Count < 20; now += 0.2)
        {
            Assert.True(now < 2000, $"{took.Count} arrived");
            if (sent < 20 && sent * 7.3 <= now) w.Traffic.Spawn(Grid.Index(10, 10), Grid.Index(30, 10), sent++, SimWorld.KindCar, now);
            w.Traffic.Step(now, 0.2f);
        }
        Assert.All(took, t => Assert.True(float.IsFinite(t)));
        return took.Average();
    }

    /// <summary>Under fixed lights an estimated trip waits out its red as a driven one does, where the actuated light lets it straight through.</summary>
    [Fact]
    public void FixedLights_EstimatedTripsWaitAtRedsToo()
    {
        double real = OverACrossing(false, true), estimated = OverACrossing(true, true), actuated = OverACrossing(true, false);
        Assert.InRange(estimated / real, 0.8, 1.25);
        Assert.True(estimated > actuated + 3, $"fixed {estimated:F1} s, actuated {actuated:F1} s, driven {real:F1} s");
    }
}
