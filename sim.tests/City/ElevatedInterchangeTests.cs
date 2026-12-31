using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

/// <summary>Interchanges between an elevated road and one on the ground, the highway above all.</summary>
public class ElevatedInterchangeTests
{
    private const int X = SimWorld.HighwayX, Y = 40;
    private const InterchangeKind Trumpet = InterchangeKind.Trumpet, Cloverleaf = InterchangeKind.Cloverleaf;
    private static readonly Int2 Cross = new(X, Y);
    private static int Up(int x, int y = Y) => RoadNetwork.Deck(Grid.Index(x, y));

    /// <summary>An elevated road from the east that ends over the highway, or so many cells beyond it.</summary>
    private static SimWorld New(int beyond = 0, byte lanes = 4)
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceDeck(new(X - beyond, Y), new(X + 25, Y), lanes));
        return w;
    }

    private static SimWorld Built(InterchangeKind kind, bool across = false)
    {
        var w = New(kind == Trumpet ? 0 : 1);
        Assert.Equal(Obstacle.None, w.WhyNoInterchange(Cross, kind, across));
        Assert.True(w.PlaceInterchange(Cross, kind, across));
        return w;
    }

    [Fact]
    public void WhereTheDeckEnds_ATrumpet_AndWhereItPasses_ACloverleaf()
    {
        var w = New();
        Assert.Contains(Cross, w.InterchangeSites(Trumpet));
        Assert.Equal(new Interchange(Cross, Trumpet, Aloft: Aloft.Short), w.InterchangeFor(Cross, Trumpet));
        w = New(1);
        Assert.DoesNotContain(Cross, w.InterchangeSites(Trumpet));
        Assert.Equal(Obstacle.BothThrough, w.WhyNoInterchange(Cross, Trumpet));
        Assert.Contains(Cross, w.InterchangeSites(Cloverleaf));
        Assert.Equal(new Interchange(Cross, Cloverleaf, Aloft: Aloft.Short), w.InterchangeFor(Cross, Cloverleaf));
        Assert.Equal(new Interchange(Cross, Cloverleaf, Across: true, Aloft: Aloft.Long), w.InterchangeFor(Cross, Cloverleaf, true));
        foreach (var kind in new[] { InterchangeKind.Diamond, InterchangeKind.Roundabout }) Assert.Equal(Obstacle.WrongKind, w.WhyNoInterchange(Cross, kind));
        Assert.Equal(Cross, w.JunctionNear(new(X + 2, Y + 5), Cloverleaf));
    }

    [Fact]
    public void TheDeckIsCarriedOnToTheRamps_AndPaidFor_AndGoesWithThem()
    {
        var w = New(1);
        var before = w.Roads.Lanes.ToArray();
        var money = w.Budget.Money;
        var price = Specs.InterchangeCost(Cloverleaf, Aloft.Short) + 3 * SimWorld.RoadCost(4) * SimWorld.DeckCostFactor;
        Assert.Equal(price, w.QuoteInterchange(Cross, Cloverleaf));
        Assert.True(w.PlaceInterchange(Cross, Cloverleaf));
        Assert.Equal(money - price, w.Budget.Money);
        for (var x = X - 4; x <= X + 4; x++) Assert.Equal(4, w.Roads.Lanes[Up(x)]);
        Assert.Equal(w.ComponentOf(Grid.Index(X, 100)), w.ComponentOf(Up(X + 20)));
        // any cell of it takes all of it, and nothing else
        Assert.True(w.Bulldoze(new(X + 1, Y), new(X + 1, Y)));
        Assert.Empty(w.Roads.Interchanges);
        Assert.Equal(before, w.Roads.Lanes);
        Assert.NotEqual(w.ComponentOf(Grid.Index(X, 100)), w.ComponentOf(Up(X + 20)));
    }

    [Theory]
    [InlineData(Trumpet, false)]
    [InlineData(Cloverleaf, false)]
    [InlineData(Cloverleaf, true)]
    public void ASaveBringsItBack(InterchangeKind kind, bool across)
    {
        var w = kind == Trumpet || !across ? Built(kind) : null;
        if (w is null)
        {
            w = New(9);
            Assert.Equal(Obstacle.None, w.WhyNoInterchange(Cross, kind, true));
            Assert.True(w.PlaceInterchange(Cross, kind, true));
        }
        var back = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal(w.Roads.Interchanges, back.Roads.Interchanges);
        Assert.Equal(w.Roads.Lanes, back.Roads.Lanes);
        Assert.Equal(w.Roads.OneWay, back.Roads.OneWay);
        Assert.Equal(w.Roads.Highway, back.Roads.Highway);
        for (var link = 0; link < 4 * RoadNetwork.NodeCount; link++) Assert.Equal(w.Roads.LinkTo(link), back.Roads.LinkTo(link));
    }

    /// <summary>With the deck along the longer side it has to be there already, a cell beyond the ramps too.</summary>
    [Fact]
    public void AlongTheDeck_ItHasToBeLongEnough()
    {
        foreach (var beyond in new[] { 1, 8 }) Assert.Equal(Obstacle.NoThrough, New(beyond).WhyNoInterchange(Cross, Cloverleaf, true));
        var w = New(9);
        Assert.Equal(Obstacle.None, w.WhyNoInterchange(Cross, Cloverleaf, true));
        Assert.True(w.PlaceDeck(new(X, 6), new(X + 20, 6), 4));
        Assert.Equal(Obstacle.Edge, w.WhyNoInterchange(new(X, 6), Trumpet));
    }

    /// <summary>West of the highway there is just room for it: the last cell of the map is for highways only, so the deck ends at the ramps.</summary>
    [Fact]
    public void AtTheEdgeOfTheMap_TheDeckEndsAtTheRamps_AndAllWaysAreOpen()
    {
        var w = New(9);
        Assert.False(w.PlaceDeck(new(X - 10, Y), new(X - 9, Y), 4));
        Assert.True(w.PlaceInterchange(Cross, Cloverleaf, true));
        Assert.True(w.PlaceRoad(new(X + 30, Y), new(X + 40, Y), 4));
        Assert.True(w.PlaceRamp(w.RampFor(new(X + 25, Y), Dir4.E, true)));
        var street = Doors.Street(Grid.Index(X + 35, Y));
        foreach (var gate in w.Gates)
        {
            Assert.True(float.IsFinite(w.Traffic.Paths.Seconds(Doors.Street(gate), street)));
            Assert.True(float.IsFinite(w.Traffic.Paths.Seconds(street, Doors.Street(gate))));
        }
        // in town it still has to go on
        w = SimWorld.CreateNew(5);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(new(50, 20), new(50, 60), 4));
        Assert.True(w.PlaceDeck(new(41, Y), new(70, Y), 4));
        Assert.Equal(Obstacle.NoThrough, w.WhyNoInterchange(new(50, Y), Cloverleaf, true));
    }

    [Fact]
    public void StreetsAndHomesGiveWay_ButNotTheWayToTheHighway()
    {
        var w = New(1);
        Assert.True(w.PlaceRoad(new(X + 3, Y - 6), new(X + 3, Y + 6), 2));
        // it passes below the deck: 13 cells
        Assert.Equal(Specs.InterchangeCost(Cloverleaf, Aloft.Short) + 13 * Specs.BulldozeCost + 3 * SimWorld.RoadCost(4) * SimWorld.DeckCostFactor, w.QuoteInterchange(Cross, Cloverleaf));
        Assert.True(w.PlaceInterchange(Cross, Cloverleaf));
        Assert.False(w.Roads.IsRoad(new Int2(X + 3, Y + 3)));

        w = New(1);
        Assert.True(w.PlaceRoad(new(X + 1, Y + 6), new(X + 8, Y + 6), 2));
        Assert.Equal(Obstacle.StreetToHighway, w.WhyNoInterchange(Cross, Cloverleaf));

        w = New(1);
        Assert.True(w.PlaceRoad(new(X + 2, Y), new(X + 8, Y), 2));
        Assert.Equal(Obstacle.UnderDeck, w.WhyNoInterchange(Cross, Cloverleaf));
    }

    [Fact]
    public void WhereTheStreetBelowMeetsTheHighway_ItIsWhatHasToGo()
    {
        var w = New(6);
        Assert.True(w.PlaceRoad(new(X + 1, Y), new(X + 25, Y), 4));
        foreach (var kind in new[] { Trumpet, Cloverleaf }) Assert.Equal(Obstacle.UnderDeck, w.WhyNoInterchange(Cross, kind));
        w.Bulldoze(new(X - 6, Y), new(X + 25, Y));
        w.Bulldoze(new(X + 1, Y), new(X + 25, Y));
        Assert.True(w.PlaceDeck(new(X, Y), new(X + 25, Y), 4));
        Assert.Equal(Obstacle.None, w.WhyNoInterchange(Cross, Trumpet));
    }

    [Fact]
    public void WhatKeepsItAway_IsSaid()
    {
        var w = New(1);
        Assert.True(w.PlaceDeck(new(X + 3, Y + 4), new(X + 9, Y + 4), 2));
        Assert.Equal(Obstacle.Deck, w.WhyNoInterchange(Cross, Cloverleaf));

        w = New(1);
        Assert.True(w.ToggleOneWay(new(X + 5, Y), raised: true));
        Assert.Equal(Obstacle.OneWay, w.WhyNoInterchange(Cross, Cloverleaf));

        w = Built(Cloverleaf);
        Assert.True(w.PlaceDeck(new(X, Y + 16), new(X + 20, Y + 16), 4));
        Assert.Equal(Obstacle.Interchange, w.WhyNoInterchange(new(X, Y + 16), Trumpet));
        Assert.True(w.PlaceDeck(new(X, Y + 28), new(X + 20, Y + 28), 4));
        Assert.True(w.PlaceInterchange(new(X, Y + 28), Trumpet));
    }

    /// <summary>Once it stands its roads may only be widened.</summary>
    [Fact]
    public void InsideIt_TheRoadsAreOnlyWidened()
    {
        var w = Built(Cloverleaf);
        Assert.True(w.PlaceDeck(new(X - 4, Y), new(X + 10, Y), 6));
        Assert.Equal(6, w.Roads.Lanes[Up(X + 1)]);
        Assert.Single(w.Roads.Interchanges);
        Assert.Equal(Obstacle.Interchange, w.WhyNoOneWay(new(X + 1, Y), true));
        Assert.Equal(Obstacle.Interchange, w.WhyNoOneWay(new(X + 1, Y), new(X + 9, Y), true));
        Assert.Equal(Obstacle.Interchange, w.WhyNoDeck(new(X + 2, Y - 3), new(X + 2, Y - 3), 2));
        Assert.Equal(Obstacle.Interchange, w.WhyNoRoad(new(X + 1, Y), new(X + 8, Y), 2));
        Assert.False(w.CanBuildOn(new(X + 3, Y + 3)));
        // a turned stretch outside it ends where it begins
        Assert.True(w.ToggleOneWay(new(X + 9, Y), raised: true));
        for (var x = X - 4; x <= X + 4; x++) Assert.Equal(-1, w.Roads.OneWay[Up(x)]);
    }

    /// <summary>Two streets in town: the one above may be the longer side as well, and nobody stops buses inside.</summary>
    [Fact]
    public void InTown_ItLeadsDownToAStreet()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(new(50, 20), new(50, 60), 4));
        Assert.True(w.PlaceDeck(new(30, Y), new(70, Y), 4));
        foreach (var across in new[] { false, true })
        {
            Assert.True(w.PlaceInterchange(new(50, Y), Cloverleaf, across));
            Assert.Equal(w.ComponentOf(Grid.Index(50, 20)), w.ComponentOf(Up(30)));
            Assert.Equal(Obstacle.Interchange, w.WhyNoBusStop(new(50, Y + 1)));
            Assert.True(w.Bulldoze(new(50, Y), new(50, Y)));
        }
        // the street that ends below the deck
        Assert.True(w.Bulldoze(new(50, 20), new(50, Y - 1)));
        Assert.Equal(new Interchange(new(50, Y), Trumpet, Across: true, Aloft: Aloft.Long, Turned: w.InterchangeFor(new(50, Y), Trumpet).Turned), w.InterchangeFor(new(50, Y), Trumpet));
        Assert.True(w.PlaceInterchange(new(50, Y), Trumpet));
        Assert.Equal(w.ComponentOf(Grid.Index(50, 60)), w.ComponentOf(Up(30)));
    }

    [Fact]
    public void PowerCrossesOnTheRamps()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(new(50, 20), new(50, 60), 4));
        Assert.True(w.PlaceDeck(new(30, Y), new(70, Y), 4));
        // down to a street of its own at the far end
        Assert.True(w.PlaceRoad(new(75, Y), new(85, Y), 4));
        Assert.True(w.PlaceRamp(w.RampFor(new(70, Y), Dir4.E, true)));
        Assert.True(w.PlaceUtility(new(51, 22), BuildingKind.PowerPlant));
        Assert.False(w.PowerReaches(Grid.Index(80, Y)));
        Assert.True(w.PlaceInterchange(new(50, Y), Cloverleaf));
        Assert.True(w.PowerReaches(Grid.Index(80, Y)));
    }

    [Fact]
    public void ItsUpkeepIsPaidOnce()
    {
        long Spent(SimWorld w)
        {
            w.Clock.Tick = 72000 - 1;
            w.Step();
            return w.Budget.LastExpense;
        }
        var plain = New(4);
        var with = New(4);
        Assert.True(with.PlaceInterchange(Cross, Cloverleaf));
        Assert.Equal(Spent(plain) + Specs.InterchangeUpkeep(Cloverleaf, Aloft.Short) * FinanceSpecs.Inflation(1), Spent(with), 1.0);
    }
}
