using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class IndustryTests
{
    private const int Day = 1440 * SimClock.TicksPerGameMinute;

    private static void Ticks(SimWorld w, int n)
    {
        for (var i = 0; i < n; i++) w.Step();
    }

    /// <summary>Highway + a street with power and water at the end.</summary>
    private static SimWorld Town()
    {
        var w = SimWorld.CreateNew(3);
        w.Budget.Money = 1_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(27, y), new(60, y), 4);
        w.PlaceUtility(new(58, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(56, y + 1), BuildingKind.WaterPump);
        return w;
    }

    /// <summary><see cref="Town"/> with ten cells of one industry and twenty of housing along the street.</summary>
    private static SimWorld IndustryTown(IndustryKind kind)
    {
        var w = Town();
        var y = Grid.Size / 2;
        w.PaintIndustry(new(40, y - 1), new(49, y - 1), kind);
        w.PaintZone(new(28, y - 1), new(37, y - 1), ZoneType.Residential);
        w.PaintZone(new(28, y + 1), new(37, y + 1), ZoneType.Residential);
        return w;
    }

    [Fact]
    public void PaintIndustry_ChargesPrepCostPerChangedCell()
    {
        var w = Town(); var y = Grid.Size / 2; var before = w.Budget.Money;
        Assert.True(w.PaintIndustry(new(30, y - 1), new(39, y - 1), IndustryKind.Electronics));
        Assert.Equal(before - 10 * 600, w.Budget.Money);
        Assert.Equal(IndustryKind.Electronics, w.Industry[Grid.Index(30, y - 1)]);
        Assert.Equal(ZoneType.Industrial, w.Zones[Grid.Index(30, y - 1)]);
        Assert.True(w.PaintIndustry(new(30, y - 1), new(39, y - 1), IndustryKind.Electronics));
        Assert.Equal(before - 10 * 600, w.Budget.Money);
    }

    [Fact]
    public void PaintIndustry_NotEnoughMoney_ChangesNothing()
    {
        var w = Town(); var y = Grid.Size / 2; w.Budget.Money = 1_000;
        Assert.False(w.PaintIndustry(new(30, y - 1), new(39, y - 1), IndustryKind.Headquarters));
        Assert.Equal(1_000, w.Budget.Money);
        Assert.Equal(IndustryKind.None, w.Industry[Grid.Index(30, y - 1)]);
    }

    [Fact]
    public void EmptyIndustryLand_CostsUpkeepEveryDay()
    {
        var w = SimWorld.CreateEmpty(1); w.Budget.Money = 1_000_000;
        w.PaintIndustry(new(80, 80), new(89, 89), IndustryKind.Headquarters);
        var after = w.Budget.Money;
        Ticks(w, Day);
        Assert.Equal(after - 100 * 15, w.Budget.Money);
    }

    [Fact]
    public void IndustryBuilding_UsesKindCapacity()
    {
        Assert.Equal(400, IndustrySpecs.Capacity(IndustryKind.Headquarters, 3));
        Assert.Equal(6, IndustrySpecs.Capacity(IndustryKind.Logistics, 1));
        var b = new Building { Zone = ZoneType.Industrial, Industry = IndustryKind.Electronics, Level = 2 };
        Assert.Equal(64, b.Capacity);
        Assert.Equal(8, b.UtilityLoad);
    }

    [Fact]
    public void PaintZoneResidential_ClearsIndustry()
    {
        var w = Town(); var y = Grid.Size / 2;
        w.PaintIndustry(new(30, y - 1), new(30, y - 1), IndustryKind.Logistics);
        w.PaintZone(new(30, y - 1), new(30, y - 1), ZoneType.Residential);
        Assert.Equal(IndustryKind.None, w.Industry[Grid.Index(30, y - 1)]);
    }
}
