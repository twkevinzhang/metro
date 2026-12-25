namespace OpenCity.Sim.Tests.City;

/// <summary>Low-density shops serve the homes around them: without one, land there has a ceiling.</summary>
public class CornerShopTests
{
    private static int Y => MallTown.Y;

    private static List<Building> Homes(SimWorld w) => w.Buildings.Where(b => b is { Zone: ZoneType.Residential }).ToList()!;

    /// <summary>Four homes whose own merits are worth 0.95, and after a city step what their land is worth.</summary>
    private static SimWorld Street(bool low = false)
    {
        var w = MallTown.Create(homes: 8, factories: 8);
        foreach (var h in Homes(w)) (h.OwnValue, h.Low) = (0.95f, low);
        return w;
    }

    /// <summary>A corner shop with staff, beside the homes.</summary>
    private static Building OpenShop(SimWorld w, int x = 32)
    {
        var b = MallTown.Grow(w, new(x, Y - 1), ZoneType.Commercial, 1, low: true);
        w.Prebuild(5);
        Assert.True(b.Occupants > 0 && b.HasUtilities);
        return b;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoShop_CapsTheLand(bool low)
    {
        var w = Street(low);
        w.PaintZone(new(28, Y - 2), new(28, Y - 2), ZoneType.Residential);
        w.RecomputeCivic();
        Assert.All(Homes(w), h => Assert.Equal(0.70f, h.LandValue));
        Assert.Equal(0.70f, w.LandValueAt(Grid.Index(28, Y - 2))); // a free plot among them, zoned for homes
        OpenShop(w);
        Assert.All(Homes(w), h => Assert.True(h.LandValue >= 0.95f, $"{h.LandValue}"));
        Assert.All(Homes(w), h => Assert.True(w.ShopNear(h.Cell)));
    }

    [Fact]
    public void HomesWithoutShop_ListsThoseInReachThatHaveNone()
    {
        var w = Street();
        w.Prebuild(1);
        var found = new List<Int2>();
        w.HomesWithoutShop(new(28, Y - 2), found);
        Assert.Equal(Homes(w).Where(h => h.Cell.X <= 33).Select(h => h.Cell).ToHashSet(), found.ToHashSet());
        w.HomesWithoutShop(new(50, Y - 2), found);
        Assert.Empty(found);
        OpenShop(w);
        w.HomesWithoutShop(new(28, Y - 2), found);
        Assert.Empty(found);
    }

    [Fact]
    public void ShopsAndFactories_HaveNoCeiling()
    {
        var w = MallTown.Create(homes: 0, factories: 4, malls: [(46, 2)]);
        var mall = w.At(46);
        var factory = w.At(62);
        mall.OwnValue = factory.OwnValue = 0.95f;
        w.RecomputeCivic();
        Assert.True(mall.LandValue >= 0.9f && factory.LandValue >= 0.9f, $"{mall.LandValue} {factory.LandValue}");
    }

    [Fact]
    public void MallIsNoCornerShop()
    {
        var w = Street();
        MallTown.Grow(w, new(32, Y - 1), ZoneType.Commercial, 2);
        w.Prebuild(5);
        Assert.All(Homes(w), h => Assert.False(w.ShopNear(h.Cell)));
        Assert.All(Homes(w), h => Assert.Equal(0.70f, h.LandValue));
    }

    [Fact]
    public void OneShopPerNeighbourhood_EvenWithoutStaff()
    {
        var w = Street();
        // nobody in town looks for work, and nobody can come in from outside
        w.Bulldoze(new(SimWorld.StreetEndX + 1, Y), new(SimWorld.StreetEndX + 2, Y));
        Array.Fill(w.People.Worker, false);
        w.PaintZone(new(32, Y - 1), new(41, Y - 1), ZoneType.Commercial, low: true);
        w.PaintZone(new(32, Y + 1), new(41, Y + 1), ZoneType.Commercial, low: true);
        for (var i = 0; i < MallTown.Day * 3; i++)
        {
            if (i % SimWorld.CityStepTicks == 0) Array.Fill(w.People.Worker, false);
            w.Step();
        }
        var shops = w.Buildings.Where(b => b is { IsCornerShop: true }).ToList();
        Assert.InRange(shops.Count, 1, 4); // of twenty plots: each new one must reach a home that had none, and the homes stand in four rows
        Assert.All(shops, s => Assert.Equal(0, s!.Occupants));
        Assert.All(Homes(w), h => Assert.True(w.ShopPlanned(h.Cell) && !w.ShopNear(h.Cell)));
        Assert.All(Homes(w), h => Assert.True(h.LandValue <= 0.70f));
        Assert.Contains(w.BlockedLand(), b => b.Why == IndustryBlock.ShopNearby);
    }

    [Fact]
    public void ShopLosesPower_CapReturns_LevelStays()
    {
        var w = Street();
        OpenShop(w);
        var home = Homes(w)[0];
        home.Level = 3;
        Assert.True(home.LandValue > 0.9f);
        var plants = w.Buildings.Where(b => b is { Kind: BuildingKind.PowerPlant }).Select(b => b!.Cell).ToList();
        foreach (var c in plants) w.Bulldoze(c, c);
        w.Run(SimWorld.CityStepTicks);
        Assert.Equal((0.70f, 3), (home.LandValue, home.Level));
        foreach (var c in plants) Assert.True(w.PlaceUtility(c, BuildingKind.PowerPlant));
        w.Run(SimWorld.CityStepTicks);
        Assert.True(home.LandValue > 0.9f);
        Assert.Equal(3, home.Level);
    }

    [Theory]
    [InlineData(1, 299, UpgradeNeed.Homes)]
    [InlineData(1, 300, UpgradeNeed.None)]
    [InlineData(2, 599, UpgradeNeed.Homes)]
    [InlineData(2, 600, UpgradeNeed.None)]
    public void Upgrade_NeedsResidents(int level, int residents, UpgradeNeed expected)
    {
        var w = Street();
        var shop = OpenShop(w);
        w.LowDensity[Grid.Index(shop.Cell)] = true; // free to grow
        foreach (var h in Homes(w)) h.Occupants = 0;
        Homes(w)[0].Occupants = residents;
        (shop.Level, shop.LandValue) = ((byte)level, 1);
        shop.Occupants = shop.Capacity;
        Assert.Equal(residents, w.ResidentsServed(shop));
        Assert.Equal(expected, w.UpgradeNeeds(shop));
    }

    [Fact]
    public void UpgradeNeeds_PointsAtTheShop()
    {
        var w = Street();
        w.RecomputeCivic();
        var home = Homes(w)[0];
        w.LowDensity[Grid.Index(home.Cell)] = false;
        home.Occupants = home.Capacity;
        Assert.Equal(UpgradeNeed.Shop, w.UpgradeNeeds(home) & ~UpgradeNeed.Demand);
        // its own merits fall short too: a shop would not help yet
        home.OwnValue = 0.2f;
        w.RecomputeCivic();
        Assert.Equal(UpgradeNeed.LandValue, w.UpgradeNeeds(home) & ~UpgradeNeed.Demand);
    }

    [Fact]
    public void RepaintedMall_MakesWayForTheNewDensity()
    {
        var w = MallTown.Create(homes: 8, factories: 8, malls: [(32, 3)]);
        var mall = w.At(32);
        w.PaintZone(mall.Cell, mall.Cell, ZoneType.Commercial, low: true);
        Assert.Null(w.BuildingOn(mall.Cell));
        Assert.True(w.LowDensity[Grid.Index(mall.Cell)]);
    }

    [Fact]
    public void WantedByHomesWithoutOne_AlsoAfterLoading()
    {
        var w = MallTown.Create(homes: 8, factories: 8, malls: []);
        Assert.Equal(1, w.DemandCorner);
        w.PaintZone(new(32, Y - 1), new(34, Y - 1), ZoneType.Commercial, low: true);
        w.Prebuild(60);
        var homes = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false }).ToList();
        var without = homes.Where(b => !w.ShopPlanned(b!.Cell)).Sum(b => b!.Occupants) / (float)homes.Sum(b => b!.Occupants);
        Assert.True(without < 1);
        Assert.Equal(without, w.DemandCorner, 0.05f); // people move in after it was counted
        Assert.Equal(without, SimWorld.Restore(SaveGame.Capture(w)).DemandCorner, 0.001f);
    }

    [Fact]
    public void NoDemandNeeded()
    {
        var w = MallTown.Create(homes: 8, factories: 8, malls: [(46, 3), (47, 3)]);
        w.PaintZone(new(32, Y - 1), new(34, Y - 1), ZoneType.Commercial, low: true);
        w.Prebuild(60);
        Assert.True(w.DemandC < 0);
        // how many of the three plots get built depends on which one the dice pick first (a shop at the far end leaves
        // a home uncovered, so a second one may follow), so only the claim itself is checked: shops grow whatever the demand
        Assert.Contains(w.Buildings, b => b is { IsCornerShop: true });
    }
}
