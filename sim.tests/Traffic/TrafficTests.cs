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
    public void OneWay_CarsUseDetour()
    {
        var r = new Run();
        r.W.PlaceRoad(new(10, 10), new(30, 10), 2);
        r.W.ToggleOneWay(new(20, 10)); // eastbound only
        r.W.Traffic.Spawn(Grid.Index(30, 10), Grid.Index(10, 10), 1, 0, r.Now);
        Assert.True(r.Arrivals.Single().failed);
    }

    [Fact]
    public void SendBack_ACarOnTheRoad_TurnsWhereItIsAndGoesHome()
    {
        var r = new Run();
        r.W.PlaceRoad(new(10, 10), new(60, 10), 2);
        r.W.Traffic.Spawn(Grid.Index(10, 10), Grid.Index(60, 10), 1, 0, r.Now);
        var views = new List<VehicleView>();
        float At()
        {
            r.W.Traffic.Snapshot(views);
            return views.Count == 0 ? 0 : views[0].X;
        }
        while (At() < 25 * Grid.CellMeters) r.Steps(1);
        var turned = At();

        Assert.Empty(r.W.Traffic.SendBack([TripOwner.Of(1)]));

        var furthest = turned;
        for (var i = 0; i < 4_000 && r.Arrivals.Count == 0; i++)
        {
            r.Steps(1);
            furthest = Math.Max(furthest, At());
        }
        Assert.False(Assert.Single(r.Arrivals).failed);
        // it swung round in the street: it did not first drive on to the end of the road, 35 cells further
        Assert.InRange(furthest, turned, turned + 6 * Grid.CellMeters);
    }

    [Fact]
    public void SendBack_ACarNotYetOnTheRoad_NeverSetsOut()
    {
        var r = new Run();
        r.W.PlaceRoad(new(10, 10), new(40, 10), 2);
        r.W.Traffic.Spawn(Grid.Index(10, 10), Grid.Index(40, 10), 1, 0, r.Now);

        Assert.Equal([TripOwner.Of(1)], r.W.Traffic.SendBack([TripOwner.Of(1)]));

        r.Steps(500);
        Assert.Equal((0, 0), (r.W.Traffic.Count, r.W.Traffic.PendingCount));
        Assert.Empty(r.Arrivals);
    }
}
