using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

/// <summary>One-way roads, laid by dragging the way they are to be driven, on the ground and above it.</summary>
public class OneWayTests
{
    private const int Y = 40;
    private const sbyte E = (sbyte)Dir4.E, W = (sbyte)Dir4.W, S = (sbyte)Dir4.S, Both = -1;
    private static Int2 At(int x, int y = Y) => new(x, y);
    private static int Node(bool raised, int x, int y = Y) => raised ? RoadNetwork.Deck(Grid.Index(x, y)) : Grid.Index(x, y);

    private static SimWorld New()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 1_000_000;
        return w;
    }

    private static bool Lay(SimWorld w, bool raised, Int2 a, Int2 b, byte lanes) => raised ? w.PlaceDeck(a, b, lanes) : w.PlaceRoad(a, b, lanes);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ItIsDrivenTheWayItWasDragged_AndCostsAsMuchAsTwoLanes(bool raised)
    {
        var w = New();
        var money = w.Budget.Money;
        var cost = 11 * SimWorld.RoadCost(2) * (raised ? SimWorld.DeckCostFactor : 1);
        Assert.Equal(cost, w.QuoteOneWay(At(50), At(40), raised));
        Assert.True(w.PlaceOneWay(At(50), At(40), raised));
        Assert.Equal(cost, money - w.Budget.Money);
        for (var x = 40; x <= 50; x++) Assert.Equal((2, W), (w.Roads.Lanes[Node(raised, x)], w.Roads.OneWay[Node(raised, x)]));
        Assert.True(w.Roads.LinkExists(RoadNetwork.LinkId(Node(raised, 45), (int)Dir4.W)));
        Assert.False(w.Roads.LinkExists(RoadNetwork.LinkId(Node(raised, 45), (int)Dir4.E)));
        Assert.Equal(0, w.Roads.Lanes[Node(!raised, 45)]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OverARoad_OnlyTheDirectionChanges_AndTheSameAgainTakesItBack(bool raised)
    {
        var w = New();
        Assert.True(Lay(w, raised, At(40), At(50), 4));
        var money = w.Budget.Money;
        sbyte[] Ways() => [.. new[] { 41, 42, 45, 48, 49 }.Select(x => w.Roads.OneWay[Node(raised, x)])];
        Assert.True(w.PlaceOneWay(At(42), At(48), raised));
        Assert.Equal([Both, E, E, E, Both], Ways());
        Assert.True(w.PlaceOneWay(At(48), At(42), raised));
        Assert.Equal([Both, W, W, W, Both], Ways());
        Assert.True(w.PlaceOneWay(At(48), At(42), raised));
        Assert.Equal([Both, Both, Both, Both, Both], Ways());
        Assert.Equal(4, w.Roads.Lanes[Node(raised, 45)]);
        Assert.Equal(money, w.Budget.Money);
        // it goes on past the end of the road: only the new part is paid for, and all of it is one-way
        Assert.Equal(3 * SimWorld.RoadCost(2) * (raised ? SimWorld.DeckCostFactor : 1), w.QuoteOneWay(At(48), At(53), raised));
        Assert.True(w.PlaceOneWay(At(48), At(53), raised));
        Assert.Equal((E, E, 4, 2), (w.Roads.OneWay[Node(raised, 49)], w.Roads.OneWay[Node(raised, 53)], w.Roads.Lanes[Node(raised, 49)], w.Roads.Lanes[Node(raised, 53)]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void JunctionsOnItStayOpenToTheOtherRoad(bool raised)
    {
        var w = New();
        Assert.True(Lay(w, raised, At(45, Y - 5), At(45, Y + 5), 4));
        Assert.True(w.PlaceOneWay(At(40), At(50), raised));
        var crossing = Node(raised, 45);
        Assert.Equal((4, Both), (w.Roads.Lanes[crossing], w.Roads.OneWay[crossing]));
        foreach (var (way, open) in new[] { (Dir4.E, true), (Dir4.W, false), (Dir4.S, true), (Dir4.N, true) })
            Assert.Equal(open, w.Roads.LinkExists(RoadNetwork.LinkId(crossing, (int)way)));
        // turned round it leads through as well
        Assert.True(w.PlaceOneWay(At(50), At(40), raised));
        Assert.True(w.Roads.LinkExists(RoadNetwork.LinkId(crossing, (int)Dir4.W)));
        Assert.False(w.Roads.LinkExists(RoadNetwork.LinkId(crossing, (int)Dir4.E)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ItGoesRoundACorner(bool raised)
    {
        var w = New();
        Assert.True(w.PlaceOneWay(At(40), At(45), raised));
        Assert.True(w.PlaceOneWay(At(45, Y + 1), At(45, Y + 5), raised));
        Assert.Equal((E, S), (w.Roads.OneWay[Node(raised, 45)], w.Roads.OneWay[Node(raised, 45, Y + 1)]));
        Assert.True(w.Roads.LinkExists(RoadNetwork.LinkId(Node(raised, 45), (int)Dir4.S)));
        Assert.False(w.Roads.LinkExists(RoadNetwork.LinkId(Node(raised, 45, Y + 1), (int)Dir4.N)));
        Assert.False(w.Roads.LinkExists(RoadNetwork.LinkId(Node(raised, 45), (int)Dir4.W)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClickTurnsTheWholeStretch_AndDoesNothingOffTheRoad(bool raised)
    {
        var w = New();
        Assert.False(w.PlaceOneWay(At(45), At(45), raised));
        Assert.Equal(0, w.Roads.Lanes[Node(raised, 45)]);
        Assert.True(Lay(w, raised, At(40), At(50), 2));
        foreach (var way in new[] { E, W, Both })
        {
            Assert.True(w.PlaceOneWay(At(45), At(45), raised));
            Assert.Equal((way, way), (w.Roads.OneWay[Node(raised, 40)], w.Roads.OneWay[Node(raised, 50)]));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RampsAndOneWayRoadsKeepApart(bool raised)
    {
        SimWorld Stacked()
        {
            var w = New();
            Assert.True(w.PlaceRoad(At(30), At(60), 4));
            Assert.True(w.PlaceDeck(At(40), At(50), 4));
            return w;
        }
        var w = Stacked();
        Assert.True(w.PlaceOneWay(At(42), At(47), raised));
        Assert.Equal(Obstacle.OneWay, w.WhyNoRamp(w.RampFor(At(43), Dir4.E, down: true)));

        w = Stacked();
        Assert.True(w.PlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));
        Assert.Equal(Obstacle.Ramp, w.WhyNoOneWay(At(41), At(48), raised));
        Assert.False(w.PlaceOneWay(At(41), At(48), raised));
        Assert.Equal(Both, w.Roads.OneWay[Node(raised, 41)]);

        // nor does one that carries a road straight on lead to a one-way one
        w = New();
        Assert.True(w.PlaceDeck(At(30), At(40), 2));
        Assert.True(w.PlaceRoad(At(45), At(55), 2));
        var straight = w.RampFor(At(40), Dir4.E, down: true);
        Assert.False(straight.Side);
        Assert.True(w.CanPlaceRamp(straight));
        var (a, b) = raised ? (At(35), At(40)) : (At(45), At(50));
        Assert.True(w.PlaceOneWay(a, b, raised));
        Assert.Equal(Obstacle.OneWay, w.WhyNoRamp(straight));
        Assert.True(w.PlaceOneWay(a, b, raised));
        Assert.True(w.PlaceRamp(straight));
        Assert.Equal(Obstacle.Ramp, w.WhyNoOneWay(a, b, raised));
    }

    [Fact]
    public void ItCrossesTheHighway_ButDoesNotTurnIt()
    {
        var w = New();
        const int x = SimWorld.HighwayX;
        Assert.True(w.PlaceOneWay(At(x - 3), At(x + 3), raised: false));
        Assert.Equal((E, Both, E), (w.Roads.OneWay[Node(false, x - 1)], w.Roads.OneWay[Node(false, x)], w.Roads.OneWay[Node(false, x + 1)]));
        Assert.Equal(6, w.Roads.Lanes[Node(false, x)]);
        Assert.Equal(Obstacle.Highway, w.WhyNoOneWay(At(x, 20), At(x, 25), raised: false));
        Assert.Equal(Obstacle.AlongHighway, w.WhyNoOneWay(At(x + 1, 20), At(x + 1, 25), raised: false));
    }

    [Fact]
    public void WithoutTheMoneyNothingIsBuilt_ButTurningARoadIsFree()
    {
        var w = New();
        Assert.True(w.PlaceDeck(At(40), At(45), 2));
        w.Budget.Money = -100;
        Assert.False(w.PlaceOneWay(At(40), At(50), raised: true));
        Assert.Equal((0, Both), (w.Roads.Lanes[Node(true, 50)], w.Roads.OneWay[Node(true, 42)]));
        Assert.True(w.PlaceOneWay(At(40), At(45), raised: true));
        Assert.Equal(E, w.Roads.OneWay[Node(true, 42)]);
        Assert.Equal(-100, w.Budget.Money);
    }

    [Fact]
    public void ASavedCityKeepsThem()
    {
        var w = New();
        Assert.True(w.PlaceDeck(At(40), At(50), 4));
        Assert.True(w.PlaceOneWay(At(48), At(44), raised: true));
        Assert.True(w.PlaceOneWay(At(40, 60), At(50, 60), raised: false));
        var again = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal(w.Roads.Lanes, again.Roads.Lanes);
        Assert.Equal(w.Roads.OneWay, again.Roads.OneWay);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CarsKeepToTheDirection(bool raised)
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceOneWay(At(40), At(50), raised));
        var arrivals = new List<bool>();
        w.Traffic.OnArrive = (_, failed, _) => arrivals.Add(failed);
        w.Traffic.Spawn(Node(raised, 40), Node(raised, 50), 1, 0, 0);
        for (var now = 0.0; now < 200 && arrivals.Count == 0;) w.Traffic.Step(now += SimClock.PhysicsPerTick, (float)SimClock.PhysicsPerTick);
        Assert.Equal([false], arrivals);
        w.Traffic.Spawn(Node(raised, 50), Node(raised, 40), 2, 0, 200);
        Assert.Equal([false, true], arrivals);
    }
}
