namespace OpenCity.Sim.Tests.City;

/// <summary>Both densities grow through three levels; low density gets better, not taller.</summary>
public class DensityTests
{
    private static readonly int Y = Grid.Size / 2;

    [Theory]
    [InlineData(ZoneType.Residential, true, 8, 14, 24)]
    [InlineData(ZoneType.Residential, false, 8, 40, 160)]
    [InlineData(ZoneType.Commercial, true, 4, 8, 14)]
    [InlineData(ZoneType.Commercial, false, 4, 20, 80)]
    public void Capacity_PerLevel(ZoneType zone, bool low, int one, int two, int three) =>
        Assert.Equal((one, two, three), (Specs.Capacity(zone, 1, low), Specs.Capacity(zone, 2, low), Specs.Capacity(zone, 3, low)));

    /// <summary>Homes and shops on one street next to factories, with every utility.</summary>
    private static SimWorld Town(bool low)
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(SimWorld.HighwayX + 1, Y), new(70, Y), 4);
        w.PlaceUtility(new(60, Y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(62, Y + 1), BuildingKind.WaterPump);
        w.PlaceUtility(new(64, Y + 1), BuildingKind.SewagePlant);
        w.PlaceUtility(new(66, Y + 1), BuildingKind.GarbageDump);
        w.PaintZone(new(30, Y - 1), new(37, Y - 1), ZoneType.Residential, low);
        w.PaintZone(new(40, Y - 1), new(41, Y - 1), ZoneType.Commercial, low);
        w.PaintIndustry(new(46, Y - 1), new(54, Y - 1), IndustryKind.Manufacturing);
        return w;
    }

    private static IEnumerable<Building> Of(SimWorld w, ZoneType z) => w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone == z)!;

    /// <summary>Runs on land of the highest value, so only the other conditions decide; factories stay small unless asked, or they take every worker.</summary>
    private static void Thrive(SimWorld w, int steps, bool factories = false)
    {
        for (var i = 0; i < steps; i++)
        {
            if (i % SimWorld.CityStepTicks == 0)
                foreach (var b in w.Buildings) if (b is not null) b.LandValue = b.Industry == IndustryKind.None || factories ? 1 : 0.3f;
            w.Step();
        }
    }

    [Fact]
    public void LowDensity_ReachesLevelThree()
    {
        var w = Town(low: true);
        Thrive(w, 72000 * 8);
        Assert.Equal(3, Of(w, ZoneType.Residential).Max(b => b.Level));
        // a street this short has too few people for the shop to grow (see CornerShopTests.Upgrade_NeedsResidents)
        Assert.All(Of(w, ZoneType.Commercial), b => Assert.Equal((1, true), (b.Level, b.Low)));
        Assert.All(Of(w, ZoneType.Residential), b => Assert.True(b.Low && b.Occupants <= 24));
    }

    [Fact]
    public void RepaintingDensity_ChangesSmallBuildings_AndLeavesGrownOnesAlone()
    {
        var w = Town(low: false);
        w.Prebuild(60);
        var homes = Of(w, ZoneType.Residential).Take(3).ToList();
        (homes[0].Level, homes[1].Level, homes[2].Level) = (1, 2, 3);
        w.PaintZone(new(30, Y - 1), new(37, Y - 1), ZoneType.Residential, low: true);
        Assert.Equal(new[] { true, false, false }, homes.Select(b => b.Low));
        Assert.Equal(new[] { 8, 40, 160 }, homes.Select(b => b.Capacity));
        // land and building disagree: it stays as it is
        for (var i = 0; i < 3; i++) w.Buildings[homes[i].Id]!.LandValue = 1;
        Thrive(w, 72000 * 3);
        Assert.Equal(2, homes[1].Level);

        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        var l = SaveGame.Load(ms);
        Assert.Equal(homes.Select(b => (b.Low, b.Capacity)), homes.Select(b => (l.Buildings[b.Id]!.Low, l.Buildings[b.Id]!.Capacity)));
    }

    [Fact]
    public void OldSave_GrownBuildingOnLowLand_IsHighDensity()
    {
        var w = Town(low: true);
        w.Prebuild(60);
        var homes = Of(w, ZoneType.Residential).Take(2).ToList();
        (homes[0].Level, homes[1].Level) = (1, 3);
        var d = SaveGame.Capture(w);
        foreach (var b in d.Buildings) b.Low = null; // as written before buildings knew their density
        var l = SimWorld.Restore(d);
        Assert.Equal((true, 8), (l.Buildings[homes[0].Id]!.Low, l.Buildings[homes[0].Id]!.Capacity));
        Assert.Equal((false, 160), (l.Buildings[homes[1].Id]!.Low, l.Buildings[homes[1].Id]!.Capacity));
    }

    [Fact]
    public void Industry_IgnoresLeftoverLowDensityFlags()
    {
        var w = Town(low: false);
        for (var x = 46; x < 55; x++) w.LowDensity[Grid.Index(x, Y - 1)] = true; // old saves could hold this
        Thrive(w, 72000 * 6, factories: true);
        Assert.True(Of(w, ZoneType.Industrial).Max(b => b.Level) >= 2);
    }

    [Fact]
    public void UpgradeNeeds_NamesWhatIsMissing()
    {
        var w = Town(low: true);
        Thrive(w, 72000);
        var b = Of(w, ZoneType.Residential).First();
        b.Level = 1;
        b.OwnValue = 0.1f; // a shop nearby would not make up for it
        (b.LandValue, b.Sewered, b.TrashPile, b.Powered, b.Watered) = (0.3f, true, false, true, true);
        var occupants = b.Occupants;
        b.Occupants = b.Capacity;
        Assert.True(w.Demand(ZoneType.Residential) >= 0.25f);
        Assert.Equal(UpgradeNeed.LandValue, w.UpgradeNeeds(b));
        (b.LandValue, b.Sewered) = (1, false);
        Assert.Equal(UpgradeNeed.Sewage, w.UpgradeNeeds(b));
        (b.Sewered, b.Occupants) = (true, 0);
        Assert.Equal(UpgradeNeed.Full, w.UpgradeNeeds(b));
        b.Level = 3;
        Assert.Equal(UpgradeNeed.None, w.UpgradeNeeds(b));
        b.Occupants = occupants;
    }
}
