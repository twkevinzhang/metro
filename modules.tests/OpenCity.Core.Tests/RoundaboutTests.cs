namespace OpenCity.Sim.Tests;

/// <summary>Two streets that meet at a roundabout of either size.</summary>
public class RoundaboutTests
{
    private const int X = 40, Y = 40, Reach = 8;
    private static readonly Int2 Centre = new(X, Y);

    private static int At(int x, int y) => Grid.Index(x, y);
    private static int End(int arm) => At(X + Dirs.Offsets[arm].X * Reach, Y + Dirs.Offsets[arm].Y * Reach);

    private static RoadNetwork Crossing(int arms = 4, byte across = 2, byte down = 2)
    {
        var roads = new RoadNetwork();
        for (var k = -Reach; k <= Reach; k++)
        {
            if (arms == 4 || k >= 0) roads.Set(At(X, Y + k), down);
            roads.Set(At(X + k, Y), across);
        }
        roads.Set(At(X, Y), Math.Max(across, down));
        return roads;
    }

    private static RoadNetwork Round(RoundaboutSize size, int arms = 4)
    {
        var roads = Crossing(arms);
        roads.AddRoundabout(new(Centre, size));
        return roads;
    }

    private static List<int> Way(RoadNetwork roads, int from, int to)
    {
        var paths = new Pathfinder(roads, roads.SpeedLimit);
        List<int> cells = [from];
        var link = paths.NextLink(from, to);
        var before = -1;
        while (link >= 0 && cells.Count < 200)
        {
            Assert.True(roads.LinkExists(link));
            Assert.True(before < 0 || roads.MayTurn(before, link));
            cells.Add(roads.LinkTo(link));
            if (cells[^1] == to) return cells;
            before = link;
            link = paths.NextAfter(link, to);
        }
        Assert.Fail($"no way from {Grid.FromIndex(from)} to {Grid.FromIndex(to)}");
        return cells;
    }

    [Theory]
    [InlineData(RoundaboutSize.Small, 4)]
    [InlineData(RoundaboutSize.Small, 3)]
    [InlineData(RoundaboutSize.Large, 4)]
    [InlineData(RoundaboutSize.Large, 3)]
    public void BothLeadEveryWay(RoundaboutSize size, int arms)
    {
        Assert.True(Crossing(arms).HasLights(At(X, Y)));
        var roads = Round(size, arms);
        var ends = Enumerable.Range(0, 4).Where(d => arms == 4 || d != (int)Dir4.N).Select(End).ToArray();
        foreach (var from in ends)
        foreach (var to in ends)
            if (from != to) Way(roads, from, to);
        Assert.DoesNotContain(Enumerable.Range(0, Grid.CellCount), roads.HasLights);
        Assert.Equal(new Roundabout(Centre, size), roads.RoundaboutAt(Centre));
        Assert.Equal(size == RoundaboutSize.Small, roads.IsSmallRoundabout(At(X, Y)));
        Assert.Equal(size == RoundaboutSize.Large ? 8 : 0, Enumerable.Range(0, Grid.CellCount).Count(roads.IsRing));
        Assert.Equal(size == RoundaboutSize.Large ? 4 : 0, Enumerable.Range(0, Grid.CellCount).Count(roads.IsRingJoint));
    }

    [Fact]
    public void TheLargeOneIsDrivenAgainstTheClock()
    {
        var roads = Round(RoundaboutSize.Large);
        var east = Way(roads, End((int)Dir4.W), End((int)Dir4.E));
        Assert.Contains(At(X, Y + 1), east);
        Assert.DoesNotContain(At(X, Y - 1), east);
        Assert.DoesNotContain(At(X, Y), east);
        // left, from the north to the east: three quarters of the way round
        var left = Way(roads, End((int)Dir4.N), End((int)Dir4.E));
        Assert.Equal([At(X, Y - 1), At(X - 1, Y - 1), At(X - 1, Y), At(X - 1, Y + 1), At(X, Y + 1), At(X + 1, Y + 1), At(X + 1, Y)], left.Where(roads.IsRing));
        // and right by the one corner between
        Assert.Equal(3, Way(roads, End((int)Dir4.N), End((int)Dir4.W)).Count(roads.IsRing));
    }

    [Fact]
    public void ItsCornersTouchNothingOutside()
    {
        var roads = Round(RoundaboutSize.Large);
        foreach (var (dx, dy) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
        {
            roads.Set(At(X + 2 * dx, Y + dy), 2);
            roads.Set(At(X + dx, Y + 2 * dy), 2);
            Assert.Equal(2, roads.NeighborCount(At(X + dx, Y + dy)));
        }
    }

    [Theory]
    [InlineData(RoundaboutSize.Small)]
    [InlineData(RoundaboutSize.Large)]
    public void TakenAway_TheRoadsAreAsTheyWere(RoundaboutSize size)
    {
        var roads = Crossing(across: size == RoundaboutSize.Large ? (byte)4 : (byte)2);
        // the street that comes from the north is one-way, down to the crossing
        for (var y = Y - Reach; y < Y; y++) roads.SetOneWay(At(X, y), (sbyte)Dir4.S);
        var (lanes, ways, count) = (roads.Lanes.ToArray(), roads.OneWay.ToArray(), roads.RoadCellCount);
        roads.AddRoundabout(new(Centre, size));
        Assert.Single(roads.Roundabouts);
        roads.RemoveRoundabout(At(X, Y));
        Assert.Empty(roads.Roundabouts);
        Assert.Null(roads.RoundaboutAt(Centre));
        Assert.Equal(lanes, roads.Lanes);
        Assert.Equal(ways, roads.OneWay);
        Assert.Equal(count, roads.RoadCellCount);
        Assert.True(roads.HasLights(At(X, Y)));
    }

    /// <summary>A junction right beside the ring stores the lanes of whichever road was drawn last, not those of the arm.</summary>
    [Theory]
    [InlineData(6, 2)]
    [InlineData(2, 6)]
    public void AJunctionRightBesideIt_LeavesTheArmAsWideAsItWas(byte arm, byte side)
    {
        var roads = Crossing(across: arm);
        int joint = At(X + 1, Y), beside = At(X + 2, Y);
        for (var k = -3; k <= 3; k++) roads.Set(At(X + 2, Y + k), side);
        var lanes = roads.Lanes.ToArray();
        roads.AddRoundabout(new(Centre, RoundaboutSize.Large));
        Assert.Equal((arm, arm), (roads.LinkLanes(joint, beside), roads.LinkLanes(beside, joint)));
        Assert.Equal(Roundabout.RingLanes, roads.LinkLanes(joint, At(X + 1, Y - 1)));
        roads.RemoveRoundabout(At(X, Y));
        Assert.Equal(lanes, roads.Lanes);
    }

    /// <summary>A street that is one-way right through is so again.</summary>
    [Fact]
    public void TakenAway_AOneWayStreetRunsThroughAgain()
    {
        var roads = Crossing();
        for (var x = X - Reach; x <= X + Reach; x++) roads.SetOneWay(At(x, Y), (sbyte)Dir4.E);
        var ways = roads.OneWay.ToArray();
        roads.AddRoundabout(new(Centre, RoundaboutSize.Large));
        roads.RemoveRoundabout(At(X, Y));
        Assert.Equal(ways, roads.OneWay);
    }

    /// <summary>From one approach the ring has to be driven round: nobody turns back on the way there.</summary>
    [Fact]
    public void WhoWantsBack_GoesRoundTheLargeOne()
    {
        var roads = Round(RoundaboutSize.Large);
        var paths = new Pathfinder(roads, roads.SpeedLimit);
        var link = RoadNetwork.LinkId(At(X - 3, Y), (int)Dir4.E);
        var ring = 0;
        for (var k = 0; k < 30 && roads.LinkTo(link) != At(X - 4, Y); k++)
        {
            link = paths.NextAfter(link, At(X - 4, Y));
            Assert.True(link >= 0);
            if (roads.IsRing(roads.LinkTo(link))) ring++;
        }
        Assert.Equal(9, ring);
    }
}
