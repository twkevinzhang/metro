namespace OpenCity.Sim.Tests.City;

/// <summary>Power plants, sewage plants and dumps make those who live beside them ill.</summary>
public class DirtTests
{
    [Theory]
    [InlineData(BuildingKind.PowerPlant)]
    [InlineData(BuildingKind.SewagePlant)]
    [InlineData(BuildingKind.GarbageDump)]
    public void HomesWithinThreeCells_AreLessHealthy_UntilItIsGone(BuildingKind kind)
    {
        var y = MallTown.Y;
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(70, y), 4);
        Building third = MallTown.Grow(w, new(37, y + 1), ZoneType.Residential, 1), fourth = MallTown.Grow(w, new(36, y + 1), ZoneType.Residential, 1);
        w.LightUp();
        var before = third.Health;
        Assert.Equal(before, fourth.Health);
        Int2 at = new(40, y + 1), second = new(38, y + 1);
        Assert.True(w.PlaceUtility(at, kind));
        w.LightUp();
        Assert.Equal((before - CivicSpecs.HealthFromIndustry, before), (third.Health, fourth.Health));
        // one is as bad as it gets
        Assert.True(w.PlaceUtility(second, kind));
        w.LightUp();
        Assert.Equal(before - CivicSpecs.HealthFromIndustry, third.Health);
        w.Bulldoze(at, at);
        w.Bulldoze(second, second);
        w.LightUp();
        Assert.Equal(before, third.Health);
    }
}
