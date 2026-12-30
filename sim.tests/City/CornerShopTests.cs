namespace OpenCity.Sim.Tests.City;

/// <summary>Corner shops serve the homes around them: without one, land there has a ceiling.</summary>
public class CornerShopTests
{
    private static int Y => MallTown.Y;

    private static List<Building> Homes(SimWorld w) => w.Buildings.Where(b => b is { Zone: ZoneType.Residential }).ToList()!;

    private static SimWorld Street() => MallTown.Create(homes: 8, factories: 8);

    /// <summary>A corner shop with staff, beside the homes.</summary>
    private static Building OpenShop(SimWorld w, int x = 32)
    {
        var b = MallTown.Grow(w, new(x, Y - 1), ZoneType.Commercial, 1, low: true);
        w.Prebuild(5);
        Assert.True(b.Occupants > 0 && b.HasUtilities);
        return b;
    }

    [Fact]
    public void AnOpenShop_ServesTheHomesAround()
    {
        var w = Street();
        Assert.All(Homes(w), h => Assert.False(w.ShopNear(h.Cell)));
        OpenShop(w);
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
    public void MallIsNoCornerShop()
    {
        var w = Street();
        MallTown.Grow(w, new(32, Y - 1), ZoneType.Commercial, 2);
        w.Prebuild(5);
        Assert.All(Homes(w), h => Assert.False(w.ShopNear(h.Cell)));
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
        Assert.Contains(w.BlockedLand(), b => b.Why == IndustryBlock.ShopNearby);
    }

    [Fact]
    public void ShopLosesPower_ItServesNobody_AndLevelsStay()
    {
        var w = Street();
        OpenShop(w);
        var home = Homes(w)[0];
        home.Level = 3;
        Assert.True(w.ShopNear(home.Cell));
        var plants = w.Buildings.Where(b => b is { Kind: BuildingKind.PowerPlant }).Select(b => b!.Cell).ToList();
        foreach (var c in plants) w.Bulldoze(c, c);
        w.Run(SimWorld.CityStepTicks);
        Assert.Equal((false, 3), (w.ShopNear(home.Cell), home.Level));
        foreach (var c in plants) Assert.True(w.PlaceUtility(c, BuildingKind.PowerPlant));
        w.Run(SimWorld.CityStepTicks);
        Assert.True(w.ShopNear(home.Cell));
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
        w.Tuning.BustleNeeded = 0;
        var shop = OpenShop(w);
        w.LowDensity[Grid.Index(shop.Cell)] = true; // free to grow
        foreach (var h in Homes(w)) h.Occupants = 0;
        Homes(w)[0].Occupants = residents;
        shop.Level = (byte)level;
        shop.Occupants = shop.Capacity;
        Assert.Equal(residents, w.ResidentsServed(shop));
        Assert.Equal(expected, w.UpgradeNeeds(shop));
    }

    [Fact]
    public void UpgradeNeeds_PointsAtTheShop()
    {
        var w = Street();
        w.Tuning.BustleNeeded = 0;
        w.RecomputeCivic();
        var home = Homes(w)[0];
        w.LowDensity[Grid.Index(home.Cell)] = false;
        home.Occupants = home.Capacity;
        Assert.Equal(UpgradeNeed.Shop, w.UpgradeNeeds(home) & ~UpgradeNeed.Demand);
        home.Level = 1; // the second level does without
        home.Occupants = home.Capacity;
        Assert.Equal(UpgradeNeed.None, w.UpgradeNeeds(home) & ~UpgradeNeed.Demand);
    }

    [Fact]
    public void RepaintedMall_MakesWayForACornerShop()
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
