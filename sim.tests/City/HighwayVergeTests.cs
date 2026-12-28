namespace OpenCity.Sim.Tests.City;

/// <summary>Nothing is built on the strip along both sides of the highway itself unless a street runs there too; its ramps do not keep anybody away.</summary>
public class HighwayVergeTests
{
    private const int X = SimWorld.HighwayX, Y = 40;

    private static SimWorld Town()
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(X + 1, Y), new(X + 20, Y), 2);
        return w;
    }

    [Fact]
    public void NothingIsPutRightBesideTheHighway()
    {
        var w = Town();
        foreach (var side in new[] { -1, 1 })
        {
            Assert.Equal(Obstacle.BesideHighway, w.WhyNoLot(new(X + side, 20), BuildingKind.SmallPark));
            Assert.False(w.PlaceUtility(new(X + side, 20), BuildingKind.SmallPark));
            Assert.Equal(Obstacle.None, w.WhyNoLot(new(X + 2 * side, 20), BuildingKind.SmallPark));
        }
        // one of its two columns is enough
        var size = Specs.Size(BuildingKind.LargePark);
        Assert.True(size > 1);
        Assert.Equal(Obstacle.BesideHighway, w.WhyNoLot(new(X - size, 20), BuildingKind.LargePark));
        Assert.Equal(Obstacle.None, w.WhyNoLot(new(X - size - 1, 20), BuildingKind.LargePark));
        // said before that there is no street either
        Assert.Equal(Obstacle.BesideHighway, w.WhyNoLot(new(X + 1, 20), BuildingKind.Clinic));
        Assert.False(w.PlaceStation(new(X + 1, 20)));
    }

    [Fact]
    public void WithAStreetOfItsOwnTheStripMayBeBuiltOn()
    {
        var w = Town();
        var beside = new Int2(X + 1, Y + 1);
        Assert.Equal(Obstacle.None, w.WhyNoZone(beside));
        w.PaintZone(beside, beside, ZoneType.Residential);
        Assert.Equal(ZoneType.Residential, w.Zones[Grid.Index(beside)]);
        w.PaintIndustry(new(X + 1, Y - 1), new(X + 1, Y - 1), IndustryKind.Headquarters);
        Assert.Equal(IndustryKind.Headquarters, w.Industry[Grid.Index(X + 1, Y - 1)]);
        // a street along the strip opens all of it, as the one across opens its end
        Assert.Equal(Obstacle.BesideHighway, w.WhyNoZone(new(X + 1, Y + 5)));
        Assert.True(w.PlaceRoad(new(X + 2, Y), new(X + 2, Y + 8), 2));
        Assert.Equal(Obstacle.None, w.WhyNoZone(new(X + 1, Y + 5)));
        // a big lot needs a street along any side of it
        var size = Specs.Size(BuildingKind.LargePark);
        Assert.Equal(Obstacle.None, w.WhyNoLot(new(X + 1, Y - size), BuildingKind.LargePark));
        Assert.Equal(Obstacle.None, w.WhyNoLot(new(X + 1, Y - Specs.Size(BuildingKind.Clinic)), BuildingKind.Clinic));
    }

    [Fact]
    public void ZoningSkipsTheStrip()
    {
        var w = Town();
        w.PaintZone(new(X + 1, 20), new(X + 4, 23), ZoneType.Residential);
        w.PaintIndustry(new(X + 1, 30), new(X + 4, 30), IndustryKind.Logistics);
        for (var x = X + 1; x <= X + 4; x++)
        {
            for (var y = 20; y <= 23; y++) Assert.Equal(x == X + 1 ? ZoneType.None : ZoneType.Residential, w.Zones[Grid.Index(x, y)]);
            Assert.Equal(x == X + 1 ? ZoneType.None : ZoneType.Industrial, w.Zones[Grid.Index(x, 30)]);
        }
        Assert.Equal(3 * IndustrySpecs.PrepCost(IndustryKind.Logistics), w.QuoteIndustry(new(X + 1, 32), new(X + 4, 32), IndustryKind.Logistics));
    }

    [Fact]
    public void PastingSkipsTheStrip()
    {
        var w = Town();
        w.PaintZone(new(X + 10, 20), new(X + 12, 20), ZoneType.Residential);
        Assert.True(w.PasteZones(new(X + 1, 25), w.CopyZones(new(X + 10, 20), new(X + 12, 20))));
        Assert.Equal(ZoneType.None, w.Zones[Grid.Index(X + 1, 25)]);
        Assert.Equal(ZoneType.Residential, w.Zones[Grid.Index(X + 2, 25)]);
    }

    [Fact]
    public void MovingThereIsRefused()
    {
        var w = Town();
        var at = new Int2(X + 10, 20);
        Assert.True(w.PlaceUtility(at, BuildingKind.SmallPark));
        var park = w.BuildingOn(at)!;
        Assert.False(w.MoveBuilding(park.Id, new(X + 1, 20)));
        Assert.Equal(at, park.Cell);
        Assert.Same(park, w.BuildingOn(at));
    }

    [Fact]
    public void BesideARampItIsStillAllowed()
    {
        var w = Town();
        var it = new Interchange(new(X, Grid.Size / 2), InterchangeKind.Diamond);
        Assert.True(w.PlaceInterchange(it.Centre, it.Kind));
        var beside = it.High + new Int2(1, -2);
        Assert.True(w.Roads.Highway[Grid.Index(beside + new Int2(-1, 0))]);
        Assert.False(w.IsBesideHighway(beside));
        Assert.True(w.CanZone(beside));
    }

    [Fact]
    public void LandZonedThere_FillsUpOnceItHasAStreet_AndMayBeClearedAway()
    {
        var w = Town();
        w.PlaceUtility(new(X + 5, Y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(X + 9, Y + 1), BuildingKind.WaterPump);
        w.Zones[Grid.Index(X + 1, Y - 1)] = ZoneType.Residential;
        w.Zones[Grid.Index(X + 1, Y + 1)] = ZoneType.Residential;
        w.PaintZone(new(X + 2, Y - 1), new(X + 4, Y - 1), ZoneType.Residential);
        var old = w.Build(new(X + 1, Y + 1));
        w.Zones[Grid.Index(X + 1, 20)] = ZoneType.Residential;
        w.Prebuild(400);
        Assert.NotNull(w.BuildingOn(new Int2(X + 1, Y - 1)));
        Assert.Null(w.BuildingOn(new Int2(X + 1, 20)));
        Assert.NotNull(w.BuildingOn(new Int2(X + 2, Y - 1)));
        Assert.Same(old, w.BuildingOn(new Int2(X + 1, Y + 1)));
        // and may be cleared away
        w.PaintZone(new(X + 1, 20), new(X + 1, 20), ZoneType.None);
        Assert.Equal(ZoneType.None, w.Zones[Grid.Index(X + 1, 20)]);
    }
}
