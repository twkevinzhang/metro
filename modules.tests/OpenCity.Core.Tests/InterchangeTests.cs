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
    [InlineData(InterchangeKind.Cloverleaf, 9, 19)]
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
        foreach (var (from, to, loop) in new[] { (north, right, At(X - 2, Y + 4)), (right, south, At(X - 2, Y - 4)), (south, left, At(X + 2, Y - 4)), (left, north, At(X + 2, Y + 4)) })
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
        Assert.True(roads.IsMerge(At(X + 2, Y)));
        Assert.True(roads.MayTurn(L(X + 3, Y, Dir4.W), L(X + 2, Y, Dir4.W)));
        Assert.True(roads.MayTurn(L(X + 2, Y - 1, Dir4.S), L(X + 2, Y, Dir4.W)));
        Assert.False(roads.MayTurn(L(X + 2, Y - 1, Dir4.S), L(X + 2, Y, Dir4.E)), "left across the street");
        Assert.False(roads.MayTurn(L(X + 2, Y - 1, Dir4.S), L(X + 2, Y, Dir4.S)), "straight over the street");
        Assert.False(roads.MayTurn(L(X + 3, Y, Dir4.W), L(X + 2, Y, Dir4.S)), "left off the street");
        Assert.False(roads.MayTurn(L(X + 3, Y, Dir4.W), L(X + 2, Y, Dir4.E)), "back");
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

    /// <summary>Two ordinary streets that cross at 30, 40; the one that is lifted runs east–west if the interchange lies across.</summary>
    private static RoadNetwork Streets(InterchangeKind kind, bool across, byte above = 4, byte below = 2)
    {
        var roads = new RoadNetwork();
        var it = new Interchange(new(30, 40), kind, Across: across);
        for (var k = -25; k <= 25; k++)
        {
            roads.Set(Grid.Index(it.OnAbove(k)), above);
            if (k != 0 && (kind != InterchangeKind.Trumpet || k > 0)) roads.Set(Grid.Index(it.OnBelow(k)), below);
        }
        roads.AddInterchange(it);
        return roads;
    }

    [Theory]
    [InlineData(InterchangeKind.Diamond, false, 2, 6)]
    [InlineData(InterchangeKind.Diamond, true, 4, 2)]
    [InlineData(InterchangeKind.Trumpet, false, 6, 4)]
    [InlineData(InterchangeKind.Trumpet, true, 2, 2)]
    [InlineData(InterchangeKind.Cloverleaf, false, 4, 4)]
    [InlineData(InterchangeKind.Cloverleaf, true, 6, 2)]
    public void AnyTwoStreetsMayCrossAtOne_WhicheverOfThemIsLifted(InterchangeKind kind, bool across, byte above, byte below)
    {
        var roads = Streets(kind, across, above, below);
        var it = roads.Interchanges[0];
        List<int> ends = [Grid.Index(it.OnAbove(-25)), Grid.Index(it.OnAbove(25)), Grid.Index(it.OnBelow(25))];
        if (kind != InterchangeKind.Trumpet) ends.Add(Grid.Index(it.OnBelow(-25)));
        foreach (var from in ends)
        foreach (var to in ends)
            if (from != to) Way(roads, from, to);
        // the deck is over the crossing along the road that was chosen, and the other passes under it
        var up = RoadNetwork.LinkId(Grid.Index(it.OnAbove(-1)), (int)it.Above);
        var middle = ((across ? 30 : 40) + 0.5f) * Grid.CellMeters;
        Assert.Equal(1, roads.Level(up));
        Assert.Equal(Interchange.DeckHeight, roads.Height(up, middle), 0.01f);
        Assert.Equal(-1, roads.Level(RoadNetwork.LinkId(Grid.Index(it.OnBelow(1)), (int)it.Below.Opposite())));
        Assert.True(roads.IsOverpass(Grid.Index(it.Centre)));
        Assert.DoesNotContain(Enumerable.Range(0, Grid.CellCount), c => kind != InterchangeKind.Diamond && roads.HasLights(c));
        Assert.Equal((it.Across ? it.High.Y - it.Low.Y : it.High.X - it.Low.X, it.Across ? it.High.X - it.Low.X : it.High.Y - it.Low.Y),
            (new Interchange(it.Centre, kind, it.Turned).High.X - new Interchange(it.Centre, kind, it.Turned).Low.X, new Interchange(it.Centre, kind, it.Turned).High.Y - new Interchange(it.Centre, kind, it.Turned).Low.Y));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStreetRightBesideARamp_DoesNotJoinIt(bool across)
    {
        var roads = Streets(InterchangeKind.Cloverleaf, across);
        var it = roads.Interchanges[0];
        // along the whole of the outer ramps on one side, one cell out
        for (var k = -12; k <= 12; k++) roads.Set(Grid.Index(it.At((-6, k))), 2);
        foreach (var (cell, _) in it.Ramps()) Assert.Equal(2, roads.NeighborCount(Grid.Index(cell)));
        var beside = Grid.Index(it.At((-6, 3)));
        Assert.Equal(2, roads.NeighborCount(beside));
        Assert.False(roads.IsIntersection(beside));
        // where it meets the street it is a junction like any other
        Assert.True(roads.IsIntersection(Grid.Index(it.At((-6, 0)))));
    }

    /// <summary>A roundabout between two streets that cross at 30, 40: the street ends at the ring on both sides.</summary>
    private static RoadNetwork Roundabout(bool across, bool oneSide = false)
    {
        var roads = new RoadNetwork();
        var it = new Interchange(new(30, 40), InterchangeKind.Roundabout, Across: across);
        for (var k = -25; k <= 25; k++)
        {
            roads.Set(Grid.Index(it.OnAbove(k)), 4);
            if (Math.Abs(k) > 3 && (k > 0 || !oneSide)) roads.Set(Grid.Index(it.OnBelow(k)), 4);
        }
        roads.AddInterchange(it);
        return roads;
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ARoundaboutLeadsEveryWay_RoundTheRingAgainstTheClock(bool across, bool oneSide)
    {
        var roads = Roundabout(across, oneSide);
        var it = roads.Interchanges[0];
        Assert.Equal((7, 19), across ? (it.High.Y - it.Low.Y + 1, it.High.X - it.Low.X + 1) : (it.High.X - it.Low.X + 1, it.High.Y - it.Low.Y + 1));
        int north = Grid.Index(it.At((0, -25))), south = Grid.Index(it.At((0, 25))), east = Grid.Index(it.At((25, 0))), west = Grid.Index(it.At((-25, 0)));
        List<int> ends = oneSide ? [north, south, east] : [north, south, east, west];
        foreach (var from in ends)
        foreach (var to in ends)
            if (from != to) Way(roads, from, to);
        Assert.DoesNotContain(Enumerable.Range(0, Grid.CellCount), roads.HasLights);
        // straight on along the road above nobody leaves it; along the street everybody goes half round the ring
        Assert.Equal(51, Way(roads, north, south).Count);
        if (!oneSide)
        {
            var through = Way(roads, west, east);
            Assert.True(through.Contains(Grid.Index(it.At((0, 2)))), string.Join(" ", through.Select(c => Grid.FromIndex(c))));
            Assert.DoesNotContain(Grid.Index(it.At((0, -2))), through);
            Assert.DoesNotContain(Grid.Index(it.Centre), through);
        }
        // from the north to the east is a left turn: down the ramp and three quarters round, under the deck twice
        var left = Way(roads, north, east);
        Assert.True(left.Contains(Grid.Index(it.At((-3, 0)))), string.Join(" ", left.Select(c => Grid.FromIndex(c)).Where(c => it.Covers(c)).Select(c => $"{c.X},{c.Y}")));
        Assert.Contains(Grid.Index(it.At((0, 2))), left);
        Assert.DoesNotContain(Grid.Index(it.At((0, -2))), left);
        // the deck is level over the whole ring and down before the ramps
        float Height(int k) => roads.Height(RoadNetwork.LinkId(Grid.Index(it.OnAbove(k)), (int)it.Above), ((across ? 30 : 40) + k + 0.5f) * Grid.CellMeters);
        Assert.Equal(Interchange.DeckHeight, Height(2), 0.01f);
        Assert.Equal(Interchange.DeckHeight, Height(-2), 0.01f);
        Assert.Equal(0, Height(8), 0.01f);
        Assert.True(roads.IsOverpass(Grid.Index(it.At((0, 2)))));
        Assert.False(roads.IsOverpass(Grid.Index(it.Centre)));
        Assert.All(it.Ramps(), r => Assert.True(it.Covers(r.Cell)));
        Assert.Equal(it.Ramps().Count(), it.Ramps().Select(r => r.Cell).Distinct().Count());
    }

    /// <summary>The cells from the crossing, along the road above and southbound, whose link on has a lane more.</summary>
    private static int[] Slips(RoadNetwork roads, Interchange it, Dir4 way, bool above = true) =>
        [.. Enumerable.Range(-25, 50).Where(k => roads.HasSlipLane(RoadNetwork.LinkId(Grid.Index(above ? it.OnAbove(k) : it.OnBelow(k)), (int)way)))];

    [Theory]
    [InlineData(InterchangeKind.Diamond, false, new[] { -12, -11, -10, -9, 8, 9, 10, 11 })]
    [InlineData(InterchangeKind.Diamond, true, new[] { -12, -11, -10, -9, 8, 9, 10, 11 })]
    [InlineData(InterchangeKind.Roundabout, false, new[] { -13, -12, -11, -10, 9, 10, 11, 12 })]
    // off before the bridge, and one lane all the way from the loop that joins to the loop that leaves
    [InlineData(InterchangeKind.Cloverleaf, false, new[] { -13, -12, -11, -10, -7, -6, -5, -4, -3, -2, -1, 0, 1, 2, 3, 4, 5, 6, 9, 10, 11, 12 })]
    public void WhereRampsLeaveAndJoin_TheRoadHasALaneMore(InterchangeKind kind, bool across, int[] southbound)
    {
        var roads = new RoadNetwork();
        var it = new Interchange(new(60, 60), kind, Across: across);
        for (var k = -25; k <= 25; k++)
        {
            roads.Set(Grid.Index(it.OnAbove(k)), 4);
            if (Math.Abs(k) > it.Hollow + (it.Hollow > 0 ? 1 : 0) || it.Hollow == 0) roads.Set(Grid.Index(it.OnBelow(k)), 4);
        }
        roads.AddInterchange(it);
        var along = it.Above;
        Assert.Equal(southbound, Slips(roads, it, along));
        // the same the other way round
        Assert.Equal(southbound, Slips(roads, it, along.Opposite()).Select(k => -k).Order());
        foreach (var k in southbound)
        {
            var link = RoadNetwork.LinkId(Grid.Index(it.OnAbove(k)), (int)along);
            Assert.Equal(3, roads.LanesForward(link));
            // the lanes of the road stay where they are, and the new one lies outside them
            Assert.Equal(roads.Lateral(link, 1), roads.Lateral(link, 1, 12));
            if (k != southbound[0] && k != southbound[^1]) Assert.Equal(RoadNetwork.LaneWidth * 2.5f, roads.Lateral(link, 2, 12), 0.01f);
        }
        // it opens out of the outer lane and closes into it, except at the ramps themselves
        int first = RoadNetwork.LinkId(Grid.Index(it.OnAbove(southbound[0])), (int)along), last = RoadNetwork.LinkId(Grid.Index(it.OnAbove(southbound[^1])), (int)along);
        Assert.Equal(RoadNetwork.LaneWidth * 1.5f, roads.Lateral(first, 2, 0), 0.01f);
        Assert.Equal(RoadNetwork.LaneWidth * 2.5f, roads.Lateral(first, 2, RoadNetwork.LinkLength), 0.01f);
        Assert.Equal(RoadNetwork.LaneWidth * 1.5f, roads.Lateral(last, 2, RoadNetwork.LinkLength), 0.01f);
        Assert.Equal(2, roads.LanesForward(RoadNetwork.LinkId(Grid.Index(it.OnAbove(southbound[^1] + 1)), (int)along)));
        // an interchange torn up takes the lanes with it
        roads.RemoveInterchange(Grid.Index(it.Centre));
        Assert.Empty(Slips(roads, it, along));
    }

    [Fact]
    public void AStreetThatCrossesSoonAfter_CutsTheLaneShort()
    {
        var roads = new RoadNetwork();
        var it = new Interchange(new(60, 60), InterchangeKind.Diamond);
        for (var k = -25; k <= 25; k++)
        {
            roads.Set(Grid.Index(it.OnAbove(k)), 4);
            roads.Set(Grid.Index(it.OnBelow(k)), 4);
        }
        roads.AddInterchange(it);
        // a street across the road ten cells south of the crossing, laid afterwards
        for (var x = 55; x <= 65; x++) roads.Set(Grid.Index(new(x, 70)), 2);
        Assert.Equal([-12, -11, -10, -9, 8], Slips(roads, it, Dir4.S));
        Assert.Equal([-9, 8, 9, 10, 11], Slips(roads, it, Dir4.N).Select(k => -k).Order());
    }
}
