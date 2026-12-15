using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class ServicesTests
{
    private const int Day = 72000;

    private static SimWorld Town(bool sewage, bool dump)
    {
        var w = SimWorld.CreateNew(21);
        w.Budget.Money = 5_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(70, y), 4);
        w.PlaceUtility(new(60, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(62, y + 1), BuildingKind.WaterPump);
        if (sewage) w.PlaceUtility(new(64, y + 1), BuildingKind.SewagePlant);
        if (dump) w.PlaceUtility(new(66, y + 1), BuildingKind.GarbageDump);
        w.PaintZone(new(30, y - 2), new(58, y - 1), ZoneType.Residential);
        w.PaintZone(new(30, y + 1), new(56, y + 2), ZoneType.Commercial);
        return w;
    }

    private static IEnumerable<Building> Zoned(SimWorld w) => w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned })!;

    [Fact]
    public void WithoutSewage_NothingUpgrades()
    {
        var w = Town(sewage: false, dump: true);
        for (var i = 0; i < Day * 4; i++) w.Step();
        Assert.NotEmpty(Zoned(w));
        Assert.All(Zoned(w), b => Assert.Equal(1, b.Level));
        Assert.All(Zoned(w), b => Assert.False(b.Sewered));
    }

    [Fact]
    public void WithoutDump_TrashPilesUp_AndTrucksClearIt()
    {
        var w = Town(sewage: true, dump: false);
        for (var i = 0; i < Day * 5; i++) w.Step();
        Assert.Contains(Zoned(w), b => b.TrashPile);

        w.PlaceUtility(new(66, Grid.Size / 2 + 1), BuildingKind.GarbageDump);
        var sawTruck = false;
        for (var i = 0; i < Day * 2; i++)
        {
            w.Step();
            sawTruck |= w.GarbageTrucksOut > 0;
        }
        Assert.True(sawTruck);
        Assert.DoesNotContain(Zoned(w), b => b.TrashPile && b.Occupants > 0);
    }

    [Fact]
    public void BulldozingDump_RecallsItsTrucks()
    {
        var w = Town(sewage: true, dump: true);
        var y = Grid.Size / 2;
        for (var i = 0; i < Day * 3 && w.GarbageTrucksOut == 0; i++) w.Step();
        Assert.True(w.GarbageTrucksOut > 0);
        w.Bulldoze(new(66, y + 1), new(67, y + 2));
        Assert.Equal(0, w.GarbageTrucksOut);
        for (var i = 0; i < 2000; i++) w.Step();
    }

    [Fact]
    public void OldSave_WithoutGarbageFields_GetsGracePeriod()
    {
        var w = Town(sewage: true, dump: false);
        for (var i = 0; i < Day * 6; i++) w.Step();
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        var json = System.Text.Encoding.UTF8.GetString(ms.ToArray());
        json = System.Text.RegularExpressions.Regex.Replace(json, ",\"LastCollectedDay\":\\d+", "");
        json = System.Text.RegularExpressions.Regex.Replace(json, ",\"TrashPile\":(true|false)", "");
        Assert.DoesNotContain("LastCollectedDay", json);
        var l = SaveGame.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
        Assert.DoesNotContain(Zoned(l), b => b.TrashPile);
        for (var i = 0; i < Day; i++) l.Step();
        Assert.DoesNotContain(Zoned(l), b => b.TrashPile);
    }
}
