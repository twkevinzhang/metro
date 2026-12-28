namespace OpenCity.Sim.Tests;

/// <summary>Traffic in which the vehicles on the road are the only record of the trips.</summary>
public class SolidTrafficTests
{
    private const int O = 20, Block = 8;
    /// <summary>Metres a second that nothing on a street is faster than: whatever moves further in a step has jumped.</summary>
    private const float Fastest = 30;

    private static int Steps(float seconds) => (int)MathF.Round(seconds / SolidTraffic.StepSeconds);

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

    /// <summary>Streets of their own, without a city: drivers go by how fast traffic has been.</summary>
    private static SolidTraffic Streets(RoadNetwork roads)
    {
        var speed = new float[Grid.CellCount * 4];
        var paths = new Pathfinder(roads, l => speed[l] > 0 ? speed[l] : roads.SpeedLimit(l));
        return new SolidTraffic(roads, speed, _ => paths);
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
                s.Send(t.from, t.to, VehicleKinds.Car, 0, s.Now);
            }
            s.Step();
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
        var mean = Rush(Streets(roads), roads, seed, 800, 4000, out var arrived);
        Assert.Equal(800, arrived);
        Assert.InRange(mean, 10, 180);
    }

    /// <summary>Everybody drives out of a building and into another, some across a lane where buses run from stop to stop, and all of them get there.</summary>
    [Theory]
    [InlineData(29)]
    [InlineData(54)]
    [InlineData(75)]
    public void Nor_do_streets_with_driveways_and_buses(int seed)
    {
        var roads = new RoadNetwork();
        for (var i = 0; i < 5; i++)
        {
            Line(roads, O, O + i * 5, O + 20, O + i * 5, i == 2 ? (byte)6 : (byte)2);
            Line(roads, O + i * 5, O, O + i * 5, O + 20, i == 2 ? (byte)6 : (byte)2);
        }
        for (var i = 0; i <= 20; i++)
            foreach (var c in new[] { Grid.Index(O + i, O + 10), Grid.Index(O + 10, O + i) }) roads.BusLane[c] = true;
        var s = Streets(roads);
        Array.Fill(s.Lots, 0);
        int[][] lines = [[Grid.Index(O + 2, O + 10), Grid.Index(O + 12, O + 10), Grid.Index(O + 18, O + 10)], [Grid.Index(O + 10, O + 2), Grid.Index(O + 12, O + 10), Grid.Index(O + 10, O + 18)]];
        var rng = new Random(seed);
        int Any()
        {
            while (true)
                if (Grid.Index(O + rng.Next(21), O + rng.Next(21)) is var c && roads.Lanes[c] > 0 && !roads.IsIntersection(c) && roads.NeighborCount(c) == 2) return c;
        }
        // the side of a street without a road, now one and now the other
        int Side(int cell, int n) => roads.IsRoad(Grid.Neighbor(cell, 0)) ? n % 2 == 0 ? 1 : 3 : n % 2 == 0 ? 0 : 2;
        var there = 0;
        var calls = new PriorityQueue<Car, double>();
        s.OnArrive = c => { if (c.Kind == VehicleKinds.Bus) calls.Enqueue(c, s.Now + 10); else there++; };
        for (var b = 0; b < 12; b++) s.Send(lines[b % 2][0], lines[b % 2][1], VehicleKinds.Bus, b, 0);
        const int Cars = 900;
        var sent = 0;
        while (s.Now < 3600 && there < Cars)
        {
            if (sent < Cars && sent < s.Now * 0.6 && (Any(), Any()) is var (from, to) && from != to)
                s.Send(from, to, ++sent % 4 == 0 ? VehicleKinds.Truck : VehicleKinds.Car, 100 + sent, s.Now, ends: new(Side(from, sent), 0, Side(to, sent / 2), 0, false));
            while (calls.TryPeek(out var bus, out var at) && at <= s.Now)
            {
                calls.Dequeue();
                var line = lines[bus.Owner % 2];
                s.Send(bus.Dest, line[(Array.IndexOf(line, bus.Dest) + 1) % line.Length], VehicleKinds.Bus, bus.Owner, s.Now);
            }
            s.Step();
        }
        Assert.True(there == Cars, $"{there} of {sent} got there; {s.Cars.Count(c => c.Still > 60)} stand still");
    }

    [Fact]
    public void Bad_streets_jam_and_better_ones_clear_the_jam()
    {
        var roads = Town(false);
        var s = Streets(roads);
        var jammed = Rush(s, roads, 1, 800, 1500, out var arrived);
        var sensible = Town(true);
        Rush(Streets(sensible), sensible, 1, 800, 1500, out var could);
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
    public void When_the_road_is_cut_they_turn_back()
    {
        var roads = new RoadNetwork();
        Line(roads, 20, 20, 60, 20, 2);
        var s = Streets(roads);
        int arrived = 0, back = 0, lost = 0;
        s.OnArrive = c => _ = c.TurnedBack ? back++ : arrived++;
        s.OnLost = _ => lost++;
        for (var i = 0; i < 30; i++) s.Send(Grid.Index(new Int2(22, 20)), Grid.Index(new Int2(58, 20)), VehicleKinds.Car, i, s.Now);
        for (var i = Steps(400 / 15f); i > 0; i--) s.Step();
        var driving = s.Cars.Count;
        Assert.InRange(driving, 3, 29);
        roads.Set(Grid.Index(new Int2(50, 20)), 0);
        for (var i = 0; i < 6000; i++) s.Step();
        Assert.Equal(0, s.Cars.Count + s.Waiting);
        Assert.Equal(driving, back);
        // those who had not left yet stay at home
        Assert.Equal(30 - driving, lost);
        Assert.Equal(0, arrived);
    }

    /// <summary>
    /// Cars and lorries from every side into every other, over one crossing of two narrow streets: they turn where they can
    /// steer, without swinging into whoever waits on the street they turn into, and all of them get through.
    /// </summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    public void A_narrow_crossing_never_locks_up(int seed, bool lights)
    {
        var roads = new RoadNetwork();
        Line(roads, O - 15, O, O + 15, O, 2);
        Line(roads, O, O - 15, O, O + 15, 2);
        var s = Streets(roads);
        s.FixedSignals = lights;
        int[] ends = [Grid.Index(O - 13, O), Grid.Index(O + 13, O), Grid.Index(O, O - 13), Grid.Index(O, O + 13)];
        var rng = new Random(seed);
        var there = 0;
        s.OnArrive = _ => there++;
        for (var n = 0; n < 400; n++)
        {
            var a = rng.Next(4);
            var b = rng.Next(3);
            s.Send(ends[a], ends[b >= a ? b + 1 : b], n % 3 == 0 ? VehicleKinds.Truck : VehicleKinds.Car, n, s.Now);
            for (var i = 0; i < 8; i++) s.Step();
        }
        for (var i = 0; i < 27000 && there < 400; i++) s.Step();
        Assert.True(there == 400, $"{there} of 400 got through; {s.Cars.Count(c => c.Still > 60)} stand still");
    }

    /// <summary>However bad the jam, the crossing itself is kept clear for the others.</summary>
    [Fact]
    public void Nobody_stops_on_a_junction()
    {
        var roads = Town(false);
        var s = Streets(roads);
        var rng = new Random(1);
        for (var i = 0; i < 900; i++) s.Send(Lot(roads, rng, 0, 2 * Block), Lot(roads, rng, 3 * Block, 5 * Block), VehicleKinds.Car, i, 0);
        var blocking = 0;
        var before = new HashSet<Car>();
        for (var i = 0; i < 9000; i++)
        {
            s.Step();
            if (i % 150 != 0) continue;
            var now = s.Cars.Where(c => roads.IsIntersection(Grid.Index(new Int2((int)(c.X / 24), (int)(c.Y / 24)))) && Math.Abs(c.X % 24 - 12) < 3 && Math.Abs(c.Y % 24 - 12) < 3).ToHashSet();
            blocking += now.Count(before.Contains);
            before = now;
        }
        Assert.True(s.Cars.Count > 100, "still jammed");
        Assert.Equal(0, blocking);
    }

    private static bool OnRoad(RoadNetwork roads, Car c) => roads.Lanes[Grid.Index(new Int2((int)(c.X / 24), (int)(c.Y / 24)))] > 0;

    /// <summary>Nobody appears on the street or vanishes from it: they come out of a building and drive into one, on whichever side it stands.</summary>
    [Theory]
    [InlineData(19, 21)]
    [InlineData(21, 19)]
    [InlineData(21, 21)]
    [InlineData(19, 19)]
    public void They_come_out_of_a_building_and_go_into_one(int fromY, int toY)
    {
        var roads = new RoadNetwork();
        Line(roads, 20, 20, 60, 20, 4);
        var s = Streets(roads);
        foreach (var lot in new[] { Grid.Index(25, fromY), Grid.Index(50, toY) }) s.Lots[lot] = 7;
        static int Side(int y) => (int)(y > 20 ? Dir4.S : Dir4.N);
        Int2? last = null;
        var done = 0;
        s.OnArrive = c => { last = new Int2((int)(c.X / 24), (int)(c.Y / 24)); done++; };
        foreach (var kind in new[] { VehicleKinds.Car, VehicleKinds.Truck })
        {
            s.Send(Grid.Index(new Int2(25, 20)), Grid.Index(new Int2(50, 20)), kind, 0, s.Now, ends: new(Side(fromY), 7, Side(toY), 7, false));
            var seen = false;
            float x = 0, y = 0;
            for (var i = 0; i < 3000 && s.Cars.Count + s.Waiting > 0; i++)
            {
                s.Step();
                if (s.Cars.Count == 0) continue;
                var c = s.Cars[0];
                if (!seen) Assert.Equal(new Int2(25, fromY), new Int2((int)(c.X / 24), (int)(c.Y / 24)));
                else Assert.True(MathF.Sqrt((c.X - x) * (c.X - x) + (c.Y - y) * (c.Y - y)) < Fastest * SolidTraffic.StepSeconds, "it jumped");
                (seen, x, y) = (true, c.X, c.Y);
            }
            Assert.Equal(new Int2(50, toY), last);
        }
        Assert.Equal(2, done);
    }

    /// <summary>Two buildings face each other across one cell of the street.</summary>
    [Fact]
    public void Two_buildings_on_one_street_cell_each_get_their_own_cars()
    {
        var roads = new RoadNetwork();
        Line(roads, 20, 20, 60, 20, 2);
        var s = Streets(roads);
        (s.Lots[Grid.Index(50, 19)], s.Lots[Grid.Index(50, 21)]) = (1, 2);
        var went = new Dictionary<int, int>();
        s.OnArrive = c => went[c.Owner] = (int)(c.Y / 24);
        for (var i = 0; i < 10; i++)
            s.Send(Grid.Index(i < 5 ? 25 : 58, 20), Grid.Index(50, 20), VehicleKinds.Car, i, s.Now, ends: i % 2 == 0 ? new(-1, -1, (int)Dir4.N, 1, false) : new(-1, -1, (int)Dir4.S, 2, false));
        while (went.Count < 10 && s.Now < 600) s.Step();
        Assert.Equal(10, went.Count);
        Assert.All(went, w => Assert.Equal(w.Key % 2 == 0 ? 19 : 21, w.Value));
    }

    [Fact]
    public void Whoever_is_bound_for_a_building_that_is_gone_stops_in_the_street()
    {
        var roads = new RoadNetwork();
        Line(roads, 20, 20, 60, 20, 2);
        var s = Streets(roads);
        (s.Lots[Grid.Index(50, 19)], s.Lots[Grid.Index(50, 21)]) = (1, 2);
        var went = new List<int>();
        s.OnArrive = c => went.Add((int)(c.Y / 24));
        s.Send(Grid.Index(25, 20), Grid.Index(50, 20), VehicleKinds.Car, 0, s.Now, ends: new(-1, -1, (int)Dir4.S, 2, false));
        for (var i = 0; i < 20; i++) s.Step();
        // another one stands there by the time it comes
        s.Lots[Grid.Index(50, 21)] = 3;
        while (went.Count < 1 && s.Now < 600) s.Step();
        Assert.Equal([20], went);
    }

    /// <summary>
    /// A street from the west that bends to the south at (50, 20), or ends there. Whoever drives in or out keeps to the driveway,
    /// on his own side of it, all the while he crosses the edge of the lot.
    /// </summary>
    [Theory]
    [InlineData("street", Dir4.S)]
    [InlineData("street", Dir4.N)]
    [InlineData("end", Dir4.E)]
    [InlineData("end", Dir4.S)]
    [InlineData("bend", Dir4.E)]
    [InlineData("bend", Dir4.N)]
    [InlineData("junctions", Dir4.N)]
    public void They_keep_to_their_side_of_the_driveway(string what, Dir4 side)
    {
        List<string> bad = [];
        foreach (byte lanes in new byte[] { 2, 4, 6 })
        foreach (var kind in new[] { VehicleKinds.Car, VehicleKinds.Truck, VehicleKinds.Bus })
        foreach (var fromEast in new[] { false, true })
        {
            var roads = new RoadNetwork();
            Line(roads, 30, 20, 50, 20, lanes);
            if (what is "street" or "junctions") Line(roads, 50, 20, 70, 20, lanes);
            if (what == "bend") Line(roads, 50, 20, 50, 40, lanes);
            if (what == "junctions")
            {
                Line(roads, 49, 10, 49, 30, lanes);
                Line(roads, 51, 10, 51, 30, lanes);
            }
            if (fromEast && what == "end") continue;
            int there = Grid.Index(50, 20), away = !fromEast ? Grid.Index(35, 20) : what == "bend" ? Grid.Index(50, 35) : Grid.Index(65, 20);
            var s = Streets(roads);
            s.Lots[Grid.Neighbor(there, (int)side)] = 7;
            var arrived = 0;
            var inside = false;
            s.OnArrive = c => inside = arrived++ == 0 && (int)(c.X / 24) + (int)(c.Y / 24) * Grid.Size == Grid.Neighbor(there, (int)side);
            var buses = kind == VehicleKinds.Bus;
            float middle = Driveways.Offset(roads, there, (int)side, buses), half = (buses ? Driveways.BusWidth : Driveways.Width) / 2;
            var (u, v) = (Dirs.Offsets[(int)side], Dirs.Offsets[((int)side + 1) & 3]);
            foreach (var leaving in new[] { false, true })
            {
                s.Send(leaving ? there : away, leaving ? away : there, kind, 0, s.Now, ends: leaving ? new((int)side, 7, -1, -1, true) : new(-1, -1, (int)side, 7, false));
                var crossed = 0;
                float worst = 0, wrong = 0;
                for (var i = 0; i < 1500 && s.Cars.Count + s.Waiting > 0; i++)
                {
                    s.Step();
                    if (s.Cars.Count == 0) continue;
                    var c = s.Cars[0];
                    float dx = c.X - 50.5f * 24, dy = c.Y - 20.5f * 24, deep = dx * u.X + dy * u.Y, along = dx * v.X + dy * v.Y - middle;
                    if (Math.Abs(deep - 12) > c.HalfL) continue;
                    crossed++;
                    // the corners that are over the edge of the lot
                    float cu = c.C * u.X + c.S * u.Y, cv = c.C * v.X + c.S * v.Y;
                    foreach (var (l, w) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
                        if (deep + l * c.HalfL * cu - w * c.HalfW * cv > 12) worst = Math.Max(worst, Math.Abs(along + l * c.HalfL * cv + w * c.HalfW * cu) - half);
                    // the way in is on the right of who looks at the building
                    if (Math.Abs(deep - 12) < 1) wrong = Math.Max(wrong, leaving ? along : -along);
                }
                // with a junction on either side the long ones need all of the driveway to turn in
                if (what == "junctions" ? worst > 1.5f : worst > 0.1f || wrong > 0.3f) bad.Add($"{what} {side} {lanes} lanes, kind {kind}, from {(fromEast ? "the far side" : "the west")}, {(leaving ? "out" : "in")}: {worst:0.00} beyond, {wrong:0.00} over");
                if (crossed == 0) bad.Add($"{what} {side} {lanes} lanes, kind {kind}, from {(fromEast ? "the far side" : "the west")}, {(leaving ? "out" : "in")}: never crossed the edge of the lot");
                if (!leaving) Assert.True(inside || crossed == 0);
            }
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    [Fact]
    public void A_dead_end_is_driven_into_straight_ahead()
    {
        var roads = new RoadNetwork();
        Line(roads, 20, 20, 50, 20, 2);
        var s = Streets(roads);
        (s.Lots[Grid.Index(51, 20)], s.Lots[Grid.Index(50, 21)]) = (1, 2);
        var went = new List<Int2>();
        s.OnArrive = c => went.Add(new((int)(c.X / 24), (int)(c.Y / 24)));
        s.Send(Grid.Index(25, 20), Grid.Index(50, 20), VehicleKinds.Car, 0, s.Now, ends: new(-1, -1, (int)Dir4.E, 1, false));
        while (went.Count < 1 && s.Now < 600) s.Step();
        Assert.Equal([new Int2(51, 20)], went);
    }

    /// <summary>A bus at its stop is still there, and those behind it wait; then it drives on, or turns round.</summary>
    [Theory]
    [InlineData(2, 40, 55)]
    [InlineData(2, 40, 25)]
    [InlineData(4, 40, 25)]
    [InlineData(6, 40, 25)]
    public void A_bus_stands_at_its_stop_and_drives_on_from_there(byte lanes, int stop, int next)
    {
        var roads = new RoadNetwork();
        Line(roads, 20, 20, 60, 20, lanes);
        var s = Streets(roads);
        var calls = 0;
        s.OnArrive = _ => calls++;
        s.Send(Grid.Index(new Int2(25, 20)), Grid.Index(new Int2(stop, 20)), VehicleKinds.Bus, 7, s.Now);
        for (var i = 0; i < 2000 && calls == 0; i++) s.Step();
        for (var i = 0; i < 300; i++) s.Step();
        var bus = Assert.Single(s.Cars);
        Assert.Equal(1, calls);
        Assert.InRange(bus.X / 24, stop, stop + 1);
        s.Send(Grid.Index(new Int2(stop, 20)), Grid.Index(new Int2(next, 20)), VehicleKinds.Bus, 7, s.Now);
        for (var i = 0; i < 2000 && calls == 1; i++)
        {
            float x = bus.X, y = bus.Y;
            s.Step();
            Assert.Same(bus, Assert.Single(s.Cars));
            Assert.True(Math.Abs(bus.X - x) + Math.Abs(bus.Y - y) < Fastest * SolidTraffic.StepSeconds, "it jumped");
        }
        Assert.Equal(2, calls);
        Assert.InRange(bus.X / 24, next - 0.1f, next + 1.1f);
    }

    /// <summary>The light shows who has the turn; while the last ones are still crossing the other way nobody has.</summary>
    [Fact]
    public void Lights_show_whose_turn_it_is()
    {
        var roads = Town(true);
        var s = Streets(roads);
        var rng = new Random(2);
        for (var i = 0; i < 300; i++) s.Send(Lot(roads, rng, 0, 2 * Block), Lot(roads, rng, 3 * Block, 5 * Block), VehicleKinds.Car, i, 0);
        int greens = 0, crossings = 0;
        var cells = Enumerable.Range(0, Grid.CellCount).Where(roads.IsIntersection).ToArray();
        var was = s.Cars.ToDictionary(c => c, c => c.Crossing);
        for (var i = 0; i < 3000; i++)
        {
            s.Step();
            foreach (var cell in cells)
            {
                bool ew = s.Light(cell, 0) || s.Light(cell, 2), ns = s.Light(cell, 1) || s.Light(cell, 3);
                Assert.False(ew && ns, "both streets have green");
                if (ew || ns) greens++;
            }
            foreach (var c in s.Cars)
            {
                if (c.Crossing && was.TryGetValue(c, out var before) && !before) crossings++;
                was[c] = c.Crossing;
            }
        }
        Assert.True(greens > 1000 && crossings > 200, $"{greens} {crossings}");
    }

    /// <summary>Whoever waits for green stands behind the line painted on the road, not on the crosswalk beyond it.</summary>
    [Theory]
    [InlineData(2, 2)]
    [InlineData(4, 4)]
    [InlineData(4, 2)]
    [InlineData(2, 4)]
    [InlineData(6, 2)]
    [InlineData(2, 6)]
    [InlineData(6, 6)]
    public void They_wait_behind_the_painted_line(byte lanes, byte crossing)
    {
        var roads = new RoadNetwork();
        Line(roads, O, O + 8, O + 16, O + 8, lanes);
        Line(roads, O + 8, O, O + 8, O + 16, crossing);
        var junction = Grid.Index(O + 8, O + 8);
        var line = (O + 8.5f) * Grid.CellMeters - roads.PaintedStopLine(junction, (int)Dir4.W)!.Value;
        var s = Streets(roads);
        s.FixedSignals = true;
        var waited = new HashSet<Car>();
        var every = Steps(4);
        for (var i = 0; s.Now < 300; i++)
        {
            if (i % every == 0) s.Send(Grid.Index(O + 1, O + 8), Grid.Index(O + 15, O + 8), i % (3 * every) == 0 ? VehicleKinds.Truck : VehicleKinds.Car, i, s.Now);
            s.Step();
            foreach (var c in s.Cars)
                if (c is { Crossing: false, Granted: false, Still: > 2 } && c.Leg.Cell == junction)
                {
                    waited.Add(c);
                    Assert.True(c.X + c.HalfL < line, $"{c.X + c.HalfL - line:0.00} m over the line at {s.Now:0.0}");
                }
        }
        Assert.True(waited.Count > 10, $"only {waited.Count} waited");
    }

    /// <summary>With fixed lights a car waits out its red even when nobody comes the other way; only one too close to stop goes on as it turns.</summary>
    [Fact]
    public void Fixed_lights_hold_cars_on_an_empty_red()
    {
        var roads = new RoadNetwork();
        Line(roads, O, O + 8, O + 16, O + 8, 2);
        Line(roads, O + 8, O, O + 8, O + 16, 2);
        var junction = Grid.Index(O + 8, O + 8);
        var s = Streets(roads);
        s.FixedSignals = true;
        int arrived = 0, sent = 0;
        s.OnArrive = _ => arrived++;
        var crossing = new HashSet<Car>();
        var longestWait = 0f;
        for (var i = 0; s.Now < 600; i++)
        {
            if (i % 105 == 0 && s.Now < 400 && ++sent > 0) s.Send(Grid.Index(O + 1, O + 8), Grid.Index(O + 15, O + 8), VehicleKinds.Car, i, s.Now);
            s.Step();
            foreach (var c in s.Cars)
            {
                longestWait = Math.Max(longestWait, c.Still);
                if (c.Crossing && c.Leg.Cell == junction && crossing.Add(c))
                    Assert.True(s.GreenAt(junction, RoadNetwork.LinkDir(c.Leg.End), s.Now) || s.GreenAt(junction, RoadNetwork.LinkDir(c.Leg.End), s.Now - 3), $"crossed on red at {s.Now:0.0}");
            }
        }
        Assert.Equal(sent, arrived);
        Assert.Equal(sent, crossing.Count);
        Assert.True(longestWait > 5, $"nobody waited: {longestWait:0.0}s");
    }

    /// <summary>
    /// Where giving up is allowed, whoever has not moved at all for that long is off the road and the trip is lost as given up;
    /// otherwise it stands at its red for as long as that lasts.
    /// </summary>
    [Theory]
    [InlineData(0f, 0)]
    [InlineData(60f, 1)]
    public void Whoever_stands_too_long_gives_the_trip_up(float after, int gaveUp)
    {
        var roads = new RoadNetwork();
        Line(roads, O, O + 8, O + 16, O + 8, 2);
        Line(roads, O + 8, O, O + 8, O + 16, 2);
        var s = Streets(roads);
        Assert.Equal(180, s.GivesUpAfter); // as the game has it
        // a round so long that one of the two streets is red for the whole test
        (s.FixedSignals, s.SignalCycle, s.GivesUpAfter) = (true, 100_000, after);
        var lost = new List<TripOutcome>();
        var arrived = 0;
        s.OnLost = c => lost.Add(c.Lost);
        s.OnArrive = _ => arrived++;
        s.Send(Grid.Index(O + 1, O + 8), Grid.Index(O + 15, O + 8), VehicleKinds.Car, 1, s.Now);
        s.Send(Grid.Index(O + 8, O + 1), Grid.Index(O + 8, O + 15), VehicleKinds.Car, 2, s.Now);
        while (s.Now < 200) s.Step();
        Assert.Equal(1, arrived);
        Assert.Equal(Enumerable.Repeat(TripOutcome.GaveUp, gaveUp), lost);
        Assert.Equal(1 - gaveUp, s.Cars.Count);
        Assert.Equal(gaveUp, s.GaveUp[VehicleKinds.Car]);
    }

    /// <summary>The further drivers keep behind one another, the fewer of a queue get over the line in the same greens.</summary>
    [Fact]
    public void Keeping_further_behind_lets_fewer_through_a_green()
    {
        int Through(float follow)
        {
            var roads = new RoadNetwork();
            Line(roads, O, O + 8, O + 30, O + 8, 2);
            Line(roads, O + 22, O, O + 22, O + 16, 2);
            var s = Streets(roads);
            (s.FixedSignals, s.SignalCycle, s.FollowSeconds) = (true, 20, follow);
            var arrived = 0;
            s.OnArrive = _ => arrived++;
            for (var i = 0; s.Now < 400; i++)
            {
                if (i % 5 == 0) s.Send(Grid.Index(O + 1, O + 8), Grid.Index(O + 29, O + 8), VehicleKinds.Car, i, s.Now);
                s.Step();
            }
            return arrived;
        }
        int asItIs = Through(0), further = Through(1.5f);
        Assert.True(asItIs > 40, $"only {asItIs} got through as it is");
        Assert.True(further < asItIs * 0.75f, $"{further} got through keeping further behind, {asItIs} as it is");
    }

    /// <summary>Fixed lights never show green both ways, and a rush hour still gets everybody to work.</summary>
    [Fact]
    public void Fixed_lights_never_lock_up()
    {
        var roads = Town(true);
        var s = Streets(roads);
        s.FixedSignals = true;
        var cells = Enumerable.Range(0, Grid.CellCount).Where(roads.IsIntersection).ToArray();
        var mean = Rush(s, roads, 1, 800, 6000, out var arrived);
        Assert.Equal(800, arrived);
        Assert.InRange(mean, 10, 400);
        foreach (var cell in cells)
            Assert.False((s.Light(cell, 0) || s.Light(cell, 2)) && (s.Light(cell, 1) || s.Light(cell, 3)), "both streets have green");
    }
}
