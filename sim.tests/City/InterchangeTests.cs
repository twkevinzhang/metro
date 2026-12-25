using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class InterchangeTests
{
    private const int X = SimWorld.HighwayX, Y = Grid.Size / 2;
    private static readonly Int2 Entry = new(X, Y);

    private static SimWorld New()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 1_000_000;
        return w;
    }

    private const InterchangeKind Diamond = InterchangeKind.Diamond, Trumpet = InterchangeKind.Trumpet, Cloverleaf = InterchangeKind.Cloverleaf;

    private static SimWorld Built(InterchangeKind kind = Diamond)
    {
        var w = New();
        Assert.True(w.PlaceInterchange(Entry, kind));
        return w;
    }

    [Fact]
    public void ReplacesTheLightsWhereTheStreetMeetsTheHighway()
    {
        var w = New();
        Assert.Equal([Entry], w.InterchangeSites(Diamond));
        Assert.True(w.PlaceInterchange(Entry, Diamond));
        Assert.Equal(1_000_000 - Specs.InterchangeCost(Diamond), w.Budget.Money);
        Assert.False(w.Roads.HasLights(Grid.Index(Entry)));
        // the street now goes on to the ramps on the far side
        Assert.True(w.Roads.HasLights(Grid.Index(X - 2, Y)));
        Assert.True(w.Roads.HasLights(Grid.Index(X + 2, Y)));
        Assert.Empty(w.InterchangeSites(Diamond));
        Assert.False(w.PlaceInterchange(Entry, Diamond));
    }

    [Fact]
    public void NeedsAStreetToTheHighway_AndMoney()
    {
        var w = New();
        Assert.False(w.PlaceInterchange(new(X, 30), Diamond));
        Assert.False(w.PlaceInterchange(new(X + 3, Y), Diamond));
        w.Budget.Money = Specs.InterchangeCost(Diamond) - 1;
        Assert.False(w.PlaceInterchange(Entry, Diamond));
        Assert.Equal(Specs.InterchangeCost(Diamond) - 1, w.Budget.Money);
        Assert.Empty(w.Roads.Interchanges);
    }

    [Fact]
    public void TwoNeedRoomBetweenThem()
    {
        var w = Built();
        // the ramps of one would run into the other's without a free cell between them
        const int near = Y + 2 * Interchange.Half + 1, next = near + 1;
        Assert.True(w.PlaceRoad(new(X + 1, next), new(X + 6, next), 2));
        Assert.True(w.CanPlaceInterchange(new(X, next), Diamond));
        w.Bulldoze(new(X + 1, next), new(X + 6, next));
        Assert.True(w.PlaceRoad(new(X + 1, near), new(X + 6, near), 2));
        Assert.False(w.CanPlaceInterchange(new(X, near), Diamond));
    }

    [Fact]
    public void TooCloseToTheEdgeOfTheMap_ThereIsNoRoom()
    {
        var w = New();
        foreach (var (y, fits) in new[] { (Interchange.Half, false), (Interchange.Half + 1, true) })
        {
            Assert.True(w.PlaceRoad(new(X + 1, y), new(X + 6, y), 2));
            Assert.Equal(fits, w.CanPlaceInterchange(new(X, y), Diamond));
            w.Bulldoze(new(X + 1, y), new(X + 6, y));
        }
    }

    [Fact]
    public void ZonedBuildingsMakeWay_PublicOnesDoNot()
    {
        var w = New();
        w.PaintZone(new(X + 2, Y + 1), new(X + 2, Y + 3), ZoneType.Residential);
        var home = w.Build(new(X + 2, Y + 1)).Id;
        Assert.Equal(Specs.InterchangeCost(Diamond) + Specs.BulldozeCost, w.QuoteInterchange(Entry, Diamond));

        Assert.True(w.PlaceUtility(new(X + 2, Y + 4), BuildingKind.SmallPark));
        Assert.False(w.PlaceInterchange(Entry, Diamond));
        Assert.NotNull(w.Buildings[home]);

        w.Bulldoze(new(X + 2, Y + 4), new(X + 2, Y + 4));
        var money = w.Budget.Money;
        Assert.True(w.PlaceInterchange(Entry, Diamond));
        Assert.Equal(money - Specs.InterchangeCost(Diamond) - Specs.BulldozeCost, w.Budget.Money);
        Assert.Null(w.Buildings[home]);
        Assert.Equal(ZoneType.None, w.Zones[Grid.Index(X + 2, Y + 2)]);
    }

    [Fact]
    public void NothingIsBuiltInsideIt_OrOntoItsRamps()
    {
        var w = Built();
        var inside = new Int2(X + 1, Y + 3);
        w.PaintZone(inside, inside, ZoneType.Residential);
        Assert.Equal(ZoneType.None, w.Zones[Grid.Index(inside)]);
        Assert.False(w.CanZone(inside));
        Assert.False(w.CanBuildOn(inside));
        Assert.False(w.PlaceRoad(new(X + 1, Y + 3), new(X + 6, Y + 3), 2), "through it");
        Assert.False(w.PlaceRoad(new(X + 2, Y + 3), new(X + 6, Y + 3), 2), "onto a ramp");
        // a street may run right beside a ramp: the two do not join
        Assert.True(w.PlaceRoad(new(X + 3, Y - 6), new(X + 3, Y - 1), 2), "beside a ramp");
        Assert.Equal(2, w.Roads.NeighborCount(Grid.Index(X + 2, Y - 3)));
        Assert.False(w.Roads.LinkExists(RoadNetwork.LinkId(Grid.Index(X + 3, Y - 3), (int)Dir4.W)));
        Assert.False(w.ToggleOneWay(new(X + 2, Y + 3)));
        // the street below can still be widened
        Assert.True(w.PlaceRoad(new(X - 2, Y), new(X + 4, Y), 6));
        Assert.Equal(6, w.Roads.Lanes[Grid.Index(X + 1, Y)]);
        Assert.Single(w.Roads.Interchanges);
    }

    [Theory]
    [InlineData(X + 2, Y + 3)]
    [InlineData(X, Y - 2)]
    public void TheBulldozerTakesAllOfIt_AndTheLightsAreBack(int x, int y)
    {
        var w = Built();
        var money = w.Budget.Money;
        Assert.True(w.Bulldoze(new(x, y), new(x, y)));
        Assert.Equal(money - Specs.BulldozeCost, w.Budget.Money);
        Assert.Empty(w.Roads.Interchanges);
        Assert.True(w.Roads.HasLights(Grid.Index(Entry)));
        Assert.All(new Interchange(Entry, Diamond).Ramps(), r => Assert.False(w.Roads.IsRoad(r.Cell)));
        Assert.True(w.CanPlaceInterchange(Entry, Diamond));
    }

    [Fact]
    public void CostsItsUpkeepEveryDay()
    {
        long Spent(SimWorld w)
        {
            w.Clock.Tick = 72000 - 1;
            w.Step();
            return w.Budget.LastExpense;
        }
        var plain = New();
        // the street to the far ramps is the city's as well
        Assert.True(plain.PlaceRoad(new(X - 2, Y), new(X - 1, Y), 4));
        Assert.Equal(Spent(plain) + Specs.InterchangeUpkeep(Diamond) * FinanceSpecs.Inflation(1), Spent(Built()), 1.0);
    }

    [Fact]
    public void ASaveBringsItBack_AndOlderSavesHaveNone()
    {
        var w = Built();
        var back = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal(w.Roads.Interchanges, back.Roads.Interchanges);
        Assert.Equal(w.Roads.Lanes, back.Roads.Lanes);
        Assert.Equal(w.Roads.OneWay, back.Roads.OneWay);
        Assert.Equal(w.Roads.Highway, back.Roads.Highway);
        Assert.True(back.Roads.IsOverpass(Grid.Index(Entry)));

        var old = SaveGame.Capture(New());
        old.Interchanges = null;
        Assert.Empty(SimWorld.Restore(old).Roads.Interchanges);
    }

    [Theory]
    [InlineData(Diamond)]
    [InlineData(Trumpet)]
    [InlineData(Cloverleaf)]
    public void TheSampleCityHasRoomForEveryKindAtItsEntrance(InterchangeKind kind)
    {
        var w = DemoCity.Create(42);
        var homes = w.Buildings.Count(b => b is not null);
        var streets = w.Roads.RoadCellCount;
        Assert.Contains(Entry, w.InterchangeSites(kind));
        Assert.True(w.PlaceInterchange(Entry, kind));
        Assert.Equal(homes, w.Buildings.Count(b => b is not null));
        Assert.True(w.Roads.RoadCellCount > streets);
    }

    [Fact]
    public void AOneWayStreet_StaysOneWayUnderTheHighway()
    {
        var w = Built();
        Assert.True(w.ToggleOneWay(new(X + 1, Y)));
        Assert.Equal((sbyte)Dir4.E, w.Roads.OneWay[Grid.Index(X - 1, Y)]);
        Assert.Equal(-1, w.Roads.OneWay[Grid.Index(Entry)]);

        // and one that was so before is so on the far side as well
        w = New();
        Assert.True(w.ToggleOneWay(new(X + 1, Y)));
        Assert.True(w.PlaceInterchange(Entry, Diamond));
        Assert.Equal((sbyte)Dir4.E, w.Roads.OneWay[Grid.Index(X - 1, Y)]);
    }

    [Fact]
    public void ABusLinePassesUnderTheHighway()
    {
        var w = Built();
        Assert.True(w.PlaceRoad(new(X - 6, Y), new(X - 3, Y), 4));
        Assert.True(w.ToggleBusStop(new(X - 5, Y)));
        Assert.True(w.ToggleBusStop(new(X + 3, Y)));
        Assert.True(w.CreateBusLine([new(X - 5, Y), new(X + 3, Y)], false));
        Assert.Single(w.BusLinesThrough(Entry));
        Assert.Empty(w.BusLinesThrough(new(X, Y - 1)));
    }

    /// <summary>What the pointer means: any cell the interchange would take up.</summary>
    [Fact]
    public void ThePointerFindsTheJunctionNearIt()
    {
        var w = New();
        Assert.Equal(Entry, w.JunctionNear(new(X + 2, Y - 5), Diamond));
        Assert.Null(w.JunctionNear(new(X + 2, Y - 9), Diamond));
        Assert.True(w.PlaceInterchange(Entry, Diamond));
        Assert.Null(w.JunctionNear(Entry, Diamond));
    }

    /// <summary>The command the tool sends.</summary>
    [Fact]
    public void TheCommandBuildsIt()
    {
        var w = New();
        new PlaceInterchange(Entry, Diamond).Apply(w);
        Assert.Equal([new Interchange(Entry, Diamond, LaidWest: 2)], w.Roads.Interchanges);
    }

    [Fact]
    public void EachKindHasItsPrice()
    {
        foreach (var (kind, cost, upkeep) in new[] { (Diamond, 15_000, 100), (Trumpet, 25_000, 150), (Cloverleaf, 45_000, 250) })
        {
            Assert.Equal((cost, upkeep), (Specs.InterchangeCost(kind), Specs.InterchangeUpkeep(kind)));
            Assert.Equal(1_000_000 - cost, Built(kind).Budget.Money);
        }
    }

    [Fact]
    public void ATrumpetWidensToTheFarSide_WhicheverSideTheStreetIsOn()
    {
        Assert.False(Built(Trumpet).Roads.Interchanges[0].Turned);

        var w = New();
        const int y = Y + 30;
        Assert.True(w.PlaceRoad(new(X - 6, y), new(X - 1, y), 4));
        Assert.True(w.PlaceInterchange(new(X, y), Trumpet));
        Assert.True(w.Roads.Interchanges[0].Turned);
        Assert.True(w.Roads.IsRoad(new Int2(X + 5, y + 4)));
        Assert.False(w.Roads.IsRoad(new Int2(X - 5, y + 4)));
    }

    [Fact]
    public void ATrumpetIsForAStreetThatEndsAtTheHighway()
    {
        var w = New();
        Assert.True(w.PlaceRoad(new(X - 6, Y), new(X - 1, Y), 4));
        Assert.False(w.CanPlaceInterchange(Entry, Trumpet));
        Assert.True(w.CanPlaceInterchange(Entry, Cloverleaf));
        Assert.Empty(w.InterchangeSites(Trumpet));
    }

    [Theory]
    [InlineData(Trumpet)]
    [InlineData(Cloverleaf)]
    public void TheOthersHaveNoLights_AndNothingJoinsTheirRamps(InterchangeKind kind)
    {
        var w = Built(kind);
        var it = w.Roads.Interchanges[0];
        for (var x = it.Low.X; x <= it.High.X; x++) Assert.False(w.Roads.HasLights(Grid.Index(x, Y)));
        // a street that ends beside the outer ramp on the far side does not join it
        Assert.True(w.PlaceRoad(new(it.Low.X - 3, Y - 4), new(it.Low.X - 1, Y - 4), 2));
        Assert.False(w.Roads.LinkExists(RoadNetwork.LinkId(Grid.Index(it.Low.X - 1, Y - 4), (int)Dir4.E)));
        // the street of a cloverleaf goes on beyond; that of a trumpet has run into a ramp, and stops there
        Assert.True(w.PlaceRoad(new(it.Low.X - 3, Y), new(it.Low.X - 1, Y), 4));
        Assert.Equal(kind == Cloverleaf, w.Roads.LinkExists(RoadNetwork.LinkId(Grid.Index(it.Low.X - 1, Y), (int)Dir4.E)));
    }

    [Theory]
    [InlineData(Diamond)]
    [InlineData(Trumpet)]
    [InlineData(Cloverleaf)]
    public void TakenAway_TheRoadsAreAsBefore_AndAnyOtherFits(InterchangeKind kind)
    {
        var before = New();
        var w = Built(kind);
        Assert.True(w.Bulldoze(new(X - 2, Y - 8), new(X - 2, Y - 8)));
        Assert.Equal(before.Roads.Lanes, w.Roads.Lanes);
        Assert.Equal(before.Roads.OneWay, w.Roads.OneWay);
        foreach (var other in new[] { Diamond, Trumpet, Cloverleaf }) Assert.True(w.CanPlaceInterchange(Entry, other));
    }

    [Fact]
    public void ASaveKnowsWhichKindEachIs()
    {
        var w = Built(Cloverleaf);
        const int y = Y + 30;
        Assert.True(w.PlaceRoad(new(X - 6, y), new(X - 1, y), 4));
        Assert.True(w.PlaceInterchange(new(X, y), Trumpet));
        var back = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal(w.Roads.Interchanges, back.Roads.Interchanges);
        Assert.Equal(w.Roads.Lanes, back.Roads.Lanes);
        Assert.Equal(w.Roads.OneWay, back.Roads.OneWay);

        var plain = SaveGame.Capture(Built());
        plain.InterchangeKinds = null;
        Assert.Equal(new Interchange(Entry, Diamond), SimWorld.Restore(plain).Roads.Interchanges[0]);
    }

    [Fact]
    public void ThePointerMeansTheJunctionWhoseGroundItIsOn()
    {
        var w = New();
        Assert.Null(w.JunctionNear(new(X - 5, Y - 10), Diamond));
        Assert.Equal(Entry, w.JunctionNear(new(X - 5, Y - 10), Trumpet));
        Assert.Null(w.JunctionNear(new(X + 5, Y - 10), Trumpet));
        Assert.Equal(Entry, w.JunctionNear(new(X + 4, Y - 9), Cloverleaf));
        Assert.Null(w.JunctionNear(new(X + 5, Y - 9), Cloverleaf));
        Assert.Null(w.JunctionNear(new(X + 4, Y - 10), Cloverleaf));
    }

    [Fact]
    public void AwayFromTheLightsOnTheHighway_ItSaysSo()
    {
        var w = New();
        Assert.True(w.PlaceRoad(new(X + 20, Y - 6), new(X + 20, Y + 6), 4));
        // a crossing of two streets, however much room there is around it
        Assert.Equal(Obstacle.NoLights, w.WhyNoInterchange(new(X + 20, Y), Cloverleaf));
        Assert.Equal(Obstacle.NoLights, w.WhyNoInterchange(new(X, Y + 3), Cloverleaf));
        Assert.True(w.PlaceInterchange(Entry, Cloverleaf));
        Assert.Equal(Obstacle.Interchange, w.WhyNoInterchange(Entry, Diamond));
        Assert.Equal(Obstacle.Interchange, w.WhyNoInterchange(new(X + 4, Y - 9), Diamond));
    }

    [Fact]
    public void ACloverleafFromASaveWhenItWasWider_IsAsNarrowAsANewOne()
    {
        var w = Built(Cloverleaf);
        var old = SaveGame.Capture(w);
        // its ramps lay five cells from the highway and its loops three, and the street had been laid a cell further each way for them
        old.InterchangeKinds = [.. old.InterchangeKinds!.Select(k => (int[])[k[0], k[1], k[2] + 1, k[3] + 1, 1, k[5]])];
        var it = w.Roads.Interchanges[0];
        Assert.Equal((4, 1), (it.LaidWest, it.LaidEast));
        old.Lanes[Grid.Index(X - 5, Y)] = old.Lanes[Grid.Index(X + 5, Y)] = old.Lanes[Grid.Index(X - 4, Y)];
        foreach (var (dx, dy) in new[] { (-5, -9), (-5, 4), (5, 9), (5, -4), (-3, -7), (-3, -2), (3, 7), (3, 2) })
        {
            var cell = Grid.Index(X + dx, Y + dy);
            (old.Lanes[cell], old.OneWay[cell]) = (Interchange.RampLanes, (sbyte)Dir4.N);
            old.Highway!.Add(cell);
        }
        var back = SimWorld.Restore(old);
        Assert.Equal(w.Roads.Lanes, back.Roads.Lanes);
        Assert.Equal(w.Roads.OneWay, back.Roads.OneWay);
        Assert.Equal(w.Roads.Highway, back.Roads.Highway);
        Assert.Equal(it, back.Roads.Interchanges[0]);
        Assert.Null(back.InterchangeAt(new(X - 5, Y - 9)));
        // saved again it is of the present shape
        Assert.Equal(Interchange.Shapes - 1, SaveGame.Capture(back).InterchangeKinds![0][4]);
    }

    [Fact]
    public void ACloverleafFromAnOlderSave_IsAsShortAsANewOne()
    {
        var w = Built(Cloverleaf);
        var old = SaveGame.Capture(w);
        // it was a cell longer at both ends: its ramps left the highway at 10 and its loops came back to it at 8
        old.InterchangeKinds = [.. old.InterchangeKinds!.Select(k => k[..4])];
        foreach (var (dx, dy) in new[] { (-2, -10), (5, 10), (-5, 3), (-2, -8), (3, 8), (3, -3) })
        {
            var cell = Grid.Index(X + dx, Y + dy);
            (old.Lanes[cell], old.OneWay[cell]) = (Interchange.RampLanes, (sbyte)Dir4.W);
            old.Highway!.Add(cell);
        }
        var back = SimWorld.Restore(old);
        Assert.Equal(w.Roads.Lanes, back.Roads.Lanes);
        Assert.Equal(w.Roads.OneWay, back.Roads.OneWay);
        Assert.Equal(w.Roads.Highway, back.Roads.Highway);
        Assert.Null(back.InterchangeAt(new(X - 2, Y - 10)));
    }

    /// <summary>Streets every five cells, as in a town: columns 40 to 80 and rows 20 to 60; every second one has four lanes.</summary>
    private static SimWorld Town()
    {
        var w = New();
        for (var k = 0; k <= 8; k++)
        {
            Assert.True(w.PlaceRoad(new(40 + 5 * k, 20), new(40 + 5 * k, 60), k % 2 == 0 ? (byte)4 : (byte)2));
            Assert.True(w.PlaceRoad(new(40, 20 + 5 * k), new(80, 20 + 5 * k), k % 2 == 0 ? (byte)4 : (byte)2));
        }
        return w;
    }

    [Theory]
    [InlineData(Diamond, false)]
    [InlineData(Diamond, true)]
    [InlineData(Cloverleaf, false)]
    [InlineData(Cloverleaf, true)]
    [InlineData(InterchangeKind.Roundabout, false)]
    [InlineData(InterchangeKind.Roundabout, true)]
    public void InTown_ItTakesTheStreetsInItsWay_AndThoseBesideItStay(InterchangeKind kind, bool across)
    {
        var w = Town();
        var centre = new Int2(60, 40);
        var it = w.InterchangeFor(centre, kind, across);
        var streets = 0;
        for (var y = it.Low.Y; y <= it.High.Y; y++)
        for (var x = it.Low.X; x <= it.High.X; x++)
            if (w.Roads.IsRoad(new Int2(x, y)) && !it.IsAbove(new(x, y)) && (!it.IsBelow(new(x, y)) || Math.Abs(it.Out(new(x, y))) <= it.Hollow)) streets++;
        Assert.True(streets > 0);
        Assert.Equal(Obstacle.None, w.WhyNoInterchange(centre, kind, across));
        var lanes = (byte[])w.Roads.Lanes.Clone();
        Assert.Equal(Specs.InterchangeCost(kind) + Specs.BulldozeCost * streets, w.QuoteInterchange(centre, kind, across));
        var money = w.Budget.Money;
        Assert.True(w.PlaceInterchange(centre, kind, across));
        Assert.Equal(money - w.Budget.Money, Specs.InterchangeCost(kind) + Specs.BulldozeCost * streets);
        it = w.Roads.Interchanges[0];
        Assert.Equal(across, it.Across);
        var ramps = it.Ramps().Select(r => r.Cell).ToHashSet();
        // inside it only the two roads and the ramps are left, and no ramp has anything to do with the streets around
        for (var y = it.Low.Y; y <= it.High.Y; y++)
        for (var x = it.Low.X; x <= it.High.X; x++)
            Assert.Equal(it.IsAbove(new(x, y)) || it.IsBelow(new(x, y)) && it.Hollow == 0 || ramps.Contains(new(x, y)), w.Roads.IsRoad(new Int2(x, y)));
        // six of the cells of a ring are where a ramp or the street meets it
        Assert.Equal(it.Hollow > 0 ? 6 : 0, ramps.Count(c => w.Roads.NeighborCount(Grid.Index(c)) == 3));
        Assert.All(ramps, c => Assert.InRange(w.Roads.NeighborCount(Grid.Index(c)), 2, 3));
        // the streets just outside it are whole
        Assert.True(w.Roads.IsRoad(new Int2(it.Low.X - 1, it.Low.Y - 1)) || w.Roads.IsRoad(new Int2(60, it.Low.Y - 1)));
        Assert.Equal(across ? 1 : 0, w.Roads.Level(RoadNetwork.LinkId(Grid.Index(centre), (int)Dir4.E)) > 0 ? 1 : 0);
        var back = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal(w.Roads.Interchanges, back.Roads.Interchanges);
        Assert.Equal(w.Roads.Lanes, back.Roads.Lanes);
        // taking it away leaves the crossing, with its lights
        Assert.True(w.Bulldoze(it.Low, it.Low));
        Assert.Empty(w.Roads.Interchanges);
        Assert.True(w.Roads.HasLights(Grid.Index(centre)));
        for (var k = -12; k <= 12; k++)
        {
            Assert.Equal(lanes[Grid.Index(it.OnAbove(k))], w.Roads.Lanes[Grid.Index(it.OnAbove(k))]);
            Assert.Equal(lanes[Grid.Index(it.OnBelow(k))], w.Roads.Lanes[Grid.Index(it.OnBelow(k))]);
        }
    }

    [Fact]
    public void InTown_ItSaysWhatIsInItsWay()
    {
        var w = Town();
        Assert.Equal(Obstacle.NoLights, w.WhyNoInterchange(new(62, 40), Diamond));
        Assert.Equal(Obstacle.NoLights, w.WhyNoInterchange(new(62, 42), Diamond));
        // at the edge of town the road that would be lifted ends, the other one does not
        Assert.Equal(Obstacle.NoThrough, w.WhyNoInterchange(new(60, 20), Diamond));
        Assert.Equal(Obstacle.NoThrough, w.WhyNoInterchange(new(60, 25), Cloverleaf));
        Assert.Equal(Obstacle.None, w.WhyNoInterchange(new(60, 20), Trumpet, across: true));
        Assert.Equal(Obstacle.ThroughHighway, w.WhyNoInterchange(new(60, 40), Trumpet));
        // one way
        Assert.True(w.ToggleOneWay(new(60, 42)));
        Assert.Equal(Obstacle.OneWay, w.WhyNoInterchange(new(60, 40), Diamond));
        Assert.Equal(Obstacle.None, w.WhyNoInterchange(new(60, 40), Diamond, across: true));
        // a school in its way stays; so does another interchange
        Assert.True(w.PlaceInterchange(new(60, 40), Diamond, across: true));
        Assert.Equal(Obstacle.Interchange, w.WhyNoInterchange(new(65, 45), Cloverleaf));
        Assert.Equal([new Int2(60, 40)], w.Roads.Interchanges.Select(i => i.Centre));
        Assert.NotEqual(new Int2(60, 40), w.JunctionNear(new(61, 41), Diamond));
        Assert.Equal(new Int2(70, 40), w.JunctionNear(new(71, 41), Cloverleaf));
    }
}
