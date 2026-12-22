namespace OpenCity.Sim.Tests;

public class RoadNetworkTests
{
    private static int L(int x, int y, Dir4 d) => RoadNetwork.LinkId(Grid.Index(x, y), (int)d);

    private static RoadNetwork Row(int from, int to, byte lanes)
    {
        var roads = new RoadNetwork();
        for (var x = from; x <= to; x++) roads.Set(Grid.Index(x, 20), lanes);
        return roads;
    }

    [Fact]
    public void Neighbours_AreLinkedBothWays_AndTheEndLeadsNowhere()
    {
        var roads = Row(10, 14, 2);
        Assert.Equal(5, roads.RoadCellCount);
        Assert.True(roads.LinkExists(L(10, 20, Dir4.E)));
        Assert.True(roads.LinkExists(L(11, 20, Dir4.W)));
        Assert.False(roads.LinkExists(L(14, 20, Dir4.E)));
    }

    [Fact]
    public void OneWay_OnlyForwardLink_WithEveryLane()
    {
        var roads = Row(10, 14, 4);
        for (var x = 10; x <= 14; x++) roads.SetOneWay(Grid.Index(x, 20), (sbyte)Dir4.E);
        Assert.True(roads.LinkExists(L(11, 20, Dir4.E)));
        Assert.False(roads.LinkExists(L(12, 20, Dir4.W)));
        Assert.Equal(4, roads.LanesForward(L(11, 20, Dir4.E)));
    }

    [Fact]
    public void SixLanes_TwoWay_Has3LanesEachDirection()
    {
        var roads = Row(10, 12, 6);
        Assert.Equal(3, roads.LanesForward(L(10, 20, Dir4.E)));
        Assert.Equal(3, roads.LanesForward(L(11, 20, Dir4.W)));
    }

    [Fact]
    public void RemovedCell_TakesItsLinksAlong_AndBumpsVersion()
    {
        var roads = Row(10, 14, 2);
        var v = roads.Version;
        roads.Set(Grid.Index(12, 20), 0);
        Assert.False(roads.LinkExists(L(11, 20, Dir4.E)));
        Assert.True(roads.Version > v);
    }

    [Fact]
    public void NarrowJunctionCell_DoesNotPinchTheAvenue()
    {
        var roads = Row(10, 40, 6);
        for (var y = 10; y <= 30; y++) roads.Set(Grid.Index(25, y), 2);
        Assert.Equal(3, roads.LanesForward(L(24, 20, Dir4.E)));
        Assert.Equal(3, roads.LanesForward(L(25, 20, Dir4.E)));
        Assert.Equal(17f, roads.SpeedLimit(L(24, 20, Dir4.E)));
        Assert.Equal(1, roads.LanesForward(L(25, 19, Dir4.S)));
    }
}
