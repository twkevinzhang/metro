namespace OpenCity.Sim.Tests;

/// <summary>A highway down column 20 and a street along row 40 that crosses it at an interchange.</summary>
public class InterchangeTests
{
    private const int X = 20, Y = 40, Far = 60;
    private static readonly int Centre = Grid.Index(X, Y);

    private static int At(int x, int y) => Grid.Index(x, y);
    private static int L(int x, int y, Dir4 d) => RoadNetwork.LinkId(At(x, y), (int)d);

    /// <summary>The street ends at the highway if it has only one side.</summary>
    private static RoadNetwork Crossing(bool interchange = true, InterchangeKind kind = InterchangeKind.Diamond, bool turned = false, bool through = true)
    {
        var roads = new RoadNetwork();
        for (var y = 0; y <= 2 * Y; y++)
        {
            roads.Set(At(X, y), 6);
            roads.Highway[At(X, y)] = true;
        }
        for (var x = 5; x <= Far; x++)
            if (x != X && (through || (turned ? x < X + 4 : x > X - 4))) roads.Set(At(x, Y), 4);
        if (interchange) roads.AddInterchange(new(new(X, Y), kind, turned));
        return roads;
    }

    private static RoadNetwork Trumpet(bool turned = false) => Crossing(kind: InterchangeKind.Trumpet, turned: turned, through: false);
    private static RoadNetwork Cloverleaf() => Crossing(kind: InterchangeKind.Cloverleaf);

    private static List<int> Way(RoadNetwork roads, int from, int to)
    {
        var paths = new Pathfinder(roads, roads.SpeedLimit);
        List<int> cells = [from];
        var link = paths.NextLink(from, to);
        while (link >= 0 && cells.Count < 500)
        {
            cells.Add(roads.LinkTo(link));
            if (cells[^1] == to) return cells;
            link = paths.NextAfter(link, to);
        }
        Assert.Fail($"no way from {Grid.FromIndex(from)} to {Grid.FromIndex(to)}");
        return cells;
    }

    [Fact]
    public void TheHighwayHasNoLights_TheRampsMeetTheStreetAtTwo()
    {
        Assert.True(Crossing(interchange: false).HasLights(Centre));
        var roads = Crossing();
        var lit = Enumerable.Range(0, Grid.CellCount).Where(roads.HasLights).ToArray();
        Assert.Equal([At(X - 2, Y), At(X + 2, Y)], lit);
        Assert.False(roads.IsIntersection(Centre));
    }

    [Fact]
    public void TheStreetPassesUnderTheHighway()
    {
        Assert.Contains(Centre, Way(Crossing(), At(10, Y), At(50, Y)));
        Assert.Equal(41, Way(Crossing(), At(10, Y), At(50, Y)).Count);
    }

    [Theory]
    [InlineData(X, 0, 50, Y, X - 2)] // from the north the ramp on the west side
    [InlineData(X, 2 * Y, 50, Y, X + 2)] // from the south the one on the east side
    [InlineData(50, Y, X, 0, X + 2)]
    [InlineData(50, Y, X, 2 * Y, X - 2)]
    public void HighwayAndStreetAreJoinedByTheRampOnTheRight(int fromX, int fromY, int toX, int toY, int ramp)
    {
        var way = Way(Crossing(), At(fromX, fromY), At(toX, toY));
        var used = way.Select(Grid.FromIndex).Where(c => Math.Abs(c.X - X) == 2 && Math.Abs(c.Y - Y) is > 0 and < Interchange.Half).ToArray();
        Assert.Equal(Interchange.Half - 1, used.Length);
        Assert.All(used, c => Assert.Equal(ramp, c.X));
    }

    [Fact]
    public void NobodyTurnsWhereTheRoadsPassOverEachOther()
    {
        var roads = Crossing();
        Assert.True(roads.MayTurn(L(X, Y - 1, Dir4.S), L(X, Y, Dir4.S)));
        Assert.True(roads.MayTurn(L(X + 1, Y, Dir4.W), L(X, Y, Dir4.W)));
        Assert.False(roads.MayTurn(L(X, Y - 1, Dir4.S), L(X, Y, Dir4.W)));
        Assert.False(roads.MayTurn(L(X + 1, Y, Dir4.W), L(X, Y, Dir4.N)));
    }

    [Fact]
    public void AtARamp_OnlyTheNearSideOfTheHighwayGetsOnAndOff()
    {
        var roads = Crossing();
        const int north = Y - Interchange.Half;
        Assert.True(roads.IsMerge(At(X, north)));
        Assert.True(roads.MayTurn(L(X, north - 1, Dir4.S), L(X, north, Dir4.S)));
        Assert.True(roads.MayTurn(L(X, north - 1, Dir4.S), L(X, north, Dir4.W)));
        Assert.True(roads.MayTurn(L(X + 1, north, Dir4.W), L(X, north, Dir4.N)));
        Assert.False(roads.MayTurn(L(X, north + 1, Dir4.N), L(X, north, Dir4.W)), "left across the highway");
        Assert.False(roads.MayTurn(L(X + 1, north, Dir4.W), L(X, north, Dir4.W)), "straight over the highway");
        Assert.False(roads.MayTurn(L(X, north - 1, Dir4.S), L(X, north, Dir4.N)), "back");
    }

    [Fact]
    public void DrivingBackToBack_ThoseAboveAndThoseBelowAreOnDifferentLevels()
    {
        var roads = Crossing();
        Assert.Equal(1, roads.Level(L(X, Y - 1, Dir4.S)));
        Assert.Equal(-1, roads.Level(L(X + 1, Y, Dir4.W)));
        Assert.Equal(0, roads.Level(L(X + 5, Y, Dir4.W)));
        Assert.Equal(0, roads.Level(L(X, 5, Dir4.S)));
    }

    [Fact]
    public void TheDeckIsHighOverTheStreet_AndOnTheGroundAtTheRamps()
    {
        var roads = Crossing();
        float Height(int y) => roads.Height(L(X, y, Dir4.S), (y + 0.5f) * Grid.CellMeters);
        Assert.Equal(Interchange.DeckHeight, Height(Y - 1), 0.01f);
        Assert.Equal(0, Height(Y - Interchange.Half), 0.01f);
        Assert.InRange(Height(Y - 4), 1, Interchange.DeckHeight - 1);
        Assert.Equal(0, roads.Height(L(X + 1, Y, Dir4.W), (Y + 0.5f) * Grid.CellMeters));
    }

    [Fact]
    public void ACloverleafIsDownACellSooner_WhereItsLoopsMeetTheHighway()
    {
        var roads = Cloverleaf();
        float Height(int y) => roads.Height(L(X, y, Dir4.S), (y + 0.5f) * Grid.CellMeters);
        Assert.Equal(Interchange.DeckHeight, Height(Y - 1), 0.01f);
        Assert.Equal(0, Height(Y - Interchange.Half + 1), 0.01f);
        Assert.Equal(0, roads.Level(L(X, Y - Interchange.Half, Dir4.S)));
        Assert.Equal(1, roads.Level(L(X, Y - Interchange.Half + 1, Dir4.S)));
    }

    [Fact]
    public void TakenAway_TheCrossingHasLightsAgain()
    {
        var roads = Crossing();
        var before = Crossing(interchange: false);
        roads.RemoveInterchange(Centre);
        Assert.Empty(roads.Interchanges);
        Assert.Equal(before.Lanes, roads.Lanes);
        Assert.Equal(before.OneWay, roads.OneWay);
        Assert.Equal(before.Highway, roads.Highway);
        Assert.Equal(before.RoadCellCount, roads.RoadCellCount);
        Assert.True(roads.HasLights(Centre));
        Assert.Equal(0, roads.Level(L(X, Y - 1, Dir4.S)));
    }

    [Theory]
    [InlineData(InterchangeKind.Diamond, 5, 17)]
    [InlineData(InterchangeKind.Trumpet, 8, 19)]
    [InlineData(InterchangeKind.Cloverleaf, 11, 19)]
    public void EachKindTakesItsRoom(InterchangeKind kind, int wide, int high)
    {
        foreach (var turned in new[] { false, true })
        {
            var i = new Interchange(new(X, Y), kind, turned);
            Assert.Equal((wide, high), (i.High.X - i.Low.X + 1, i.High.Y - i.Low.Y + 1));
            Assert.All(i.Ramps(), r => Assert.True(i.Covers(r.Cell)));
            Assert.True(i.Covers(i.Low) && i.Covers(i.High));
            Assert.False(i.Covers(i.Low + new Int2(-1, 0)) || i.Covers(i.High + new Int2(0, 1)));
        }
    }

    [Fact]
    public void ATrumpetWidensAwayFromTheTown()
    {
        Assert.Equal((X - 5, X + 2), (new Interchange(new(X, Y), InterchangeKind.Trumpet).Low.X, new Interchange(new(X, Y), InterchangeKind.Trumpet).High.X));
        Assert.Equal((X - 2, X + 5), (new Interchange(new(X, Y), InterchangeKind.Trumpet, true).Low.X, new Interchange(new(X, Y), InterchangeKind.Trumpet, true).High.X));
    }

    /// <summary>Two ramps side by side would be joined at every cell.</summary>
    [Theory]
    [InlineData(InterchangeKind.Diamond, false)]
    [InlineData(InterchangeKind.Trumpet, false)]
    [InlineData(InterchangeKind.Trumpet, true)]
    [InlineData(InterchangeKind.Cloverleaf, false)]
    public void NoRampTouchesAnother(InterchangeKind kind, bool turned)
    {
        var roads = Crossing(kind: kind, turned: turned, through: kind != InterchangeKind.Trumpet);
        var ramps = roads.Interchanges[0].Ramps().Select(r => Grid.Index(r.Cell)).ToArray();
        Assert.Equal(ramps.Length, ramps.Distinct().Count());
        Assert.All(ramps, c => Assert.Equal(2, roads.NeighborCount(c)));
    }

    [Fact]
    public void ATrumpetAndACloverleafHaveNoLightsAtAll()
    {
        foreach (var roads in new[] { Trumpet(), Trumpet(turned: true), Cloverleaf() })
            Assert.DoesNotContain(Enumerable.Range(0, Grid.CellCount), roads.HasLights);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATrumpetLeadsEveryWay(bool turned)
    {
        var roads = Trumpet(turned);
        int north = At(X, 0), south = At(X, 2 * Y), town = turned ? At(5, Y) : At(Far, Y);
        foreach (var (from, to) in new[] { (north, south), (south, north), (north, town), (south, town), (town, north), (town, south) }) Way(roads, from, to);
        // from the town to the left it is a loop on the far side, to the right a ramp on this side
        var far = turned ? X + 3 : X - 3;
        Assert.Contains(At(far, turned ? Y + 4 : Y - 4), Way(roads, town, turned ? north : south));
        Assert.DoesNotContain(Centre, Way(roads, town, turned ? south : north));
    }

    [Fact]
    public void ACloverleafLeadsEveryWay_LeftByALoopToTheRight()
    {
        var roads = Cloverleaf();
        int north = At(X, 0), south = At(X, 2 * Y), left = At(5, Y), right = At(Far, Y);
        int[] ends = [north, south, left, right];
        foreach (var from in ends)
        foreach (var to in ends)
            if (from != to) Way(roads, from, to);
        // each left turn first passes the crossing, then turns three times to the right
        foreach (var (from, to, loop) in new[] { (north, right, At(X - 3, Y + 4)), (right, south, At(X - 3, Y - 4)), (south, left, At(X + 3, Y - 4)), (left, north, At(X + 3, Y + 4)) })
        {
            var way = Way(roads, from, to);
            Assert.Contains(loop, way);
            Assert.Contains(Centre, way);
        }
        foreach (var (from, to) in new[] { (north, left), (left, south), (south, right), (right, north) }) Assert.DoesNotContain(Centre, Way(roads, from, to));
    }

    [Fact]
    public void WhereRampsMeetTheStreetOfACloverleaf_OneOnlyTurnsRight()
    {
        var roads = Cloverleaf();
        Assert.True(roads.IsMerge(At(X + 3, Y)));
        Assert.True(roads.MayTurn(L(X + 4, Y, Dir4.W), L(X + 3, Y, Dir4.W)));
        Assert.True(roads.MayTurn(L(X + 3, Y - 1, Dir4.S), L(X + 3, Y, Dir4.W)));
        Assert.False(roads.MayTurn(L(X + 3, Y - 1, Dir4.S), L(X + 3, Y, Dir4.E)), "left across the street");
        Assert.False(roads.MayTurn(L(X + 3, Y - 1, Dir4.S), L(X + 3, Y, Dir4.S)), "straight over the street");
        Assert.False(roads.MayTurn(L(X + 4, Y, Dir4.W), L(X + 3, Y, Dir4.S)), "left off the street");
        Assert.False(roads.MayTurn(L(X + 4, Y, Dir4.W), L(X + 3, Y, Dir4.E)), "back");
    }

    /// <summary>Where a street ends in a ramp nobody goes straight on, so nobody has to keep a lane free for that.</summary>
    [Fact]
    public void EveryLaneTurns_WhereNoneGoesOn()
    {
        var roads = Trumpet();
        Assert.True(roads.AllTurn(L(X - 2, Y, Dir4.W)));
        Assert.False(roads.AllTurn(L(X + 3, Y, Dir4.W)), "some go on under the highway");
        Assert.True(roads.AllTurn(L(X + 2, Y + 1, Dir4.N)), "off the ramp into the street");
        Assert.True(Crossing().AllTurn(L(X + 2, Y + 1, Dir4.N)), "even where a ramp goes on beyond");
        Assert.False(roads.AllTurn(L(X + 1, Y - 8, Dir4.W)), "onto the highway one gets by the outer lane");
    }

    [Theory]
    [InlineData(InterchangeKind.Trumpet)]
    [InlineData(InterchangeKind.Cloverleaf)]
    public void TheOtherKindsAreTakenAwayAsWhole(InterchangeKind kind)
    {
        var through = kind == InterchangeKind.Cloverleaf;
        var roads = Crossing(kind: kind, through: through);
        var before = Crossing(interchange: false, through: through);
        roads.RemoveInterchange(Centre);
        Assert.Equal(before.Lanes, roads.Lanes);
        Assert.Equal(before.OneWay, roads.OneWay);
        Assert.Equal(before.Highway, roads.Highway);
        Assert.DoesNotContain(Enumerable.Range(0, Grid.CellCount), roads.IsMerge);
        Assert.DoesNotContain(Enumerable.Range(0, Grid.CellCount * 4), l => roads.Level(l) != 0);
    }
}
