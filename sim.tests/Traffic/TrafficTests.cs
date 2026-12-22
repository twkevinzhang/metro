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
}
