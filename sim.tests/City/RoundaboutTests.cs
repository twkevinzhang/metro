using OpenCity.Sim;
using static OpenCity.Sim.RoundaboutSize;

namespace OpenCity.Sim.Tests.City;

/// <summary>Roundabouts in place of the lights where two streets cross.</summary>
public class RoundaboutTests
{
    private const int X = 60, Y = 40;
    private static readonly Int2 Centre = new(X, Y);
    private static Int2 At(int dx, int dy) => new(X + dx, Y + dy);

    private static SimWorld Crossing(byte across = 2, byte down = 2, int north = 8)
    {
        var w = SimWorld.CreateNew(5);
        Array.Clear(w.Water);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(At(-8, 0), At(8, 0), across));
        if (north > 0) Assert.True(w.PlaceRoad(At(0, -north), At(0, -1), down));
        Assert.True(w.PlaceRoad(At(0, 1), At(0, 8), down));
        return w;
    }

    private static SimWorld Built(RoundaboutSize size, int north = 8)
    {
        var w = Crossing(north: north);
        Assert.True(w.PlaceRoundabout(Centre, size));
        return w;
    }

    [Theory]
    [InlineData(Small, 3_000)]
    [InlineData(Large, 8_000)]
    public void ReplacesTheLights(RoundaboutSize size, int cost)
    {
        var w = Crossing();
        Assert.Equal([Centre], w.RoundaboutSites(size));
        w.PaintZone(At(1, 1), At(1, 1), ZoneType.Residential);
        var home = w.Build(At(1, 1)).Id;
        Assert.Equal(cost + (size == Large ? Specs.BulldozeCost : 0), w.QuoteRoundabout(Centre, size));
        var money = w.Budget.Money;
        Assert.True(w.PlaceRoundabout(Centre, size));
        Assert.Equal(cost + (size == Large ? Specs.BulldozeCost : 0), money - w.Budget.Money);
        Assert.Equal(size == Large, w.Buildings[home] is null);
        Assert.False(w.Roads.HasLights(Grid.Index(Centre)));
        Assert.Empty(w.RoundaboutSites(size));
        Assert.Equal((cost, size == Large ? 50 : 20), (Specs.RoundaboutCost(size), Specs.RoundaboutUpkeep(size)));
    }

    [Fact]
    public void SaysWhichBuildingsMakeWay()
    {
        var w = Crossing();
        w.PaintZone(At(1, 1), At(2, 1), ZoneType.Residential);
        var (inside, beside) = (w.Build(At(1, 1)).Id, w.Build(At(2, 1)).Id);
        Assert.Empty(w.DisplacedByRoundabout(Centre, Small));
        Assert.Equal([inside], w.DisplacedByRoundabout(Centre, Large));
        Assert.True(w.PlaceRoundabout(Centre, Large));
        Assert.Null(w.Buildings[inside]);
        Assert.NotNull(w.Buildings[beside]);
    }

    [Fact]
    public void NeedsMoney()
    {
        var w = Crossing();
        w.Budget.Money = Specs.RoundaboutCost(Small) - 1;
        Assert.False(w.PlaceRoundabout(Centre, Small));
        Assert.Empty(w.Roads.Roundabouts);
    }

    /// <summary>What it costs a day is all there is to pay for the ring; the streets that lead there cost what they did.</summary>
    [Theory]
    [InlineData(Small)]
    [InlineData(Large)]
    public void IsKeptForItsPrice(RoundaboutSize size)
    {
        long Spent(bool built)
        {
            var w = Crossing();
            if (built) Assert.True(w.PlaceRoundabout(Centre, size));
            w.Clock.Tick = SimClock.TicksPerDay - 1;
            w.Step();
            return w.Budget.LastExpense;
        }
        var streets = size == Large ? 5 * Specs.RoadUpkeepPer2Lanes : 0;
        Assert.InRange(Spent(true) - Spent(false) - (Specs.RoundaboutUpkeep(size) - streets), -1, 1);
    }

    public static TheoryData<string, RoundaboutSize, Obstacle> Reasons => new()
    {
        { "nothing there", Small, Obstacle.NoLights },
        { "straight road", Small, Obstacle.NoLights },
        { "highway", Small, Obstacle.Highway },
        { "highway", Large, Obstacle.Highway },
        { "beside highway", Large, Obstacle.Highway },
        { "deck", Small, Obstacle.Deck },
        { "deck", Large, Obstacle.Deck },
        { "ramp", Large, Obstacle.Ramp },
        { "interchange", Small, Obstacle.Interchange },
        { "edge", Large, Obstacle.Edge },
        { "wide", Small, Obstacle.TooWide },
        { "wide", Large, Obstacle.None },
        { "park", Small, Obstacle.None },
        { "park", Large, Obstacle.Building },
        { "river", Large, Obstacle.Water },
        { "bus stop", Small, Obstacle.None },
        { "bus stop", Large, Obstacle.BusStop },
        { "third road", Small, Obstacle.None },
        { "third road", Large, Obstacle.Road },
        { "roundabout", Large, Obstacle.Roundabout },
    };

    [Theory]
    [MemberData(nameof(Reasons))]
    public void SaysWhyNot(string where, RoundaboutSize size, Obstacle why)
    {
        var w = Crossing();
        var at = Centre;
        switch (where)
        {
            case "nothing there": at = At(3, 3); break;
            case "straight road": at = At(3, 0); break;
            case "highway": at = new(SimWorld.HighwayX, Grid.Size / 2); break;
            case "beside highway":
                at = new(SimWorld.HighwayX + 2, 30);
                Assert.True(w.PlaceRoad(new(SimWorld.HighwayX + 1, 30), new(SimWorld.HighwayX + 6, 30), 2));
                Assert.True(w.PlaceRoad(at, at + new Int2(0, 6), 2));
                break;
            case "deck": Assert.True(w.PlaceDeck(At(-8, 0), At(8, 0), 2)); break;
            case "ramp":
                Assert.True(w.PlaceDeck(At(8, 0), At(4, 0), 2));
                Assert.True(w.PlaceRamp(w.RampFor(At(1, 0), Dir4.E, false)));
                break;
            case "interchange":
                Assert.True(w.PlaceInterchange(new(SimWorld.HighwayX, Grid.Size / 2), InterchangeKind.Diamond));
                at = new(SimWorld.HighwayX + 2, Grid.Size / 2);
                break;
            case "edge":
                at = new(60, 0);
                Assert.True(w.PlaceRoad(new(55, 0), new(65, 0), 2));
                Assert.True(w.PlaceRoad(at, new(60, 5), 2));
                break;
            case "wide": Assert.True(w.PlaceRoad(At(1, 0), At(8, 0), 4)); break;
            case "park": Assert.True(w.PlaceUtility(At(1, 1), BuildingKind.SmallPark)); break;
            case "river": w.Water[Grid.Index(At(1, 1))] = true; break;
            case "bus stop": Assert.True(w.ToggleBusStop(At(1, 0))); break;
            case "third road": Assert.True(w.PlaceRoad(At(1, 1), At(1, 5), 2)); break;
            case "roundabout":
                Assert.True(w.PlaceRoad(At(2, 0), At(2, 8), 2));
                Assert.True(w.PlaceRoundabout(At(2, 0), Large) || w.PlaceRoundabout(At(2, 0), Small));
                at = At(1, 0);
                break;
        }
        Assert.Equal(why, w.WhyNoRoundabout(at, size));
        Assert.Equal(why == Obstacle.None, w.PlaceRoundabout(at, size));
    }

    [Fact]
    public void ASmallOneBecomesALargeOne()
    {
        var w = Built(Small);
        Assert.Equal([Centre], w.RoundaboutSites(Large));
        Assert.True(w.PlaceRoundabout(Centre, Large));
        Assert.Equal([new Roundabout(Centre, Large)], w.Roads.Roundabouts);
        Assert.Equal(Obstacle.Roundabout, w.WhyNoRoundabout(Centre, Small));
    }

    [Theory]
    [InlineData(Small)]
    [InlineData(Large)]
    public void NothingElseIsBuiltOverIt(RoundaboutSize size)
    {
        var w = Built(size);
        var edge = At(size == Large ? 1 : 0, 0);
        Assert.Equal(Obstacle.Roundabout, w.WhyNoDeck(At(-8, 0), At(8, 0), 2));
        Assert.Equal(Obstacle.Roundabout, w.WhyNoInterchange(Centre, InterchangeKind.Diamond));
        Assert.Equal(Obstacle.Roundabout, w.WhyNoLot(edge, BuildingKind.SmallPark));
        Assert.Equal(Obstacle.Roundabout, w.WhyNoBusStop(edge));
        Assert.Equal(size == Large ? Obstacle.Roundabout : Obstacle.TooWide, w.WhyNoRoad(At(-8, 0), At(8, 0), 4));
        Assert.Equal(size == Large ? Obstacle.Roundabout : Obstacle.TooWide, w.WhyNoRoad(At(1, 0), At(8, 0), 4));
        Assert.Equal(size == Large ? Obstacle.Roundabout : Obstacle.None, w.WhyNoRoad(At(-8, 0), At(8, 0), 2));
        Assert.Equal(Obstacle.None, w.WhyNoRoad(At(2, 0), At(8, 0), 2));
        w.PaintZone(At(-1, -1), At(1, 1), ZoneType.Residential);
        Assert.Equal(size == Large ? 0 : 4, Enumerable.Range(0, Grid.CellCount).Count(i => w.Zones[i] != ZoneType.None));
        Assert.Equal(size == Large ? 0 : 4 * IndustrySpecs.PrepCost(IndustryKind.Logistics), w.QuoteIndustry(At(-1, -1), At(1, 1), IndustryKind.Logistics));
        if (size == Small) return;
        // its own direction stays, and it has no lane for buses
        var ways = w.Roads.OneWay.ToArray();
        Assert.False(w.PlaceOneWay(At(-3, 0), At(3, 0), false));
        Assert.Equal(Obstacle.Roundabout, w.WhyNoOneWay(At(1, 1)));
        Assert.False(w.PlaceOneWay(At(1, 1), At(1, 1), false));
        Assert.Equal(ways, w.Roads.OneWay);
        w.PaintBusLane(At(-1, -1), At(1, 1), true);
        Assert.DoesNotContain(true, w.Roads.BusLane);
    }

    /// <summary>A ramp that would have to begin at the ring, or to pass a small one.</summary>
    [Theory]
    [InlineData(Small)]
    [InlineData(Large)]
    public void NoRampMeetsIt(RoundaboutSize size)
    {
        var w = Built(size);
        var from = size == Large ? 1 : 0;
        Assert.True(w.PlaceDeck(At(8, 0), At(from + Ramp.Length - 1, 0), 2));
        var ramp = new Ramp(At(from, 0), Dir4.E, false, Side: true);
        Assert.Contains(w.WhyNoRamp(ramp), new[] { Obstacle.Roundabout, Obstacle.Junction });
        // right after it there is room for one
        Assert.True(w.PlaceDeck(At(8, 0), At(from + Ramp.Length, 0), 2));
        Assert.True(w.Bulldoze(At(from + 3, 0), At(from + 3, 0)));
        Assert.Equal(Obstacle.None, w.WhyNoRamp(ramp with { Start = At(from + 1, 0) }));
        Assert.False(w.PlaceRamp(ramp));
    }

    [Fact]
    public void ACornerOfItTakesAllOfIt()
    {
        var w = Built(Large);
        var d = w.Doomed(At(1, 1), At(3, 3), new Scope(Roads: true));
        Assert.Equal([new Roundabout(Centre, Large)], d.Roundabouts);
        Assert.Equal(9, d.Cells.Count);
        Assert.Equal(Specs.BulldozeCost, d.Cost);
        Assert.True(w.Bulldoze(At(1, 1), At(3, 3), new Scope(Roads: true)));
        Assert.Empty(w.Roads.Roundabouts);
        Assert.True(w.Roads.HasLights(Grid.Index(Centre)));
        for (var k = -8; k <= 8; k++) Assert.True(w.Roads.IsRoad(At(k, 0)) && w.Roads.IsRoad(At(0, k)));
        Assert.False(w.Roads.IsRoad(At(1, 1)));
    }

    /// <summary>Zones are what is torn down there, not the road.</summary>
    [Fact]
    public void AnotherFieldsBulldozerLeavesIt()
    {
        var w = Built(Large);
        Assert.Empty(w.Doomed(At(-3, -3), At(3, 3), new Scope(Zone: ZoneType.Residential)).Roundabouts);
    }

    /// <summary>One click gives the lights back; whoever drags over all of it and more wants the streets gone too.</summary>
    [Theory]
    [InlineData(Small)]
    [InlineData(Large)]
    public void AClickTakesOnlyIt_ADragTheStreetsAsWell(RoundaboutSize size)
    {
        var w = Built(size);
        Assert.True(w.Bulldoze(Centre, Centre));
        Assert.True(w.Roads.HasLights(Grid.Index(Centre)));
        Assert.True(w.PlaceRoundabout(Centre, size));
        var money = w.Budget.Money;
        Assert.True(w.Bulldoze(At(-2, -2), At(2, 2)));
        Assert.Equal((1 + 9) * Specs.BulldozeCost, money - w.Budget.Money);
        foreach (var k in new[] { -2, -1, 0, 1, 2 }) Assert.False(w.Roads.IsRoad(At(k, 0)) || w.Roads.IsRoad(At(0, k)));
        Assert.Empty(w.Roads.Roundabouts);
    }

    [Theory]
    [InlineData(Small, 8)]
    [InlineData(Small, 0)]
    [InlineData(Large, 8)]
    public void WithTwoArmsLeft_ASmallOneIsARoadAgain(RoundaboutSize size, int north)
    {
        var w = Crossing();
        if (north == 0) Assert.True(w.Bulldoze(At(0, -8), At(0, -1)));
        Assert.True(w.PlaceRoundabout(Centre, size));
        if (north > 0) Assert.True(w.Bulldoze(At(0, -8), At(0, -2)));
        if (north > 0 && size == Small) Assert.True(w.Bulldoze(At(0, -1), At(0, -1)));
        Assert.Single(w.Roads.Roundabouts);
        Assert.True(w.Bulldoze(At(0, 8), At(0, 2)));
        if (size == Small) Assert.True(w.Bulldoze(At(0, 1), At(0, 1)));
        Assert.Equal(size == Large ? 1 : 0, w.Roads.Roundabouts.Count);
        Assert.False(w.Roads.IsSmallRoundabout(Grid.Index(Centre)));
        Assert.True(w.Traffic.Drives.TravelSeconds(Grid.Index(At(-8, 0)), Grid.Index(At(8, 0))) < float.PositiveInfinity);
    }

    [Fact]
    public void NoLotOpensOntoTheRing()
    {
        // no street comes in from the north
        var w = Built(Large, north: 0);
        foreach (var x in new[] { -1, 0, 1 })
        {
            Assert.True(w.Roads.IsRing(Grid.Index(At(x, -1))));
            Assert.Equal(-1, w.AccessFor(At(x, -2), 1));
            Assert.Equal(Obstacle.NoStreet, w.WhyNoLot(At(x, -1 - Specs.Size(BuildingKind.Clinic)), BuildingKind.Clinic));
        }
        Assert.Equal(Grid.Index(At(2, 0)), w.AccessFor(At(2, -1), 1));
    }

    [Fact]
    public void ThePointerMayBeAnywhereOnALargeOne()
    {
        var w = Crossing();
        foreach (var c in new[] { Centre, At(1, 1), At(-1, 0) }) Assert.Equal(Centre, w.RoundaboutCentre(c, Large));
        Assert.Equal(At(1, 0), w.RoundaboutCentre(At(1, 0), Small));
        Assert.Equal(At(3, 3), w.RoundaboutCentre(At(3, 3), Large));
    }

    [Theory]
    [InlineData(Small)]
    [InlineData(Large)]
    public void SurvivesASave(RoundaboutSize size)
    {
        var w = Built(size);
        using var file = new MemoryStream();
        SaveGame.Save(w, file);
        file.Position = 0;
        var r = SaveGame.Load(file);
        Assert.Equal([new Roundabout(Centre, size)], r.Roads.Roundabouts);
        Assert.Equal(w.Roads.Lanes, r.Roads.Lanes);
        Assert.Equal(w.Roads.OneWay, r.Roads.OneWay);
        Assert.False(r.Roads.HasLights(Grid.Index(Centre)));
        Assert.True(r.Bulldoze(Centre, Centre));
        Assert.True(r.Roads.HasLights(Grid.Index(Centre)));
    }

    /// <summary>The ring lies where the arm was, so the save has to say how wide it was.</summary>
    [Fact]
    public void AnArmAsLongAsTheRingIsWide_KeepsItsWidthInASave()
    {
        var w = Crossing(across: 6);
        Assert.True(w.PlaceRoad(At(2, -3), At(2, 3), 2));
        var lanes = w.Roads.Lanes.ToArray();
        Assert.True(w.PlaceRoundabout(Centre, Large));
        var r = SimWorld.Restore(SaveGame.Capture(w));
        int joint = Grid.Index(At(1, 0)), beside = Grid.Index(At(2, 0));
        Assert.Equal(6, r.Roads.LinkLanes(joint, beside));
        Assert.True(r.Bulldoze(Centre, Centre));
        Assert.Equal(lanes, r.Roads.Lanes);
    }

    [Fact]
    public void AnOldSaveHasNone_AndABrokenEntryIsSkipped()
    {
        var d = SaveGame.Capture(Built(Small));
        d.Roundabouts = null;
        Assert.Empty(SimWorld.Restore(d).Roads.Roundabouts);
        d.Roundabouts = [[-1, 0], [Grid.CellCount, 1], [Grid.Index(0, 0), 1], [Grid.Index(Centre), 7], [Grid.Index(Centre)], [Grid.Index(At(3, 3)), 0]];
        Assert.Empty(SimWorld.Restore(d).Roads.Roundabouts);
    }
}
