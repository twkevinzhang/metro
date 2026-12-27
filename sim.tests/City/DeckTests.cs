using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

/// <summary>Building elevated roads and the ramps to them.</summary>
public class DeckTests
{
    private const int Y = 40, West = 30, East = 60;
    private static Int2 At(int x, int y = Y) => new(x, y);
    private static int Up(int x, int y = Y) => RoadNetwork.Deck(Grid.Index(x, y));

    /// <summary>A street with money to spare, on dry land.</summary>
    private static SimWorld New()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(At(West), At(East), 4));
        return w;
    }

    private static SimWorld Stacked()
    {
        var w = New();
        Assert.True(w.PlaceDeck(At(40), At(50), 4));
        return w;
    }

    private static long Paid(SimWorld w, Action build)
    {
        var before = w.Budget.Money;
        build();
        return before - w.Budget.Money;
    }

    [Fact]
    public void ADeckGoesOverStreetsAndWater_ForFiveTimesTheMoney()
    {
        var w = New();
        Assert.Equal(11 * 5 * SimWorld.RoadCost(4), w.QuoteDeck(At(40), At(50), 4));
        Assert.Equal(11 * 5 * SimWorld.RoadCost(4), Paid(w, () => Assert.True(w.PlaceDeck(At(40), At(50), 4))));
        Assert.Equal(4, w.Roads.Lanes[Grid.Index(45, Y)]);
        Assert.Equal(4, w.Roads.Lanes[Up(45)]);
        // what is there already is not paid for again
        Assert.Equal(0, w.QuoteDeck(At(40), At(50), 4));
        var river = Enumerable.Range(0, Grid.Size).First(x => w.IsWater(At(x, 70)));
        Assert.Equal(5 * SimWorld.RoadCost(2), w.QuoteDeck(At(river, 70), At(river, 70), 2));
        Assert.True(w.PlaceDeck(At(river, 70), At(river, 70), 2));
    }

    [Fact]
    public void ADeckCrossesTheHighway_ButNotAnInterchange()
    {
        var w = New();
        const int x = SimWorld.HighwayX, entry = Grid.Size / 2;
        Assert.True(w.PlaceDeck(At(x - 3), At(x + 3), 2));
        Assert.True(w.PlaceInterchange(At(x, entry), InterchangeKind.Diamond));
        Assert.False(w.PlaceDeck(At(x - 3, entry + 3), At(x + 3, entry + 3), 2));
        // and none is built below a deck
        w = New();
        Assert.True(w.PlaceDeck(At(x - 3, entry + 3), At(x + 3, entry + 3), 2));
        Assert.False(w.CanPlaceInterchange(At(x, entry), InterchangeKind.Diamond));
    }

    [Fact]
    public void HomesMakeWay_PublicBuildingsDoNot_AndNothingIsBuiltBelow()
    {
        var w = New();
        w.PaintZone(At(40, 45), At(44, 45), ZoneType.Residential);
        var home = w.Build(At(41, 45)).Id;
        Assert.Equal(5 * 5 * SimWorld.RoadCost(2) + Specs.BulldozeCost, Paid(w, () => Assert.True(w.PlaceDeck(At(40, 45), At(44, 45), 2))));
        Assert.Null(w.Buildings[home]);
        Assert.Equal(ZoneType.None, w.Zones[Grid.Index(42, 45)]);
        w.PaintZone(At(40, 45), At(44, 45), ZoneType.Residential);
        Assert.Equal(ZoneType.None, w.Zones[Grid.Index(42, 45)]);
        Assert.False(w.CanBuildOn(At(42, 45)));
        Assert.False(w.CanZone(At(42, 45)));

        Assert.True(w.PlaceUtility(At(35, 41), BuildingKind.PowerPlant));
        Assert.False(w.PlaceDeck(At(33, 41), At(38, 41), 2));
        // a street below is fine
        Assert.True(w.PlaceRoad(At(42, 43), At(42, 47), 2));
    }

    [Fact]
    public void ARampTakesNoGroundBesideTheRoad_AndCarriesOnADeckThatEnds()
    {
        var w = Stacked();
        // where the deck goes on over the street, and up the middle of the street where it begins or ends
        foreach (var ramp in new Ramp[] { new(At(44), Dir4.E, true, true), new(At(50), Dir4.E, true, true), new(At(37), Dir4.E, false, true), new(At(40), Dir4.W, true, true) })
        {
            Assert.Equal(ramp, w.RampFor(ramp.Start, ramp.Way, ramp.Down));
            Assert.True(w.CanPlaceRamp(ramp));
            Assert.All(ramp.Cells, c => Assert.Equal(Y, c.Y));
        }
        // where the deck does not come near, and where there is none to come down from
        Assert.False(w.CanPlaceRamp(w.RampFor(At(31), Dir4.E, down: false)));
        Assert.False(w.CanPlaceRamp(w.RampFor(At(33), Dir4.E, down: true)));

        Assert.True(w.PlaceDeck(At(30, 100), At(35, 100), 6));
        Assert.True(w.PlaceRoad(At(40, 100), At(45, 100), 4));
        var straight = new Ramp(At(35, 100), Dir4.E, true, false, 6);
        Assert.Equal(straight, w.RampFor(At(35, 100), Dir4.E, down: true));
        Assert.True(w.PlaceRamp(straight));
        // and up from the street
        Assert.True(w.PlaceDeck(At(50, 100), At(55, 100), 4));
        Assert.True(w.PlaceRamp(w.RampFor(At(45, 100), Dir4.E, down: false)));
        Assert.Equal(w.ComponentOf(Up(30, 100)), w.ComponentOf(Up(55, 100)));
    }

    /// <summary>One that would end just past the end of the deck, or begin just before it, is moved to that end.</summary>
    [Fact]
    public void ARampNearTheEndOfADeck_IsBuiltAtThatEnd()
    {
        var w = Stacked();
        for (var x = 37; x <= 39; x++) Assert.Equal(At(37), w.RampFor(At(x), Dir4.E, down: false).Start);
        for (var x = 48; x <= 50; x++) Assert.Equal(At(50), w.RampFor(At(x), Dir4.E, down: true).Start);
        for (var x = 51; x <= 53; x++) Assert.Equal(At(53), w.RampFor(At(x), Dir4.W, down: false).Start);
        Assert.Equal(At(47), w.RampFor(At(47), Dir4.E, down: true).Start);
        Assert.Equal(At(40), w.RampFor(At(40), Dir4.E, down: false).Start);
    }

    /// <summary>Between two streets four cells apart there is one place for it; a drag from anywhere there finds it.</summary>
    [Fact]
    public void ARampFindsItsPlaceBetweenTwoStreets()
    {
        var w = New();
        foreach (var x in new[] { 34, 39, 44, 49 }) Assert.True(w.PlaceRoad(At(x, Y - 3), At(x, Y + 3), 2));
        Assert.True(w.PlaceDeck(At(West), At(East), 4));
        for (var x = 35; x <= 38; x++)
        {
            Assert.Equal(At(35), w.RampFor(At(x), Dir4.E, down: true).Start);
            Assert.Equal(At(38), w.RampFor(At(x), Dir4.W, down: false).Start);
            Assert.True(w.CanPlaceRamp(w.RampFor(At(x), Dir4.E, down: true)));
        }
        // from the crossing itself it is the street ahead
        Assert.Equal(At(40), w.RampFor(At(39), Dir4.E, down: true).Start);
        Assert.Equal(At(38), w.RampFor(At(39), Dir4.W, down: true).Start);
        // what it is moved to is what is built
        var ramp = w.RampFor(At(37), Dir4.E, down: true);
        Assert.Equal(ramp, w.RampFor(ramp.Start, ramp.Way, ramp.Down));

        // a bus stop keeps it off that street, and it does not go looking for another
        Assert.True(w.ToggleBusStop(At(41)));
        for (var x = 40; x <= 43; x++) Assert.Equal(Obstacle.BusStop, w.WhyNoRamp(w.RampFor(At(x), Dir4.E, down: true)));
    }

    /// <summary>The pointer anywhere on a street between two others: there it is, and turned it leads the other way.</summary>
    [Fact]
    public void ARampIsPutWhereThePointerIs_AndTurned()
    {
        var w = New();
        foreach (var x in new[] { 34, 39, 44 }) Assert.True(w.PlaceRoad(At(x, Y - 3), At(x, Y + 3), 2));
        Assert.True(w.PlaceDeck(At(West), At(East), 4));
        for (var x = 35; x <= 38; x++)
            foreach (var down in new[] { true, false })
            {
                Assert.Equal(new Ramp(At(35), Dir4.E, down, true), w.RampOver(At(x), turned: false, down));
                Assert.Equal(new Ramp(At(38), Dir4.W, down, true), w.RampOver(At(x), turned: true, down));
            }
        // the other way finds its place beside one that is there
        Assert.True(w.PlaceRamp(w.RampOver(At(36), false, true)!.Value));
        for (var x = 35; x <= 38; x++) Assert.True(w.CanPlaceRamp(w.RampOver(At(x), true, true)!.Value));
        Assert.Null(w.RampOver(At(36, Y + 2), false, true));

        // it follows the street, whichever way that runs
        Assert.True(w.PlaceRoad(At(70, 20), At(70, 40), 4));
        Assert.True(w.PlaceDeck(At(70, 20), At(70, 40), 4));
        Assert.Equal((Dir4.S, Dir4.N), (w.RampOver(At(70, 30), false, true)!.Value.Way, w.RampOver(At(70, 30), true, true)!.Value.Way));
    }

    /// <summary>At the end of a deck only one way leads off it, or on to it: it is that one, turned or not.</summary>
    [Theory]
    [InlineData(4), InlineData(6)]
    public void WhereOnlyOneWayFits_TheRampIsThatOne(byte lanes)
    {
        var w = New();
        Assert.True(w.PlaceDeck(At(40), At(50), lanes));
        foreach (var turned in new[] { false, true })
        {
            Assert.Equal(new Ramp(At(50), Dir4.E, true, true), w.RampOver(At(51), turned, down: true));
            Assert.Equal(new Ramp(At(53), Dir4.W, false, true), w.RampOver(At(51), turned, down: false));
        }
        // the one down beside it does not keep it off
        Assert.True(w.PlaceRamp(w.RampOver(At(51), false, true)!.Value));
        Assert.Equal(new Ramp(At(53), Dir4.W, false, true), w.RampOver(At(51), false, down: false));
        Assert.True(w.PlaceRamp(w.RampOver(At(51), false, false)!.Value));
    }

    /// <summary>A deck that ends just before a street, or over it, is carried on to the ramp beyond, and paid for with it.</summary>
    [Theory]
    [InlineData(38, 2)]
    [InlineData(39, 1)]
    [InlineData(40, 0)]
    public void ADeckThatEndsAtAStreet_IsCarriedOnToTheRamp(int end, int missing)
    {
        foreach (var down in new[] { true, false })
        {
            var w = New();
            foreach (var x in new[] { 39, 44 }) Assert.True(w.PlaceRoad(At(x, Y - 3), At(x, Y + 3), 2));
            Assert.True(w.PlaceDeck(At(West), At(end), 2));
            var ramp = w.RampOver(At(42), turned: !down, down)!.Value;
            Assert.Equal(down ? At(40) : At(43), ramp.Start);
            Assert.Equal(missing, w.MissingDeck(ramp).Count);
            var cost = 4 * 5 * SimWorld.RoadCost(2) + missing * 5 * SimWorld.RoadCost(2);
            Assert.Equal(cost, w.QuoteRamp(ramp));
            Assert.Equal(cost, Paid(w, () => Assert.True(w.PlaceRamp(ramp))));
            Assert.Equal((2, 2, 0), (w.Roads.Lanes[Up(39)], w.Roads.Lanes[Up(40)], w.Roads.Lanes[Up(41)]));
            Assert.True(w.Roads.InTheMiddle(w.Roads.Ramps[0]));
            Assert.Equal(w.ComponentOf(Up(West)), w.ComponentOf(Grid.Index(At(43))));
        }
    }

    [Fact]
    public void ADeckIsCarriedOnFourCells_AndNoFurther_NorWhereTheRampCannotBe()
    {
        var w = New();
        foreach (var x in new[] { 39, 44 }) Assert.True(w.PlaceRoad(At(x, Y - 3), At(x, Y + 3), 2));
        Assert.True(w.PlaceDeck(At(West), At(35), 2));
        Assert.Equal(Obstacle.NoDeck, w.WhyNoRamp(w.RampOver(At(41), false, true)!.Value));
        Assert.True(w.PlaceDeck(At(West), At(36), 2));
        Assert.Equal(4, w.MissingDeck(w.RampOver(At(41), false, true)!.Value).Count);
        Assert.True(w.PlaceDeck(At(West), At(38), 2));
        Assert.True(w.ToggleBusStop(At(41)));
        var ramp = w.RampOver(At(41), false, true)!.Value;
        Assert.Equal(Obstacle.BusStop, w.WhyNoRamp(ramp));
        Assert.False(w.PlaceRamp(ramp));
        Assert.Equal(0, w.Roads.Lanes[Up(39)]);
        Assert.True(w.ToggleBusStop(At(41)));
        // without the money for all of it nothing is built
        w.Budget.Money = 4 * 5 * SimWorld.RoadCost(2);
        Assert.False(w.PlaceRamp(ramp));
        Assert.Equal(0, w.Roads.Lanes[Up(39)]);
        // one of six lanes is carried on as wide as it is
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceDeck(At(West), At(38), 6));
        Assert.True(w.PlaceRamp(w.RampOver(At(41), false, true)!.Value));
        Assert.Equal((6, 6, 0), (w.Roads.Lanes[Up(39)], w.Roads.Lanes[Up(40)], w.Roads.Lanes[Up(41)]));
    }

    /// <summary>A street that ends short of an elevated road across it: the ramp starts on its last two cells and hangs over what lies between.</summary>
    [Theory]
    [InlineData(1), InlineData(2), InlineData(3), InlineData(5)]
    public void ARampFromWhereAStreetEnds_HangsOverOpenGround(int gap)
    {
        foreach (var down in new[] { false, true })
        {
            var w = New();
            Assert.True(w.PlaceRoad(At(61 + gap, Y - 6), At(61 + gap, Y + 6), 4));
            // homes in between and beside it
            w.PaintZone(At(61, Y), At(60 + gap, Y), ZoneType.Residential);
            var home = w.Build(At(61, Y)).Id;
            // only so much street that there is no place for it elsewhere
            Assert.True(w.PlaceRoad(At(57, Y - 3), At(57, Y + 3), 2));
            Assert.True(w.PlaceDeck(At(61 + gap), At(61 + gap), 4));
            var ramp = w.RampOver(At(59), turned: false, down)!.Value;
            Assert.Equal(Obstacle.None, w.WhyNoRamp(ramp));
            Assert.All(ramp.Upwards.Take(Ramp.OnStreet), c => Assert.True(w.Roads.IsRoad(c)));
            var cost = w.QuoteRamp(ramp);
            Assert.Contains(home, w.DisplacedByRamp(ramp));
            Assert.Equal(cost, Paid(w, () => Assert.True(w.PlaceRamp(ramp))));
            Assert.Null(w.Buildings[home]);
            Assert.Equal(w.ComponentOf(Up(61 + gap)), w.ComponentOf(Grid.Index(At(West))));
            // the street across stays as it was, and nothing is built or zoned below
            Assert.False(w.Roads.IsIntersection(Grid.Index(At(61 + gap))));
            foreach (var c in ramp.Cells.Where(c => !w.Roads.IsRoad(c)))
            {
                Assert.False(w.CanZone(c));
                w.PaintZone(c, c, ZoneType.Residential);
                Assert.Equal(ZoneType.None, w.Zones[Grid.Index(c)]);
            }
            var again = SimWorld.Restore(SaveGame.Capture(w));
            Assert.Equal(ramp, Assert.Single(again.Roads.Ramps));
            var hung = ramp.Cells.First(c => !w.Roads.IsRoad(c));
            Assert.True(w.Bulldoze(hung, hung));
            Assert.Empty(w.Roads.Ramps);
            Assert.Equal(Obstacle.None, w.Roads.IsCovered(Grid.Index(hung)) ? Obstacle.None : w.WhyNoZone(hung));
        }
    }

    [Fact]
    public void ARampThatHangs_KeepsClearOfTheRest()
    {
        SimWorld Gap()
        {
            var w = New();
            Assert.True(w.PlaceRoad(At(62, Y - 6), At(62, Y + 6), 4));
            Assert.True(w.PlaceDeck(At(62), At(62), 4));
            return w;
        }
        // three cells between two streets are too few, and it says so
        var w = Gap();
        Assert.True(w.PlaceRoad(At(58, Y - 3), At(58, Y + 3), 2));
        Assert.Equal(Obstacle.Junction, w.WhyNoRamp(w.RampOver(At(60), false, false)!.Value));
        // a long street: it stays on that, and the deck comes to meet it
        w = Gap();
        var ramp = w.RampOver(At(59), false, false)!.Value;
        Assert.Equal((At(57), 2), (ramp.Start, w.MissingDeck(ramp).Count));
        // a public building between is not torn down
        w = New();
        Assert.True(w.PlaceRoad(At(63, Y - 6), At(63, Y + 6), 4));
        Assert.True(w.PlaceDeck(At(63), At(63), 4));
        Assert.True(w.PlaceUtility(At(61), BuildingKind.Clinic));
        Assert.Equal(Obstacle.Building, w.WhyNoRamp(w.RampOver(At(59), false, false)!.Value));
    }

    [Fact]
    public void ItSaysWhatKeepsARampOff()
    {
        var w = Stacked();
        Obstacle Why(int x, Dir4 way = Dir4.E, bool down = true) => w.WhyNoRamp(w.RampFor(At(x), way, down));
        Assert.Equal(Obstacle.None, Why(43));
        Assert.Equal(Obstacle.NoDeck, Why(33));
        Assert.True(w.PlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));
        Assert.Equal(Obstacle.Ramp, Why(43));

        w = Stacked();
        Assert.True(w.ToggleOneWay(At(45)));
        Assert.Equal(Obstacle.None, Why(43));
        Assert.Equal(Obstacle.OneWay, Why(46, Dir4.W));

        w = New();
        Assert.True(w.PlaceDeck(At(40), At(50), 6));
        Assert.Equal(Obstacle.None, Why(43));

        // three cells between two streets
        w = New();
        foreach (var x in new[] { 40, 44 }) Assert.True(w.PlaceRoad(At(x, Y - 3), At(x, Y + 3), 2));
        Assert.True(w.PlaceDeck(At(36), At(48), 4));
        Assert.Equal(Obstacle.Junction, Why(42));
    }

    [Fact]
    public void ItSaysWhatKeepsADeckOff()
    {
        var w = Stacked();
        Assert.Equal(Obstacle.None, w.WhyNoDeck(At(35), At(39), 4));
        Assert.True(w.PlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));
        Assert.Equal(Obstacle.None, w.WhyNoDeck(At(40), At(50), 6));
        Assert.Equal(Obstacle.Ramp, w.WhyNoDeck(At(45, 35), At(45, 45), 2));
        Assert.True(w.PlaceUtility(At(35, 41), BuildingKind.PowerPlant));
        Assert.Equal(Obstacle.Building, w.WhyNoDeck(At(33, 41), At(38, 41), 2));
        Assert.Equal(Obstacle.Building, w.WhyNoRoad(At(33, 41), At(38, 41), 2));
        Assert.Equal(Obstacle.Ramp, w.WhyNoRoad(At(45, 35), At(45, 45), 2));
        Assert.Equal(Obstacle.None, w.WhyNoRoad(At(West), At(East), 6));
    }

    [Fact]
    public void ItSaysWhatKeepsTheOthersOff()
    {
        var w = Stacked();
        Assert.True(w.PlaceRoad(At(35, Y - 3), At(35, Y + 3), 2));
        Assert.True(w.PlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));
        Assert.Equal(Obstacle.None, w.WhyNoBusStop(At(33)));
        Assert.Equal(Obstacle.Junction, w.WhyNoBusStop(At(35)));
        Assert.Equal(Obstacle.Ramp, w.WhyNoBusStop(At(44)));
        Assert.Equal(Obstacle.NoRoad, w.WhyNoBusStop(At(33, Y + 2)));
        Assert.Equal(Obstacle.None, w.WhyNoOneWay(At(32)));
        Assert.Equal(Obstacle.Junction, w.WhyNoOneWay(At(35)));
        Assert.Equal(Obstacle.None, w.WhyNoOneWay(At(44)));
        Assert.True(w.PlaceRamp(w.RampFor(At(46), Dir4.W, down: true)));
        Assert.Equal(Obstacle.AgainstRamp, w.WhyNoOneWay(At(44)));
        Assert.Equal(Obstacle.None, w.WhyNoLot(At(33, Y + 1), BuildingKind.Clinic));
        Assert.Equal(Obstacle.Road, w.WhyNoLot(At(33), BuildingKind.Clinic));
        Assert.Equal(Obstacle.NoStreet, w.WhyNoLot(At(33, Y + 20), BuildingKind.Clinic));

        w = SimWorld.CreateNew(5);
        var crossing = At(SimWorld.HighwayX, Grid.Size / 2);
        Assert.Equal(Obstacle.None, w.WhyNoInterchange(crossing, InterchangeKind.Diamond));
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceDeck(crossing + new Int2(-3, 3), crossing + new Int2(3, 3), 2));
        Assert.Equal(Obstacle.Deck, w.WhyNoInterchange(crossing, InterchangeKind.Diamond));
    }

    [Fact]
    public void ARampNeedsAPlainStretchOfRoad_AndItsMoney()
    {
        var w = Stacked();
        var ramp = w.RampFor(At(43), Dir4.E, down: true);
        Assert.Equal(4 * 5 * SimWorld.RoadCost(2), w.QuoteRamp(ramp));
        // a street from the side, on either level
        Assert.True(w.PlaceRoad(At(45, 41), At(45, 44), 2));
        Assert.False(w.PlaceRamp(ramp));
        Assert.True(w.Bulldoze(At(45, 41), At(45, 44)));
        Assert.True(w.PlaceDeck(At(45, 41), At(45, 44), 2));
        Assert.False(w.PlaceRamp(ramp));
        Assert.True(w.Bulldoze(At(45, 41), At(45, 44)));
        // a bus stop
        Assert.True(w.ToggleBusStop(At(45)));
        Assert.False(w.PlaceRamp(ramp));
        Assert.True(w.ToggleBusStop(At(45)));
        w.Budget.Money = 100;
        Assert.False(w.PlaceRamp(ramp));
        w.Budget.Money = 100_000;
        Assert.Equal(4 * 5 * SimWorld.RoadCost(2), Paid(w, () => Assert.True(w.PlaceRamp(ramp))));
        // none twice nor into another of the same way; the other way has its own half of the road
        Assert.False(w.PlaceRamp(ramp));
        Assert.False(w.CanPlaceRamp(w.RampFor(At(41), Dir4.E, down: true)));
        Assert.True(w.PlaceRamp(w.RampFor(At(46), Dir4.W, down: true)));
    }

    [Fact]
    public void AStreetOneWay_HasRampsThatWayOnly_AndADeckOfSixLanesHasThem()
    {
        var w = New();
        Assert.True(w.PlaceDeck(At(40), At(50), 6));
        Assert.True(w.CanPlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));
        Assert.True(w.CanPlaceRamp(w.RampFor(At(50), Dir4.E, down: true)));
        w = Stacked();
        Assert.True(w.ToggleOneWay(At(45)));
        Assert.True(w.CanPlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));
        Assert.False(w.CanPlaceRamp(w.RampFor(At(46), Dir4.W, down: true)));
    }

    /// <summary>The road beside a ramp may be widened, and so may the deck, but nothing crosses it.</summary>
    [Fact]
    public void WhatIsBuiltAlongARamp_AndWhatIsNot()
    {
        var w = Stacked();
        Assert.True(w.PlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));
        Assert.False(w.PlaceRoad(At(45, 35), At(45, 45), 2));
        Assert.False(w.PlaceDeck(At(45, 35), At(45, 45), 2));
        Assert.True(w.PlaceDeck(At(40), At(50), 6));
        Assert.True(w.PlaceDeck(At(40), At(50), 2));
        Assert.True(w.PlaceRoad(At(30), At(60), 2));
        Assert.True(w.PlaceRoad(At(30), At(60), 6));
        for (var x = 43; x <= 46; x++) Assert.False(w.ToggleBusStop(At(x)));
        Assert.Single(w.Roads.Ramps);

        // one up the middle: the deck goes on over it as a whole or not at all
        w = Stacked();
        Assert.True(w.PlaceRamp(w.RampFor(At(50), Dir4.E, down: true)));
        Assert.True(w.Roads.InTheMiddle(w.Roads.Ramps[0]));
        Assert.False(w.PlaceDeck(At(51), At(52), 4));
        Assert.True(w.PlaceDeck(At(51), At(58), 4));
        Assert.False(w.Roads.InTheMiddle(w.Roads.Ramps[0]));
    }

    [Fact]
    public void HomesBesideARamp_KeepTheirWayOutAndTheirPower()
    {
        var w = New();
        Assert.True(w.PlaceUtility(At(31, 41), BuildingKind.PowerPlant));
        w.PaintZone(At(44, 41), At(44, 41), ZoneType.Residential);
        var home = w.Build(At(44, 41));
        Assert.True(w.PlaceDeck(At(40), At(50), 4));
        Assert.True(w.PlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));
        Assert.Equal(Grid.Index(44, Y), home.AccessCell);
        Assert.True(home.Powered);
    }

    [Fact]
    public void ARampJoinsNoHighway()
    {
        var w = New();
        const int x = SimWorld.HighwayX;
        Assert.True(w.PlaceDeck(At(x, 30), At(x, 36), 4));
        Assert.False(w.CanPlaceRamp(w.RampFor(At(x, 34), Dir4.S, down: true)));
    }

    [Fact]
    public void AnInterchangeIsNotBuiltOnTheRoadARampComesDownTo()
    {
        var w = New();
        const int x = SimWorld.HighwayX, y = Grid.Size / 2;
        var edge = w.InterchangeFor(At(x, y), InterchangeKind.Diamond).High.X;
        Assert.True(w.PlaceRoad(At(x + 1, y), At(edge + 8, y), 4));
        Assert.True(w.PlaceDeck(At(edge + 1, y), At(edge + 8, y), 4));
        Assert.True(w.CanPlaceInterchange(At(x, y), InterchangeKind.Diamond));
        // straight down to the last cell of the interchange, its own cells beyond it
        w.Bulldoze(At(edge + 1, y), At(edge + 4, y));
        w.Bulldoze(At(edge + 1, y), At(edge + 4, y));
        Assert.True(w.PlaceRamp(w.RampFor(At(edge + 5, y), Dir4.W, down: true)));
        Assert.Equal(At(edge, y), w.Roads.Ramps[0].End);
        Assert.False(w.CanPlaceInterchange(At(x, y), InterchangeKind.Diamond));
    }

    [Fact]
    public void TheBulldozerTakesTheTopLevelFirst()
    {
        var w = Stacked();
        Assert.True(w.PlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));
        Assert.Equal(Specs.BulldozeCost, Paid(w, () => w.Bulldoze(At(41), At(41))));
        Assert.Equal(0, w.Roads.Lanes[Up(41)]);
        Assert.Equal(4, w.Roads.Lanes[Grid.Index(41, Y)]);
        w.Bulldoze(At(41), At(41));
        Assert.Equal(0, w.Roads.Lanes[Grid.Index(41, Y)]);
        // a ramp goes as a whole, wherever it is hit, and leaves both roads
        Assert.Equal(Specs.BulldozeCost, Paid(w, () => w.Bulldoze(At(44), At(45))));
        Assert.Empty(w.Roads.Ramps);
        Assert.Equal(4, w.Roads.Lanes[Up(44)]);
        w.Bulldoze(At(44), At(44));
        Assert.Equal(0, w.Roads.Lanes[Up(44)]);
        Assert.Equal(4, w.Roads.Lanes[Grid.Index(44, Y)]);

        // likewise one up the middle
        w = Stacked();
        Assert.True(w.PlaceRamp(w.RampFor(At(50), Dir4.E, down: true)));
        Assert.Equal(Specs.BulldozeCost, Paid(w, () => w.Bulldoze(At(52), At(52))));
        Assert.Empty(w.Roads.Ramps);
        Assert.Equal(4, w.Roads.Lanes[Grid.Index(52, Y)]);
    }

    [Fact]
    public void ItCostsThreeTimesTheUpkeep()
    {
        static long Spent(SimWorld w)
        {
            w.Clock.Tick = 72000 - 1;
            w.Step();
            return w.Budget.LastExpense;
        }
        var w = Stacked();
        w.PlaceRamp(w.RampFor(At(43), Dir4.E, down: true));
        Assert.Equal(Spent(New()) + 3 * Specs.RoadUpkeepPer2Lanes * (11 * 2 + 4) * FinanceSpecs.Inflation(1), Spent(w), 1.0);
    }

    [Fact]
    public void PowerAndWaterCrossOnADeck()
    {
        var w = New();
        Assert.True(w.PlaceDeck(At(30, 100), At(35, 100), 4));
        Assert.True(w.PlaceRoad(At(40, 100), At(45, 100), 4));
        Assert.True(w.PlaceRoad(At(20, 100), At(25, 100), 4));
        Assert.True(w.PlaceRamp(w.RampFor(At(25, 100), Dir4.E, down: false)));
        Assert.True(w.PlaceRamp(w.RampFor(At(35, 100), Dir4.E, down: true)));
        Assert.True(w.PlaceUtility(At(21, 101), BuildingKind.PowerPlant));
        Assert.True(w.PowerReaches(Grid.Index(44, 100)));
    }

    [Fact]
    public void ASaveBringsItBack_AndOlderSavesHaveNone()
    {
        var w = Stacked();
        Assert.True(w.PlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));
        Assert.True(w.PlaceRamp(w.RampFor(At(40), Dir4.W, down: true)));
        var data = SaveGame.Capture(w);
        Assert.Equal(Grid.CellCount, data.Lanes.Length);
        var back = SimWorld.Restore(data);
        Assert.Equal(w.Roads.Ramps, back.Roads.Ramps);
        Assert.Equal(w.Roads.Lanes, back.Roads.Lanes);
        Assert.Equal(w.Roads.OneWay, back.Roads.OneWay);
        for (var link = 0; link < RoadNetwork.LinkCount; link++) Assert.Equal(w.Roads.LinkTo(link), back.Roads.LinkTo(link));

        var old = SaveGame.Capture(New());
        (old.Decks, old.Ramps) = (null, null);
        Assert.False(SimWorld.Restore(old).Roads.IsCovered(Grid.Index(45, Y)));
    }

    /// <summary>Ramps used to stand on ground of their own beside the road.</summary>
    [Fact]
    public void ASaveWithRampsOfTheOldKind_LosesThem_AndGetsTheMoneyBack()
    {
        var data = SaveGame.Capture(Stacked());
        data.Ramps = [[Grid.Index(45, Y), (int)Dir4.E, 1, 1, 2], [Grid.Index(37, Y), (int)Dir4.E, 0, 1, 2]];
        var back = SimWorld.Restore(data);
        Assert.Empty(back.Roads.Ramps);
        Assert.Equal(data.Money + 2 * 4 * 5 * SimWorld.RoadCost(2), back.Budget.Money);
    }

    /// <summary>The ways people went are drawn at the height of the roads, those included that lead past the foot of a ramp.</summary>
    [Theory]
    [InlineData(Dir4.E), InlineData(Dir4.S), InlineData(Dir4.W), InlineData(Dir4.N)]
    public void EveryRoadHasAHeight_WhicheverWayARampIsDriven(Dir4 way)
    {
        foreach (var down in new[] { false, true })
        {
            var w = SimWorld.CreateNew(5);
            w.Budget.Money = 1_000_000;
            Int2 middle = At(45), step = Dirs.Offsets[(int)way], along = new(Math.Abs(step.X), Math.Abs(step.Y));
            Int2 a = new(middle.X - along.X * 9, middle.Y - along.Y * 9), b = new(middle.X + along.X * 9, middle.Y + along.Y * 9);
            Assert.True(w.PlaceRoad(a, b, 4));
            Assert.True(w.PlaceDeck(a, b, 4));
            var ramp = new Ramp(middle, way, down, true);
            Assert.True(w.PlaceRamp(ramp), $"{w.WhyNoRamp(ramp)}");
            float up = w.Roads.HeightOf(down ? ramp.From : ramp.To), ground = w.Roads.HeightOf(down ? ramp.To : ramp.From);
            Assert.True(up > ground + 3, $"{up} over {ground}");
        }
    }
}
