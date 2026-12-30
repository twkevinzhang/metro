namespace OpenCity.Sim.Tests;

public class UpgradeRulesTests
{
    private static Lot Plot(IndustryKind industry = IndustryKind.None, bool low = false, BuildingKind kind = BuildingKind.Zoned) =>
        new(0, 0, new(50, 50), 1, kind, industry == IndustryKind.None ? ZoneType.Residential : ZoneType.Industrial, industry, low, -1);

    [Fact]
    public void Buildings_GrowToTheThirdLevel_UnlessGivenUp()
    {
        Assert.True(UpgradeRules.CanGrow(Plot(), new LandState { Level = 2 }, lowLand: false));
        Assert.False(UpgradeRules.CanGrow(Plot(), new LandState { Level = 3 }, lowLand: false));
        Assert.False(UpgradeRules.CanGrow(Plot(), new LandState { Abandoned = true }, lowLand: false));
        Assert.False(UpgradeRules.CanGrow(Plot(kind: BuildingKind.SmallPark), new LandState(), lowLand: false));
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public void HomesAndShops_StopWhenTheLandIsOfTheOtherDensity(bool low, bool lowLand, bool grows) =>
        Assert.Equal(grows, UpgradeRules.CanGrow(Plot(low: low), new LandState(), lowLand));

    [Fact]
    public void Industry_IgnoresLeftoverLowDensityFlags() => Assert.True(UpgradeRules.CanGrow(Plot(IndustryKind.Manufacturing), new LandState(), lowLand: true));

    [Theory]
    [InlineData(36, UpgradeNeed.None)]
    [InlineData(35, UpgradeNeed.Full)]
    [InlineData(0, UpgradeNeed.Full)]
    public void ABuilding_HasToBeNearlyFull(int occupants, UpgradeNeed need) =>
        Assert.Equal(need, UpgradeRules.Lacks(new LandState(), ZoneType.Residential, occupants, 40, shopNear: true));

    /// <summary>Only the third level of homes asks for a shop, and it alone will do.</summary>
    [Theory]
    [InlineData(ZoneType.Residential, 1, false, UpgradeNeed.None)]
    [InlineData(ZoneType.Residential, 2, false, UpgradeNeed.Shop)]
    [InlineData(ZoneType.Residential, 2, true, UpgradeNeed.None)]
    [InlineData(ZoneType.Commercial, 2, false, UpgradeNeed.None)]
    [InlineData(ZoneType.Industrial, 2, false, UpgradeNeed.None)]
    public void TallHomes_NeedAShopNearby(ZoneType zone, byte level, bool shopNear, UpgradeNeed need) =>
        Assert.Equal(need, UpgradeRules.Lacks(new LandState { Level = level }, zone, 40, 40, shopNear));

    /// <summary>At its best on the first night it may; one night in five where the commute is as long as anybody bears.</summary>
    [Theory]
    [InlineData(1f, 1.0)]
    [InlineData(0.5f, 0.6)]
    [InlineData(0f, 0.2)]
    public void AShorterCommute_GrowsSooner(float commute, double chance) => Assert.Equal(chance, UpgradeRules.Chance(commute), 5);

    [Theory]
    [InlineData(0.24f, UpgradeNeed.Demand)]
    [InlineData(0.25f, UpgradeNeed.None)]
    public void TheCity_HasToWantMoreOfItsKind(float demand, UpgradeNeed need) => Assert.Equal(need, UpgradeRules.Lacks(demand));

    [Fact]
    public void GoodDaysInARow_AsManyAsTheLevel_AndNoneOnTheDayItWasBuilt()
    {
        var b = new LandState();
        var sure = new Random(1);
        GrowthClock.CloseDay(b, good: true);    // the day it went up was not a whole one
        Assert.Equal((0, 1, false), (b.GoodDays, GrowthClock.DaysToGo(b), GrowthClock.Grows(b, 1, sure)));
        GrowthClock.CloseDay(b, good: true);
        Assert.True(GrowthClock.Grows(b, 1, sure));
        GrowthClock.Grew(b);
        Assert.Equal((2, 0, 2), (b.Level, b.GoodDays, GrowthClock.DaysToGo(b)));
        GrowthClock.CloseDay(b, good: true);
        Assert.False(GrowthClock.Grows(b, 1, sure));
        GrowthClock.CloseDay(b, good: false);   // a bad day, and it starts over
        GrowthClock.CloseDay(b, good: true);
        Assert.False(GrowthClock.Grows(b, 1, sure));
        GrowthClock.CloseDay(b, good: true);
        Assert.True(GrowthClock.Grows(b, 1, sure));
        Assert.Equal(2, GrowthClock.DaysToGo(new LandState()));
    }
}
