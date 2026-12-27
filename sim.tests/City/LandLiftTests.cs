using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

/// <summary>What placed buildings do to the value of the land around them.</summary>
public class LandLiftTests
{
    private static SimWorld World(params Int2[] beside)
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 5_000_000;
        foreach (var c in beside) StreetAbove(w, c);
        return w;
    }

    /// <summary>A scrap of street north of a lot, out of the way of the big ones.</summary>
    private static void StreetAbove(SimWorld w, Int2 lot) => Assert.True(w.PlaceRoad(lot + new Int2(0, -1), lot + new Int2(1, -1), 2));

    [Theory]
    [InlineData(BuildingKind.SmallPark, 1)]
    [InlineData(BuildingKind.LargePark, 1)]
    [InlineData(BuildingKind.Playground, 1)]
    [InlineData(BuildingKind.SportsPark, 1)]
    [InlineData(BuildingKind.AmusementPark, 1)]
    [InlineData(BuildingKind.ElementarySchool, 1)]
    [InlineData(BuildingKind.HighSchool, 1)]
    [InlineData(BuildingKind.University, 1)]
    [InlineData(BuildingKind.PoliceStation, 1)]
    [InlineData(BuildingKind.FireStation, 1)]
    [InlineData(BuildingKind.Clinic, 1)]
    [InlineData(BuildingKind.CarPark, 1)]
    [InlineData(BuildingKind.ParkingGarage, 1)]
    [InlineData(BuildingKind.WaterPump, 0)]
    [InlineData(BuildingKind.PowerPlant, -1)]
    [InlineData(BuildingKind.SewagePlant, -1)]
    [InlineData(BuildingKind.GarbageDump, -1)]
    public void APlacedBuilding_ChangesTheLandAround_UntilItIsGone(BuildingKind kind, int way)
    {
        Int2 at = new(60, 60), by = new(59, 60);
        var w = World(at);
        Assert.Equal(0f, w.LandLiftAt(by));
        Assert.True(w.PlaceUtility(at, kind));
        w.LightUp();
        var lift = w.LandLiftAt(by);
        Assert.Equal(way, Math.Sign(lift));
        // enough to see on the map: a tenth of the whole scale next door
        if (way != 0) Assert.True(Math.Abs(lift) >= 0.07f, $"{kind}: {lift}");
        Assert.Equal(way, Math.Sign(Specs.LandEffect(kind).Value));
        Assert.Equal(IndustrySpecs.BareLandValue + lift, w.LandValueAt(Grid.Index(by)), 3);
        Assert.True(w.Bulldoze(at, at));
        Assert.Equal(0f, w.LandLiftAt(by));
    }

    [Fact]
    public void TheLift_FadesWithDistance_AndDoesNotPileUpWithoutLimit()
    {
        Int2 at = new(60, 60), second = new(64, 60);
        var w = World(at, second);
        w.PlaceUtility(at, BuildingKind.Clinic);
        w.LightUp();
        var near = w.LandLiftAt(new(59, 60));
        Assert.InRange(w.LandLiftAt(new(55, 60)), 0.01f, near - 0.01f);
        Assert.Equal(0f, w.LandLiftAt(new(40, 60)));
        // a second one of the same kind adds its own share
        w.PlaceUtility(second, BuildingKind.Clinic);
        w.LightUp();
        Assert.InRange(w.LandLiftAt(new(59, 60)), near + 0.02f, near * 2);

        var kinds = new[] { BuildingKind.ElementarySchool, BuildingKind.HighSchool, BuildingKind.University, BuildingKind.PoliceStation, BuildingKind.FireStation, BuildingKind.LargePark };
        for (var i = 0; i < kinds.Length; i++)
        {
            Int2 spot = new(54 + i * 4, 66);
            StreetAbove(w, spot);
            Assert.True(w.PlaceUtility(spot, kinds[i]), kinds[i].ToString());
        }
        Assert.True(w.PlaceUtility(new(62, 63), BuildingKind.SmallPark));
        w.LightUp();
        Assert.Equal(Specs.LandLiftMax, w.LandLiftAt(new(62, 64)), 3);
    }

    [Fact]
    public void FourSmallParks_AreWorthTheBestTwoOfThem()
    {
        Int2 mid = new(60, 60);
        Int2[] parks = [new(59, 60), new(61, 60), new(60, 59), new(60, 61)];
        var w = World();
        var sum = 0f;
        foreach (var p in parks)
        {
            Assert.True(w.PlaceUtility(p, BuildingKind.SmallPark));
            sum += w.LandLiftAt(mid) - sum;
        }
        var one = World();
        one.PlaceUtility(parks[0], BuildingKind.SmallPark);
        Assert.Equal(2 * one.LandLiftAt(mid), sum, 3);
        Assert.Equal(2 * one.ParkBonusAt(mid), w.ParkBonusAt(mid), 3);
        Assert.True(sum < Specs.LandLiftMax);
    }

    private static (SimWorld w, Building home) Village()
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(60, y), 2);
        w.PlaceUtility(new(57, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(59, y + 1), BuildingKind.WaterPump);
        w.PaintZone(new(30, y - 1), new(34, y - 1), ZoneType.Residential);
        for (var i = 0; i < 30000 && !w.Buildings.Exists(b => b is { Zone: ZoneType.Residential }); i++) w.Step();
        return (w, w.Buildings.First(b => b is { Zone: ZoneType.Residential })!);
    }

    [Fact]
    public void StandingBuildings_FeelItAtOnce_AndASaveKeepsIt()
    {
        var (w, home) = Village();
        var before = home.LandValue;
        var dump = new Int2(home.Cell.X, Grid.Size / 2 + 1);
        Assert.True(w.PlaceUtility(dump, BuildingKind.GarbageDump));
        Assert.Equal(before + w.LandLiftAt(home.Cell), home.LandValue, 3);
        Assert.True(home.LandValue < before - 0.08f);
        var loaded = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal(home.LandValue, loaded.Buildings[home.Id]!.LandValue, 3);
        w.Bulldoze(dump, dump);
        Assert.Equal(before, home.LandValue, 3);
    }

    [Fact]
    public void AnAwfulCommute_DoesNotSwallowThePark()
    {
        var (w, home) = Village();
        Assert.True(w.PlaceUtility(new(home.Cell.X, Grid.Size / 2 + 1), BuildingKind.SmallPark));
        for (var day = 0; day < 8; day++)
        {
            var today = w.Clock.Day;
            while (w.Clock.Day == today)
            {
                (home.CommuteSumToday, home.CommuteCountToday) = (1500, 10);
                home.BadDays = 0;
                w.Step();
            }
        }
        Assert.Equal(0.1f + w.LandLiftAt(home.Cell), home.LandValue, 2);
    }
}
