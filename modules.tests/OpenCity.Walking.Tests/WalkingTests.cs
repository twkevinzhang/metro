namespace OpenCity.Sim.Tests;

public class WalkingTests
{
    private const int Y = 80;
    private const float Cell = Grid.CellMeters;
    private const int E = (int)Dir4.E, S = (int)Dir4.S, N = (int)Dir4.N, W = (int)Dir4.W;

    private readonly RoadNetwork _roads = new();
    private readonly Crossings _crossings;
    private readonly Footpaths _paths;

    public WalkingTests()
    {
        _crossings = new Crossings(_roads);
        _paths = new Footpaths(_roads, _crossings, (_, _) => 3f);
    }

    private static int At(int x, int y = Y) => Grid.Index(x, y);

    private void East(int from, int to, int y = Y, byte lanes = 2)
    {
        for (var x = from; x <= to; x++) _roads.Set(At(x, y), lanes);
    }

    private void South(int x, int from, int to, byte lanes = 2)
    {
        for (var y = from; y <= to; y++) _roads.Set(At(x, y), lanes);
    }

    private int[] Midway() => Enumerable.Range(0, Grid.CellCount).Where(_crossings.Midway).Select(c => c % Grid.Size).ToArray();

    /// <summary>Follows a way step by step: it never sets foot on the asphalt but on a crossing, and every crossing is one.</summary>
    private void KeepsToThePavement(WalkPath path)
    {
        for (var s = 0f; s < path.Length; s += 0.5f)
        {
            var (x, z, _) = path.At(s);
            var c = new Int2((int)(x / Cell), (int)(z / Cell));
            var i = Grid.Index(c);
            if (!_roads.IsRoad(i) || path.Crossings.ToArray().Any(k => s >= k.From - 1 && s <= k.To + 1)) continue;
            float dx = x - (c.X + 0.5f) * Cell, dz = z - (c.Y + 0.5f) * Cell, bent = _roads.Lanes[i] * RoadNetwork.LaneWidth / 2;
            if (_roads.IsBend(i, out var a, out var b))
            {
                var (p, q) = (Dirs.Offsets[a], Dirs.Offsets[b]);
                var r = MathF.Sqrt(MathF.Pow(dx - (p.X + q.X) * 12, 2) + MathF.Pow(dz - (p.Y + q.Y) * 12, 2));
                Assert.False(Math.Abs(r - 12) < bent - 0.1f, $"on the bend at {c} after {s} m");
                continue;
            }
            if (_roads.IsSmallRoundabout(i)) Assert.False(dx * dx + dz * dz < Roundabout.OuterRadius * Roundabout.OuterRadius, $"on the roundabout after {s} m");
            for (var d = 0; d < 4; d++)
            {
                if (!_roads.IsRoad(_roads.Neighbor(i, d))) continue;
                var off = Dirs.Offsets[d];
                var half = _roads.LinkLanes(i, _roads.Neighbor(i, d)) * RoadNetwork.LaneWidth / 2;
                float along = dx * off.X + dz * off.Y, aside = -dx * off.Y + dz * off.X;
                Assert.False(along >= 0 && Math.Abs(aside) < half - 0.1f, $"on the road at {c} after {s} m of {path.Length}");
            }
        }
        foreach (var k in path.Crossings) Assert.True(k.Midway ? _crossings.Midway(k.Cell) : _crossings.OnArm(k.Cell, k.Arm) is not null);
    }

    private WalkPath Go(Footing from, Footing to)
    {
        var path = _paths.Route(from, to);
        Assert.NotNull(path);
        KeepsToThePavement(path);
        KeepsToThePavement(path.Reversed());
        return path;
    }

    [Fact]
    public void ALongStreet_HasACrossingEveryFiveCellsOrSo()
    {
        East(20, 60);
        _crossings.Lay([]);
        var at = Midway();
        Assert.True(at.Length >= 6);
        Assert.All(at.Zip(at.Skip(1)), p => Assert.InRange(p.Second - p.First, 3, 7));
    }

    [Fact]
    public void AStop_HasACrossingNextToIt_ButNotOnItsOwnCell()
    {
        East(20, 60);
        _crossings.Lay([At(33)]);
        Assert.False(_crossings.Midway(At(33)));
        Assert.True(_crossings.Midway(At(32)) || _crossings.Midway(At(34)));
    }

    [Fact]
    public void AStopByAJunction_UsesTheCrossingThere()
    {
        East(20, 40);
        South(30, Y, Y + 20);
        _crossings.Lay([At(31)]);
        Assert.False(_crossings.Midway(At(32)));
        Assert.NotNull(_crossings.OnArm(At(30), E));
    }

    [Fact]
    public void TheHighway_HasNone()
    {
        East(20, 60, lanes: 4);
        for (var x = 20; x <= 60; x++) _roads.Highway[At(x)] = true;
        South(40, Y, Y + 10);
        _crossings.Lay([]);
        Assert.DoesNotContain(Midway(), x => x != 40);
        Assert.Null(_crossings.OnArm(At(40), E));
    }

    [Fact]
    public void AlongOneSide_NobodyCrosses()
    {
        East(20, 60);
        _crossings.Lay([]);
        var path = Go(new(At(25), N), new(At(35), N));
        Assert.Equal(0, path.Crossings.Length);
        Assert.InRange(path.Length, 10 * Cell, 10 * Cell + 25);
    }

    [Fact]
    public void ToTheOtherSide_GoesByACrossing()
    {
        East(20, 60);
        _crossings.Lay([]);
        var path = Go(new(At(25), N), new(At(35), S));
        Assert.Equal(1, path.Crossings.Length);
        Assert.True(path.Crossings[0].Midway);
        // over the road, right across it
        Assert.InRange(path.Crossings[0].To - path.Crossings[0].From, 7, 9);
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(2, 6)]
    [InlineData(4, 4)]
    [InlineData(6, 2)]
    public void AcrossAJunction_GoesByItsCrossings(byte main, byte side)
    {
        East(20, 40, lanes: main);
        South(30, Y - 10, Y + 10, side);
        _roads.Set(At(30), Math.Max(main, side));
        _crossings.Lay([]);
        foreach (var from in new[] { N, S })
            foreach (var to in new[] { E, W })
            {
                Go(new(At(26), from), new(At(30, Y + 4), to));
                Go(new(At(30, Y - 4), to), new(At(34), from));
            }
    }

    [Theory]
    [InlineData(RoundaboutSize.Small, 4, 2, 2)]
    [InlineData(RoundaboutSize.Small, 3, 2, 2)]
    [InlineData(RoundaboutSize.Large, 4, 2, 2)]
    [InlineData(RoundaboutSize.Large, 3, 2, 4)]
    [InlineData(RoundaboutSize.Large, 4, 6, 2)]
    public void ARoundabout_IsWalkedRound_AndItsArmsAreCrossed(RoundaboutSize size, int arms, byte main, byte side)
    {
        East(20, 40, lanes: main);
        South(30, arms == 4 ? Y - 10 : Y, Y + 10, side);
        _roads.AddRoundabout(new(new(30, Y), size));
        _crossings.Lay([]);
        (int Cell, int A, int B)[] streets = [(At(26), N, S), (At(34), N, S), (At(30, Y + 4), E, W), .. arms == 4 ? [(At(30, Y - 4), E, W)] : Array.Empty<(int, int, int)>()];
        foreach (var from in streets)
            foreach (var to in streets)
                foreach (var a in new[] { from.A, from.B })
                    foreach (var b in new[] { to.A, to.B })
                        Go(new(from.Cell, a), new(to.Cell, b));
        // right before the ring, painted across the last cell of the street
        var before = At(size == RoundaboutSize.Small ? 29 : 28);
        Assert.NotNull(_crossings.OnArm(before, E));
        Assert.Null(_crossings.OnArm(before, W));
        Assert.False(_crossings.Midway(before));
        Assert.All(Enumerable.Range(0, 4), d => Assert.Null(_crossings.OnArm(At(30), d)));
        Assert.Contains(Go(new(At(26), N), new(At(26), S)).Crossings.ToArray(), c => c.Cell == before || c.Midway);
        if (size == RoundaboutSize.Small && arms == 3) Go(new(At(30), N), new(At(30, Y + 4), E));
    }

    [Fact]
    public void ABend_IsWalkedRoundOnEitherSide()
    {
        East(20, 30);
        South(30, Y, Y + 10);
        _crossings.Lay([]);
        var outside = Go(new(At(28), N), new(At(30, Y + 2), E));
        var inside = Go(new(At(28), S), new(At(30, Y + 2), W));
        Assert.Equal(0, outside.Crossings.Length + inside.Crossings.Length);
        Assert.True(inside.Length < outside.Length);
        Go(new(At(30), N), new(At(30, Y + 2), E));
        Go(new(At(30), E), new(At(26), N));
    }

    [Fact]
    public void ADeadEnd_IsWalkedRound()
    {
        East(20, 24);
        _crossings.Lay([]);
        var path = Go(new(At(24), N), new(At(24), S));
        Assert.Equal(0, path.Crossings.Length);
        Go(new(At(24), E), new(At(22), S));
    }

    [Fact]
    public void AStop_IsReachedOnEitherKerb()
    {
        East(20, 60);
        _crossings.Lay([At(33)]);
        Assert.Equal(0, Go(new(At(30), N), new(At(33))).Crossings.Length);
        Assert.Equal(0, Go(new(At(30), S), new(At(33))).Crossings.Length);
        Go(new(At(33)), new(At(38), N));
    }

    [Fact]
    public void NobodyCrossesTheHighway()
    {
        East(20, 60, lanes: 4);
        for (var x = 20; x <= 60; x++) _roads.Highway[At(x)] = true;
        South(40, Y - 10, Y - 1);
        South(40, Y + 1, Y + 10);
        _crossings.Lay([]);
        Assert.Null(_paths.Route(new(At(40, Y - 5), E), new(At(40, Y + 5), E)));
        Assert.Null(_paths.Route(new(At(30), N), new(At(40, Y + 5), E)));
    }

    [Fact]
    public void ARoadThatGoes_TakesTheWayWithIt()
    {
        East(20, 60);
        _crossings.Lay([]);
        var path = Go(new(At(25), N), new(At(35), N));
        Assert.True(_paths.StillThere(path));
        _roads.Set(At(50), 0);
        _crossings.Lay([]);
        Assert.True(_paths.StillThere(path));
        _roads.Set(At(30), 0);
        _crossings.Lay([]);
        Assert.False(_paths.StillThere(path));
        var (x, z, _) = path.At(60);
        Assert.Null(_paths.Route(x, z, new(At(35), N)));
        Assert.NotNull(_paths.Route(x, z, new(At(22), S)));
    }

    [Fact]
    public void ACrosswalkTakenAway_StaysAway_AndOneLaidByHandStays()
    {
        East(10, 40);
        _crossings.Lay([]);
        var before = Midway();
        var gone = before[1];
        _crossings.Take(At(gone), []);
        _crossings.Lay([]);
        // nor does another one turn up right beside it
        Assert.DoesNotContain(Midway(), x => Math.Abs(x - gone) < 3);
        _crossings.Place(At(gone + 1));
        _crossings.Lay([]);
        Assert.Contains(gone + 1, Midway());
        _roads.Set(At(gone + 1), 6);
        _crossings.Forget([]);
        Assert.Contains(At(gone + 1), _crossings.Placed);
        _roads.Set(At(gone + 1), 0);
        _crossings.Forget([]);
        Assert.Empty(_crossings.Placed);
    }

    [Fact]
    public void LaidAndTakenAwayAgain_AllIsAsBefore()
    {
        East(10, 40);
        _crossings.Lay([]);
        var before = Midway();
        _crossings.Place(At(before[1] + 1));
        _crossings.Lay([]);
        Assert.NotEqual(before, Midway());
        _crossings.Take(At(before[1] + 1), []);
        _crossings.Lay([]);
        Assert.Equal(before, Midway());
    }
}
