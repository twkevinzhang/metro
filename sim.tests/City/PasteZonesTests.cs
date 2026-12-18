namespace OpenCity.Sim.Tests.City;

/// <summary>Copying a block's zoning and laying it down elsewhere.</summary>
public class PasteZonesTests
{
    private const int Y = 80;

    private static SimWorld Town()
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(SimWorld.HighwayX + 1, Y), new(100, Y), 4);
        return w;
    }

    [Fact]
    public void Paste_RepeatsTheZoning_SkipsRoadsAndPlacedBuildings_AndChargesOnlyNewIndustry()
    {
        var w = Town();
        w.PaintZone(new(40, Y + 1), new(41, Y + 1), ZoneType.Commercial, low: true);
        w.PaintZone(new(40, Y + 2), new(40, Y + 2), ZoneType.Residential);
        Assert.True(w.PaintIndustry(new(41, Y + 2), new(41, Y + 2), IndustryKind.Logistics));
        var copied = w.CopyZones(new(40, Y + 1), new(42, Y + 2));
        Assert.Equal(4, copied.Count);

        // pasted with its top row on the road (row Y) and a park where the home would go
        Assert.True(w.PlaceUtility(new(60, Y + 1), BuildingKind.SmallPark));
        var money = w.Budget.Money;
        Assert.Equal(IndustrySpecs.PrepCost(IndustryKind.Logistics), w.QuotePasteZones(new(60, Y), copied));
        Assert.True(w.PasteZones(new(60, Y), copied));
        Assert.Equal(money - IndustrySpecs.PrepCost(IndustryKind.Logistics), w.Budget.Money);

        Assert.Equal(ZoneType.None, w.Zones[Grid.Index(60, Y)]);                       // road
        Assert.Equal(ZoneType.None, w.Zones[Grid.Index(61, Y)]);
        Assert.Equal(BuildingKind.SmallPark, w.BuildingOn(new(60, Y + 1))!.Kind);
        Assert.Equal(IndustryKind.Logistics, w.Industry[Grid.Index(61, Y + 1)]);
        Assert.True(w.PasteZones(new(70, Y + 1), copied));
        Assert.Equal((ZoneType.Commercial, true), (w.Zones[Grid.Index(71, Y + 1)], w.LowDensity[Grid.Index(71, Y + 1)]));
        Assert.Equal((ZoneType.Residential, false), (w.Zones[Grid.Index(70, Y + 2)], w.LowDensity[Grid.Index(70, Y + 2)]));
    }

    [Fact]
    public void Paste_WithoutTheMoney_ChangesNothing()
    {
        var w = Town();
        Assert.True(w.PaintIndustry(new(40, Y + 1), new(40, Y + 1), IndustryKind.Electronics));
        var copied = w.CopyZones(new(40, Y + 1), new(40, Y + 1));
        w.Budget.Money = 0;
        Assert.False(w.PasteZones(new(50, Y + 1), copied));
        Assert.Equal(ZoneType.None, w.Zones[Grid.Index(50, Y + 1)]);
    }
}
