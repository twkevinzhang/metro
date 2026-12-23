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
        Assert.False(w.PlaceRoad(new(X + 3, Y + 3), new(X + 6, Y + 3), 2), "onto a ramp");
        Assert.False(w.PlaceRoad(new(X + 3, Y - 6), new(X + 3, Y + 6), 2), "beside a ramp");
        Assert.True(w.PlaceRoad(new(X + 4, Y - 6), new(X + 4, Y + 6), 2));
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
        Assert.Equal(Spent(plain) + Specs.InterchangeUpkeep(Diamond), Spent(Built()));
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
        Assert.Equal(Entry, w.HighwayJunctionNear(new(X + 2, Y - 5), Diamond));
        Assert.Null(w.HighwayJunctionNear(new(X + 2, Y - 9), Diamond));
        Assert.True(w.PlaceInterchange(Entry, Diamond));
        Assert.Null(w.HighwayJunctionNear(Entry, Diamond));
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
        // beside the outer ramp on the far side, above the street
        Assert.False(w.PlaceRoad(new(it.Low.X - 3, Y - 4), new(it.Low.X - 1, Y - 4), 2));
        // the street of a cloverleaf may go on beyond; that of a trumpet has run into a ramp
        Assert.Equal(kind == Cloverleaf, w.PlaceRoad(new(it.Low.X - 3, Y), new(it.Low.X - 1, Y), 4));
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
        Assert.Null(w.HighwayJunctionNear(new(X - 5, Y - 10), Diamond));
        Assert.Equal(Entry, w.HighwayJunctionNear(new(X - 5, Y - 10), Trumpet));
        Assert.Null(w.HighwayJunctionNear(new(X + 5, Y - 10), Trumpet));
        Assert.Equal(Entry, w.HighwayJunctionNear(new(X + 5, Y - 9), Cloverleaf));
        Assert.Null(w.HighwayJunctionNear(new(X + 5, Y - 10), Cloverleaf));
    }

    [Fact]
    public void AwayFromTheLightsOnTheHighway_ItSaysSo()
    {
        var w = New();
        Assert.True(w.PlaceRoad(new(X + 20, Y - 6), new(X + 20, Y + 6), 4));
        // a crossing of two streets, however much room there is around it
        Assert.Equal(Obstacle.NotOnHighway, w.WhyNoInterchange(new(X + 20, Y), Cloverleaf));
        Assert.Equal(Obstacle.NotOnHighway, w.WhyNoInterchange(new(X, Y + 3), Cloverleaf));
        Assert.True(w.PlaceInterchange(Entry, Cloverleaf));
        Assert.Equal(Obstacle.Interchange, w.WhyNoInterchange(Entry, Diamond));
        Assert.Equal(Obstacle.Interchange, w.WhyNoInterchange(new(X + 5, Y - 9), Diamond));
    }

    [Fact]
    public void ACloverleafFromAnOlderSave_IsAsShortAsANewOne()
    {
        var w = Built(Cloverleaf);
        var old = SaveGame.Capture(w);
        // it was a cell longer at both ends: its ramps left the highway at 10 and its loops came back to it at 8
        old.InterchangeKinds = [.. old.InterchangeKinds!.Select(k => k[..4])];
        foreach (var (dx, dy) in new[] { (-2, -10), (5, 10), (-2, -8), (3, 8) })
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
}
