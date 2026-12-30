namespace OpenCity.Sim.Tests.City;

/// <summary>Malls and corner shops share commercial land; homes come in one kind and grow through three levels.</summary>
public class DensityTests
{
    private static readonly int Y = Grid.Size / 2;

    [Theory]
    [InlineData(ZoneType.Residential, false, 8, 40, 160)]
    [InlineData(ZoneType.Commercial, true, 4, 8, 14)]
    [InlineData(ZoneType.Commercial, false, 4, 20, 80)]
    public void Capacity_PerLevel(ZoneType zone, bool low, int one, int two, int three) =>
        Assert.Equal((one, two, three), (Specs.Capacity(zone, 1, low), Specs.Capacity(zone, 2, low), Specs.Capacity(zone, 3, low)));

    /// <summary>Homes and shops, small ones if low, on one street next to factories, with every utility.</summary>
    private static SimWorld Town(bool low)
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(SimWorld.HighwayX + 1, Y), new(70, Y), 4);
        w.PlaceUtility(new(60, Y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(62, Y + 1), BuildingKind.WaterPump);
        w.PlaceUtility(new(64, Y + 1), BuildingKind.SewagePlant);
        w.PlaceUtility(new(66, Y + 1), BuildingKind.GarbageDump);
        w.PaintZone(new(30, Y - 1), new(37, Y - 1), ZoneType.Residential);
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
    public void Homes_GrowIntoFlats_AndTheirCornerShopWithThem()
    {
        var w = Town(low: true);
        w.Tuning.BustleNeeded = 0; // too short a street for anything tall
        Thrive(w, 72000 * 8);
        Assert.True(Of(w, ZoneType.Residential).Max(b => b.Level) >= 2);
        // flats house the 300 people a corner shop needs to grow, on a street as short as this
        Assert.All(Of(w, ZoneType.Commercial), b => Assert.Equal((2, true), (b.Level, b.Low)));
    }

    [Fact]
    public void Homes_KnowNoDensity()
    {
        var w = Town(low: false);
        w.Prebuild(60);
        var homes = Of(w, ZoneType.Residential).ToList();
        Assert.NotEmpty(homes);
        w.PaintZone(new(30, Y - 1), new(37, Y - 1), ZoneType.Residential, low: true);
        Assert.All(homes, b => Assert.Same(b, w.BuildingOn(b.Cell)));
        Assert.All(homes, b => Assert.False(b.Low || w.LowDensity[Grid.Index(b.Cell)]));
    }

    /// <summary>Homes used to come in a low density too, of 8, 14 and 24 people.</summary>
    [Fact]
    public void OldSave_LowDensityHomes_BecomeFlats_WithEverybodyInThem()
    {
        var w = Town(low: false);
        w.Prebuild(60);
        var homes = Of(w, ZoneType.Residential).Take(4).ToList();
        var d = SaveGame.Capture(w);
        BuildingDataOf(d, homes[0]).Low = BuildingDataOf(d, homes[1]).Low = BuildingDataOf(d, homes[2]).Low = true;
        for (var k = 0; k < 4; k++) BuildingDataOf(d, homes[k]).Level = (byte)Math.Min(3, k + 1);
        foreach (var h in homes) d.LowDensity![Grid.Index(h.Cell)] = 1;
        var l = SimWorld.Restore(d);
        Assert.Equal([1, 2, 2, 3], homes.Select(h => (int)l.Buildings[h.Id]!.Level));
        Assert.All(homes, h => Assert.False(l.Buildings[h.Id]!.Low || l.LowDensity[Grid.Index(h.Cell)]));
        Assert.All(homes, h => Assert.Equal(h.Occupants, l.Buildings[h.Id]!.Occupants));
        Assert.All(homes, h => Assert.True(l.CanGrow(l.Buildings[h.Id]!) || l.Buildings[h.Id]!.Level == 3));
        Assert.Equal(w.Population, l.Population);
    }

    private static SaveGame.BuildingData BuildingDataOf(SaveGame.Data d, Building b) => d.Buildings.Single(x => x.Id == b.Id);

    [Fact]
    public void Industry_IgnoresLeftoverLowDensityFlags()
    {
        var w = Town(low: false);
        w.PaintIndustry(new(SimWorld.HighwayX + 2, Y + 1), new(SimWorld.HighwayX + 5, Y + 1), IndustryKind.Logistics); // factories without a warehouse to deliver to give up
        for (var x = 46; x < 55; x++) w.LowDensity[Grid.Index(x, Y - 1)] = true; // old saves could hold this
        Thrive(w, 72000 * 6, factories: true);
        var factories = Of(w, ZoneType.Industrial).Where(b => b.Industry == IndustryKind.Manufacturing).ToList();
        Assert.All(factories, b => Assert.True(w.LowDensity[Grid.Index(b.Cell)]));
        Assert.Contains(factories, b => b.Level >= 2);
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
