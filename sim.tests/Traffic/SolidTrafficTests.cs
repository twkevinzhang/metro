using Xunit;

namespace OpenCity.Sim.Tests;

/// <summary>Traffic in which the vehicles on the road are the only record of the trips.</summary>
public class SolidTrafficTests
{
    private const int O = 20, Block = 8;

    private static void Line(RoadNetwork roads, int x0, int y0, int x1, int y1, byte lanes)
    {
        for (var x = x0; x <= x1; x++)
        for (var y = y0; y <= y1; y++)
        {
            var c = Grid.Index(new Int2(x, y));
            roads.Set(c, Math.Max(lanes, roads.Lanes[c]));
        }
    }

    /// <summary>Two halves of a town: homes in the west, work in the east, and the streets that join them.</summary>
    private static RoadNetwork Town(bool joined)
    {
        var roads = new RoadNetwork();
        byte Lanes(int i) => joined && i % 2 == 0 ? (byte)4 : (byte)2;
        for (var i = 0; i < 5; i++)
        {
            Line(roads, O, O + i * Block, O + 2 * Block, O + i * Block, Lanes(i));
            Line(roads, O + 3 * Block, O + i * Block, O + 5 * Block, O + i * Block, Lanes(i));
            if (joined || i == 2) Line(roads, O + 2 * Block, O + i * Block, O + 3 * Block, O + i * Block, Lanes(i));
        }
        for (var i = 0; i < 6; i++) Line(roads, O + i * Block, O, O + i * Block, O + 4 * Block, Lanes(i));
        return roads;
    }

    private static int Lot(RoadNetwork roads, Random rng, int x0, int x1)
    {
        while (true)
        {
            var c = Grid.Index(new Int2(rng.Next(O + x0, O + x1 + 1), rng.Next(O, O + 4 * Block + 1)));
            if (roads.Lanes[c] > 0 && !roads.IsIntersection(c) && roads.NeighborCount(c) == 2) return c;
        }
    }

    /// <summary>Everybody goes to work within an hour or so; gives back the mean trip in road seconds.</summary>
    private static double Rush(SolidTraffic s, RoadNetwork roads, int seed, int cars, float seconds, out int arrived)
    {
        var rng = new Random(seed);
        var due = new PriorityQueue<(int from, int to), double>();
        for (var i = 0; i < cars; i++)
            due.Enqueue((Lot(roads, rng, 0, 2 * Block), Lot(roads, rng, 3 * Block, 5 * Block)), s.Now + (rng.NextDouble() + rng.NextDouble()) * 600);
        double trips = 0;
        var n = 0;
        s.OnArrive = c => { trips += s.Now - c.Started; n++; };
        for (var end = s.Now + seconds; s.Now < end && n < cars;)
        {
            while (due.TryPeek(out var t, out var at) && at <= s.Now)
            {
                due.Dequeue();
                s.Send(t.from, t.to, SimWorld.KindCar, 0);
            }
            s.Step();
            Assert.Equal(0, s.Overlaps(0.3f));
        }
        arrived = n;
        return trips / Math.Max(1, n);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Sensible_streets_never_lock_up(int seed)
    {
        var roads = Town(true);
        var mean = Rush(new SolidTraffic(roads), roads, seed, 800, 4000, out var arrived);
        Assert.Equal(800, arrived);
        Assert.InRange(mean, 10, 180);
    }

    [Fact]
    public void Bad_streets_jam_and_better_ones_clear_the_jam()
    {
        var roads = Town(false);
        var s = new SolidTraffic(roads);
        var jammed = Rush(s, roads, 1, 800, 1500, out var arrived);
        var sensible = Town(true);
        Rush(new SolidTraffic(sensible), sensible, 1, 800, 1500, out var could);
        Assert.Equal(800, could);
        Assert.True(arrived < 700, $"{arrived} of 800 got through a single street");
        var standing = s.Cars.Count + s.Waiting;
        Assert.Equal(800 - arrived, standing);

        for (var i = 0; i < 5; i++) Line(roads, O + 2 * Block, O + i * Block, O + 3 * Block, O + i * Block, 4);
        for (var i = 0; i < 12000 && s.Cars.Count + s.Waiting > 0; i++) s.Step();
        Assert.Equal(0, s.Cars.Count + s.Waiting);
        var after = Rush(s, roads, 2, 800, 4000, out arrived);
        Assert.Equal(800, arrived);
        Assert.True(after < jammed / 2, $"{jammed:0} s before, {after:0} s after");
    }

    [Fact]
    public void A_vehicle_that_cannot_get_on_stays_where_it_is()
    {
        var roads = new RoadNetwork();
        Line(roads, 20, 20, 60, 20, 2);
        var s = new SolidTraffic(roads);
        var arrived = 0;
        s.OnArrive = _ => arrived++;
        for (var i = 0; i < 30; i++) s.Send(Grid.Index(new Int2(22, 20)), Grid.Index(new Int2(58, 20)), SimWorld.KindCar, i);
        for (var i = 0; i < 400; i++) s.Step();
        // the street is cut ahead of them
        roads.Set(Grid.Index(new Int2(50, 20)), 0);
        var lost = 0;
        s.OnLost = _ => lost++;
        var before = s.Cars.Count + s.Waiting + arrived;
        for (var i = 0; i < 60000; i++) s.Step();
        Assert.Equal(30, before);
        Assert.Equal(30, s.Cars.Count + s.Waiting + arrived + lost);
        Assert.True(s.Cars.Count > 0, "somebody is still standing at the gap");
    }

    [Fact]
    public void Nobody_enters_a_junction_that_cannot_be_left()
    {
        var roads = new RoadNetwork();
        Line(roads, 20, 30, 40, 30, 2);
        Line(roads, 30, 20, 30, 40, 2);
        var s = new SolidTraffic(roads);
        var beyond = Grid.Index(new Int2(39, 30));
        for (var i = 0; i < 2; i++) s.Send(Grid.Index(new Int2(28, 30)), beyond, SimWorld.KindCar, i);
        const float cell = Grid.CellMeters;
        for (var i = 0; i < 3000 && s.Cars.Count(c => c.X > 31 * cell) < 2; i++) s.Step();
        Assert.Equal(2, s.Cars.Count);
        // the street is torn up before those who are through the junction; more come and close up behind them
        roads.Set(Grid.Index(new Int2(35, 30)), 0);
        for (var i = 0; i < 40; i++) s.Send(Grid.Index(new Int2(22, 30)), Grid.Index(new Int2(34, 30)), SimWorld.KindCar, i);
        for (var i = 0; i < 9000; i++) s.Step();
        Assert.True(s.Cars.Count(c => c.X > 31 * cell && c.Y < 31 * cell) > 8, "the street beyond the junction is full");
        Assert.DoesNotContain(s.Cars, c => c.Still > 10 && Math.Abs(c.X - 30.5f * cell) < 4 && Math.Abs(c.Y - 30.5f * cell) < 4);
    }
}
