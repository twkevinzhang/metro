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
    [InlineData(1, 0.60f)]
    [InlineData(2, 0.75f)]
    public void EachLevel_AsksForBetterLand(int level, float value)
    {
        Assert.Equal(value, UpgradeRules.ValueNeeded(level), 5);
        Assert.Equal(UpgradeNeed.None, Lacks((byte)level, UpgradeRules.ValueNeeded(level)));
        Assert.Equal(UpgradeNeed.LandValue, Lacks((byte)level, value - 0.01f));
    }

    private static UpgradeNeed Lacks(byte level, float value) =>
        UpgradeRules.Lacks(new LandState { Level = level, OwnValue = value, LandValue = value }, ZoneType.Industrial, 10, 10, 0, shopNear: false);

    [Theory]
    [InlineData(36, UpgradeNeed.None)]
    [InlineData(35, UpgradeNeed.Full)]
    [InlineData(0, UpgradeNeed.Full)]
    public void ABuilding_HasToBeNearlyFull(int occupants, UpgradeNeed need) =>
        Assert.Equal(need, UpgradeRules.Lacks(new LandState { LandValue = 1 }, ZoneType.Residential, occupants, 40, 0, shopNear: true));

    /// <summary>The land is capped at 0.70 and the third level asks for 0.75: a shop would do, but only where the home itself is worth it.</summary>
    [Theory]
    [InlineData(ZoneType.Residential, 0.95f, 0f, false, UpgradeNeed.Shop)]
    [InlineData(ZoneType.Residential, 0.6f, 0.2f, false, UpgradeNeed.Shop)]
    [InlineData(ZoneType.Residential, 0.2f, 0f, false, UpgradeNeed.LandValue)]
    [InlineData(ZoneType.Residential, 0.95f, 0f, true, UpgradeNeed.LandValue)]
    [InlineData(ZoneType.Commercial, 0.95f, 0f, false, UpgradeNeed.LandValue)]
    public void Homes_AreToldWhenAShopWouldDo(ZoneType zone, float own, float lift, bool shopNear, UpgradeNeed need) =>
        Assert.Equal(need, UpgradeRules.Lacks(new LandState { Level = 2, OwnValue = own, LandValue = 0.70f }, zone, 40, 40, lift, shopNear));

    /// <summary>At its best on the first night it may; one night in five where the land, or the commute, is only just good enough.</summary>
    [Theory]
    [InlineData(1, 0.80f, 1f, 1.0)]
    [InlineData(1, 1f, 1f, 1.0)]
    [InlineData(1, 0.60f, 1f, 0.2)]
    [InlineData(2, 0.75f, 1f, 0.2)]
    [InlineData(1, 0.70f, 1f, 0.6)]
    [InlineData(1, 0.80f, 0f, 0.2)]
    [InlineData(1, 0.60f, 0f, 0.04)]
    public void BetterLandAndCommute_GrowSooner(byte level, float value, float commute, double chance) =>
        Assert.Equal(chance, UpgradeRules.Chance(new LandState { Level = level, LandValue = value }, commute), 5);

    [Theory]
    [InlineData(0.24f, UpgradeNeed.Demand)]
    [InlineData(0.25f, UpgradeNeed.None)]
    public void TheCity_HasToWantMoreOfItsKind(float demand, UpgradeNeed need) => Assert.Equal(need, UpgradeRules.Lacks(demand));

    [Fact]
    public void GoodDaysInARow_AsManyAsTheLevel_AndNoneOnTheDayItWasBuilt()
    {
        var b = new LandState { LandValue = 1 };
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
