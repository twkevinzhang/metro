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

    private static SimWorld Stacked(int from = 40, int to = 50)
    {
        var w = New();
        Assert.True(w.PlaceRoad(At(30), At(60), 4));
        Assert.True(w.PlaceDeck(At(from), At(to), 4));
        return w;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARampFitsAOneWayRoad_UnlessItRunsAgainstIt(bool raised)
    {
        var w = Stacked();
        Assert.True(w.PlaceOneWay(At(41), At(48), raised));
        foreach (var down in new[] { true, false })
        {
            Assert.Equal(Obstacle.None, w.WhyNoRamp(w.RampFor(At(43), Dir4.E, down)));
            Assert.Equal(Obstacle.OneWay, w.WhyNoRamp(w.RampFor(At(46), Dir4.W, down)));
        }
        Assert.True(w.PlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));

        // nor may it lead on to a road that comes towards it
        w = Stacked();
        Assert.True(w.PlaceOneWay(At(49), At(47), raised));
        Assert.Equal(raised ? Obstacle.None : Obstacle.OneWay, w.WhyNoRamp(new(At(43), Dir4.E, Down: true, Side: true)));
        Assert.Equal(raised ? Obstacle.OneWay : Obstacle.None, w.WhyNoRamp(new(At(43), Dir4.E, Down: false, Side: true)));
        // it finds a place clear of that
        Assert.True(w.CanPlaceRamp(w.RampFor(At(43), Dir4.E, down: !raised)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARoadWithARampIsTurnedTheWayTheRampIsDriven(bool raised)
    {
        var w = Stacked();
        Assert.True(w.PlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));
        Assert.Equal(Obstacle.AgainstRamp, w.WhyNoOneWay(At(48), At(41), raised));
        Assert.False(w.PlaceOneWay(At(48), At(41), raised));
        Assert.Equal(Both, w.Roads.OneWay[Node(raised, 41)]);
        Assert.True(w.PlaceOneWay(At(41), At(48), raised));
        for (var x = 41; x <= 48; x++) Assert.Equal(E, w.Roads.OneWay[Node(raised, x)]);
        Assert.True(w.PlaceOneWay(At(41), At(48), raised));
        Assert.Equal(Both, w.Roads.OneWay[Node(raised, 45)]);

        // a click turns the road all along the ramp, and leaves out the wrong way
        Assert.True(w.ToggleOneWay(At(41), raised));
        for (var x = 41; x <= 48; x++) Assert.Equal(E, w.Roads.OneWay[Node(raised, x)]);
        Assert.True(w.ToggleOneWay(At(44), raised));
        Assert.Equal((Both, Both), (w.Roads.OneWay[Node(raised, 41)], w.Roads.OneWay[Node(raised, 48)]));

        // with a ramp each way there is none left
        Assert.True(w.PlaceRamp(w.RampFor(At(46), Dir4.W, down: true)));
        Assert.Equal(Obstacle.AgainstRamp, w.WhyNoOneWay(At(41), At(48), raised));
        Assert.False(w.ToggleOneWay(At(42), raised));
        Assert.Equal(Both, w.Roads.OneWay[Node(raised, 42)]);
    }

    /// <summary>As in a city of the player's: the deck comes round a corner and ends, one way all along, and there is the exit.</summary>
    [Fact]
    public void AnExitWhereAOneWayDeckEnds_AlsoAfterAJunctionBelow()
    {
        var w = New();
        Assert.True(w.PlaceRoad(At(50, 40), At(50, 60), 6));
        Assert.True(w.PlaceDeck(At(30, 60), At(50, 60), 6));
        Assert.True(w.PlaceDeck(At(50, 60), At(50, 57), 6));
        Assert.True(w.PlaceOneWay(At(30, 60), At(50, 60), raised: true));
        Assert.True(w.PlaceOneWay(At(50, 60), At(50, 57), raised: true));
        Assert.Equal(new Ramp(At(50, 57), Dir4.N, true, true), w.RampOver(At(50, 56), false, down: true));
        Assert.Equal(Obstacle.OneWay, w.WhyNoRamp(w.RampOver(At(50, 56), false, down: false)!.Value));
        Assert.True(w.PlaceRamp(w.RampOver(At(50, 56), false, down: true)!.Value));

        // the deck stops short of a crossing below: it is carried on over that, the way it is driven
        w = New();
        Assert.True(w.PlaceRoad(At(30), At(60), 4));
        Assert.True(w.PlaceRoad(At(45, Y - 3), At(45, Y + 3), 2));
        Assert.True(w.PlaceDeck(At(35), At(44), 4));
        Assert.True(w.PlaceOneWay(At(44), At(35), raised: true));
        Assert.Equal(Obstacle.OneWay, w.WhyNoRamp(w.RampFor(At(47), Dir4.E, down: true)));
        Assert.True(w.PlaceOneWay(At(35), At(44), raised: true));
        Assert.True(w.PlaceRamp(w.RampFor(At(47), Dir4.E, down: true)));
        Assert.Equal((E, E), (w.Roads.OneWay[Node(true, 45)], w.Roads.OneWay[Node(true, 46)]));
    }

    /// <summary>One that carries a road straight on is as wide as the road, so it is one-way with all its lanes too.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStraightRampIsDrivenAsTheRoadsItJoins(bool raised)
    {
        var w = New();
        Assert.True(w.PlaceDeck(At(30), At(40), 4));
        Assert.True(w.PlaceRoad(At(45), At(55), 4));
        var straight = w.RampFor(At(40), Dir4.E, down: true);
        Assert.False(straight.Side);
        var (a, b) = raised ? (At(35), At(40)) : (At(45), At(50));
        var on = Node(true, 42);
        Assert.True(w.PlaceOneWay(b, a, raised));
        Assert.Equal(Obstacle.OneWay, w.WhyNoRamp(straight));
        Assert.True(w.PlaceOneWay(b, a, raised));
        Assert.True(w.PlaceOneWay(a, b, raised));
        Assert.True(w.PlaceRamp(straight));
        Assert.Equal((E, 4), (w.Roads.OneWay[on], w.Roads.LanesForward(RoadNetwork.LinkId(on, (int)Dir4.E))));
        Assert.False(w.Roads.LinkExists(RoadNetwork.LinkId(on, (int)Dir4.W)));
        using (var file = new MemoryStream())
        {
            SaveGame.Save(w, file);
            file.Position = 0;
            Assert.Equal(E, SaveGame.Load(file).Roads.OneWay[on]);
        }

        // opened both ways again, and turned round
        Assert.True(w.PlaceOneWay(a, b, raised));
        Assert.Equal((Both, 2), (w.Roads.OneWay[on], w.Roads.LanesForward(RoadNetwork.LinkId(on, (int)Dir4.E))));
        Assert.True(w.PlaceOneWay(b, a, raised));
        Assert.Equal(W, w.Roads.OneWay[on]);
        // but the other end cannot be driven against that
        var (c, d) = raised ? (At(45), At(50)) : (At(35), At(40));
        Assert.Equal(Obstacle.AgainstRamp, w.WhyNoOneWay(c, d, !raised));
        Assert.True(w.PlaceOneWay(d, c, !raised));
    }

    /// <summary>Everybody gets there, on every kind of ramp and whether they take it or drive past.</summary>
    [Theory]
    [InlineData(true, 50)]
    [InlineData(true, 60)]
    [InlineData(false, 60)]
    public void CarsUseRampsOfOneWayRoads(bool down, int end)
    {
        var w = Stacked(30, end);
        Assert.True(w.PlaceOneWay(At(30), At(60), raised: false));
        Assert.True(w.PlaceOneWay(At(30), At(end), raised: true));
        Assert.True(w.PlaceRamp(w.RampFor(At(end == 50 ? 50 : 44), Dir4.E, down)));
        int arrived = 0, failed = 0;
        w.Traffic.OnArrive = (_, lost, _) => (arrived, failed) = lost ? (arrived, failed + 1) : (arrived + 1, failed);
        for (var i = 0; i < 40; i++)
        {
            w.Traffic.Spawn(Node(down, 32 + i % 6), Node(!down, 58), i, VehicleKinds.Car, 0, i);
            if (end == 60) w.Traffic.Spawn(Node(down, 32 + i % 6), Node(down, 58), 100 + i, VehicleKinds.Car, 0, i);
        }
        for (var now = 0f; now < 400 && w.Traffic.Count + w.Traffic.PendingCount > 0; now += SolidTraffic.StepSeconds) w.Traffic.Step(now, SolidTraffic.StepSeconds);
        Assert.Equal((end == 60 ? 80 : 40, 0), (arrived, failed));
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
