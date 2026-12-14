using OpenCity.Sim;

namespace OpenCity.Sim.Tests.Roads;

public class RoadNetworkTests
{
    private static int L(int x, int y, Dir4 d) => RoadNetwork.LinkId(Grid.Index(x, y), (int)d);

    [Fact]
    public void PlaceLine_Horizontal_CreatesCellsAndTwoWayLinks()
    {
        var w = SimWorld.CreateEmpty(1);
        Assert.True(w.PlaceRoad(new(10, 10), new(14, 10), 2));
        Assert.Equal(5, w.Roads.RoadCellCount);
        Assert.True(w.Roads.LinkExists(L(10, 10, Dir4.E)));
        Assert.True(w.Roads.LinkExists(L(11, 10, Dir4.W)));
        Assert.False(w.Roads.LinkExists(L(14, 10, Dir4.E)));
        Assert.Equal(Specs.StartMoney - 500, w.Budget.Money);
    }

    [Fact]
    public void OneWay_OnlyForwardLink()
    {
        var w = SimWorld.CreateEmpty(1);
        w.PlaceRoad(new(10, 10), new(14, 10), 4);
        Assert.True(w.ToggleOneWay(new(12, 10)));
        Assert.True(w.Roads.LinkExists(L(11, 10, Dir4.E)));
        Assert.False(w.Roads.LinkExists(L(12, 10, Dir4.W)));
        Assert.Equal(4, w.Roads.LanesForward(L(11, 10, Dir4.E)));
        // whole straight run is one-way
        Assert.Equal((sbyte)Dir4.E, w.Roads.OneWay[Grid.Index(10, 10)]);
        Assert.Equal((sbyte)Dir4.E, w.Roads.OneWay[Grid.Index(14, 10)]);
    }

    [Fact]
    public void SixLanes_TwoWay_Has3LanesEachDirection()
    {
        var w = SimWorld.CreateEmpty(1);
        w.PlaceRoad(new(10, 10), new(12, 10), 6);
        Assert.Equal(3, w.Roads.LanesForward(L(10, 10, Dir4.E)));
        Assert.Equal(3, w.Roads.LanesForward(L(11, 10, Dir4.W)));
    }

    [Fact]
    public void Bulldoze_RemovesLinks_BumpsVersion()
    {
        var w = SimWorld.CreateEmpty(1);
        w.PlaceRoad(new(10, 10), new(14, 10), 2);
        var v = w.Roads.Version;
        w.Bulldoze(new(12, 10), new(12, 10));
        Assert.False(w.Roads.LinkExists(L(11, 10, Dir4.E)));
        Assert.True(w.Roads.Version > v);
    }

    [Fact]
    public void PlaceLine_Diagonal_Rejected()
    {
        var w = SimWorld.CreateEmpty(1);
        Assert.False(w.PlaceRoad(new(10, 10), new(14, 12), 2));
        Assert.Equal(0, w.Roads.RoadCellCount);
    }

    [Fact]
    public void PlaceLine_InsufficientFunds_Rejected()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 50;
        Assert.False(w.PlaceRoad(new(10, 10), new(14, 10), 2));
        Assert.Contains(SimEvent.NotEnoughMoney, w.Events);
        Assert.Equal(0, w.Roads.RoadCellCount);
    }

    [Fact]
    public void Widen_ExistingRoad_ChangesLanesAndCharges()
    {
        var w = SimWorld.CreateEmpty(1);
        w.PlaceRoad(new(10, 10), new(14, 10), 2);
        var before = w.Budget.Money;
        w.PlaceRoad(new(10, 10), new(14, 10), 6);
        Assert.Equal(6, w.Roads.Lanes[Grid.Index(12, 10)]);
        Assert.Equal(before - 5 * 300, w.Budget.Money);
    }

    [Fact]
    public void SideStreet_DrawnAcrossAvenue_DoesNotPinchIt()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 1_000_000;
        w.PlaceRoad(new(10, 20), new(40, 20), 6);
        w.PlaceRoad(new(25, 10), new(25, 30), 2); // overwrites the junction cell with 2 lanes
        var intoJunction = RoadNetwork.LinkId(Grid.Index(24, 20), (int)Dir4.E);
        var outOfJunction = RoadNetwork.LinkId(Grid.Index(25, 20), (int)Dir4.E);
        Assert.Equal(3, w.Roads.LanesForward(intoJunction));
        Assert.Equal(3, w.Roads.LanesForward(outOfJunction));
        Assert.Equal(17f, w.Roads.SpeedLimit(intoJunction));
        Assert.Equal(1, w.Roads.LanesForward(RoadNetwork.LinkId(Grid.Index(25, 19), (int)Dir4.S)));
    }
}
