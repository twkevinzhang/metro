using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class CivicTests
{
    private static SimWorld Street()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(new Int2(50, 80), new Int2(110, 80), 2));
        return w;
    }

    /// <summary>Top-left cell of a free square lot touching a road, somewhere in the built-up area.</summary>
    private static Int2 FreeLot(SimWorld w, int size)
    {
        for (var y = 60; y < 100; y++)
        for (var x = 60; x < 100; x++)
        {
            var ok = true;
            for (var dy = 0; dy < size && ok; dy++)
            for (var dx = 0; dx < size && ok; dx++)
            {
                var i = Grid.Index(x + dx, y + dy);
                ok = w.Roads.Lanes[i] == 0 && !w.Water[i] && (w.BuildingAt[i] < 0 || w.Buildings[w.BuildingAt[i]]!.Kind == BuildingKind.Zoned);
            }
            if (ok && w.Roads.IsRoad(new Int2(x, y - 1))) return new Int2(x, y);
        }
        throw new InvalidOperationException("no free lot");
    }

    [Fact]
    public void Park_LiftsLandValueAround_FadingWithDistance()
    {
        var w = Street();
        Assert.True(w.PlaceUtility(new Int2(60, 81), BuildingKind.LargePark));
        Assert.True(w.PlaceUtility(new Int2(100, 81), BuildingKind.SmallPark));
        var next = w.ParkBonusAt(new Int2(62, 81));
        var far = w.ParkBonusAt(new Int2(61 + Specs.LargeParkRadius, 81));
        Assert.InRange(next, Specs.LargeParkBonus * 0.7f, Specs.LargeParkBonus);
        Assert.InRange(far, 0.01f, next - 0.01f);
        Assert.Equal(0, w.ParkBonusAt(new Int2(80, 81)));
        Assert.InRange(w.ParkBonusAt(new Int2(101, 81)), 0.01f, Specs.SmallParkBonus);
        Assert.True(w.ParkBonusAt(new Int2(101, 81)) < next);

        Assert.True(w.Bulldoze(new Int2(60, 81), new Int2(60, 81)));
        Assert.Equal(0, w.ParkBonusAt(new Int2(62, 81)));
    }

    [Fact]
    public void University_TakesANineCellLot()
    {
        var w = Street();
        Assert.True(w.PlaceUtility(new Int2(70, 81), BuildingKind.University));
        var id = w.BuildingAt[Grid.Index(70, 81)];
        Assert.Equal(3, w.Buildings[id]!.Size);
        Assert.Equal(id, w.BuildingAt[Grid.Index(72, 83)]);
        Assert.Equal(-1, w.BuildingAt[Grid.Index(73, 81)]);
        Assert.False(w.PlaceUtility(new Int2(72, 83), BuildingKind.SmallPark));
        Assert.True(w.Buildings[id]!.AccessCell >= 0);
    }

    [Fact]
    public void Schools_EducateHomesInReach_AsFarAsSeatsGo()
    {
        var w = DemoCity.Create(3);
        w.Prebuild(600);
        w.Budget.Money = 1_000_000;
        // start from a town with no schools at all
        foreach (var b in w.Buildings.ToArray())
            if (b is { Kind: BuildingKind.ElementarySchool or BuildingKind.HighSchool or BuildingKind.University }) w.Bulldoze(b.Cell, b.Cell);
        w.RecomputeCivic();
        Assert.Equal(0, w.Education);

        var lot = FreeLot(w, 2);
        Assert.True(w.PlaceUtility(lot, BuildingKind.ElementarySchool));
        Assert.InRange(w.ElementaryCover, 0.01f, 1f);
        Assert.Equal(0, w.HighSchoolCover);
        var homes = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential }).ToList();
        var near = homes.First(b => w.ElementaryNear(b!.Cell))!;
        Assert.Equal(w.ElementaryCover * Specs.ElementaryWeight, near.Education, 3);
        Assert.Contains(homes, b => !w.ElementaryNear(b!.Cell) && b.Education == 0);
        var before = w.Education;
        // how much of the town lives near the one school depends on where the first free lot is
        Assert.InRange(before, 0.0001f, Specs.ElementaryWeight);

        Assert.True(w.PlaceUtility(FreeLot(w, 3), BuildingKind.University));
        Assert.True(w.Education > before);
        // the campus may have taken the place of a few homes
        Assert.All(homes.Where(b => w.Buildings[b!.Id] == b), b => Assert.True(b!.Education >= w.UniversityCover * Specs.UniversityWeight - 0.001f));
    }

    [Fact]
    public void Services_CoverTheirSurroundings_AndOnlyTownsMissThem()
    {
        var w = DemoCity.Create(3);
        w.Prebuild(600);
        w.RecomputeCivic();
        Assert.True(w.NeedsServices);
        Assert.InRange(w.PoliceCover, 0.2f, 1f);
        var homes = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential }).ToList();
        var served = homes.First(b => w.PoliceAt(b!.Cell) > 0 && w.FireAt(b.Cell) > 0 && w.ClinicAt(b.Cell) > 0)!;
        var unserved = homes.First(b => w.PoliceAt(b!.Cell) == 0 && w.FireAt(b.Cell) == 0 && w.ClinicAt(b.Cell) == 0)!;
        Assert.True(unserved.Crime > 0);
        Assert.Equal(Specs.CrimeLandValue * unserved.Crime + Specs.FireLandValue * unserved.FireRisk + Specs.HealthLandValue * (1 - unserved.Health), w.ServiceGap(unserved), 3);
        // about what a missing fire station and clinic used to cost: 0.05 + 0.06
        Assert.InRange(w.ServiceGap(unserved) - Specs.CrimeLandValue * unserved.Crime, 0.08f, 0.16f);
        Assert.True(w.ServiceGap(served) < w.ServiceGap(unserved));

        var village = Street();
        Assert.False(village.NeedsServices);
    }

    [Fact]
    public void School_WithoutARoad_DoesNotOpen()
    {
        var w = Street();
        Int2 lane = new(70, 89), end = new(71, 89);
        Assert.True(w.PlaceRoad(lane, end, 2));
        Assert.True(w.PlaceUtility(new Int2(70, 90), BuildingKind.University));
        w.Bulldoze(lane, end);
        Assert.Equal(-1, w.BuildingOn(new Int2(70, 90))!.AccessCell);
        Assert.Equal(0, w.UniversityCover);
    }

    private static SimWorld WithStations()
    {
        var w = SimWorld.CreateNew(3);
        w.Budget.Money = 5_000_000;
        w.StreetBy(new(40, 50), new(60, 50));
        Assert.True(w.PlaceStation(new(40, 50)));
        Assert.True(w.PlaceStation(new(60, 50)));
        return w;
    }

    [Fact]
    public void ServedStation_LiftsLandWithinWalkingDistance_UntilItsLineIsGone()
    {
        var w = WithStations();
        Assert.Equal(0f, w.StationBonusAt(new(41, 50)));
        Assert.True(w.CreateMetroLine([new(40, 50), new(60, 50)], false));
        Assert.Equal(MetroNetwork.StationLandBonus, w.StationBonusAt(new(40 + MetroNetwork.WalkRadiusCells, 50)), 3);
        Assert.Equal(0f, w.StationBonusAt(new(41 + MetroNetwork.WalkRadiusCells, 50)));
        Assert.Equal(IndustrySpecs.BareLandValue + MetroNetwork.StationLandBonus, w.LandValueAt(Grid.Index(44, 50)), 2);
        Assert.Equal(MetroNetwork.StationLandBonus, SimWorld.Restore(SaveGame.Capture(w)).StationBonusAt(new(46, 50)), 3);
        w.DeleteMetroLine(w.Metro.Lines[0].Id);
        Assert.Equal(0f, w.StationBonusAt(new(41, 50)));
    }

    [Fact]
    public void ServedStation_RaisesTheValueOfHomesAndFactoriesNearby()
    {
        // the same street twice, with stations at its ends: one town's stations are on a line
        var served = Town(line: true);
        var plain = Town(line: false);
        foreach (var zone in new[] { ZoneType.Residential, ZoneType.Industrial })
            Assert.True(Value(served, zone) > Value(plain, zone) + 0.03f, $"{zone}: {Value(served, zone)} vs {Value(plain, zone)}");

        static float Value(SimWorld w, ZoneType zone) =>
            w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone == zone).Average(b => b!.LandValue);

        static SimWorld Town(bool line)
        {
            var w = SimWorld.CreateNew(7);
            w.Budget.Money = 5_000_000;
            var y = Grid.Size / 2;
            w.PlaceRoad(new(SimWorld.StreetEndX, y), new(60, y), 2);
            w.PlaceUtility(new(45, y + 1), BuildingKind.PowerPlant);
            w.PlaceUtility(new(47, y + 1), BuildingKind.WaterPump);
            w.PaintZone(new(30, y - 1), new(34, y - 1), ZoneType.Residential);
            w.PaintZone(new(36, y - 1), new(40, y - 1), ZoneType.Industrial);
            w.PlaceStation(new(31, y + 1));
            w.PlaceStation(new(39, y + 1));
            if (line) w.ConnectMetro(new(31, y + 1), new(39, y + 1));
            for (var i = 0; i < 72000 * 2 - 18000 - 10; i++) w.Step();
            // an ordinary day in both towns: with everyone at work in minutes, land would be at its maximum either way
            Assert.Equal(1, w.Clock.Day);
            foreach (var b in w.Buildings)
            {
                if (b is not { Kind: BuildingKind.Zoned }) continue;
                if (b.Zone == ZoneType.Residential) (b.CommuteSumToday, b.CommuteCountToday) = (400, 10);
                else (b.DueToday, b.ArrivalsToday) = (10, 6);
            }
            for (var i = 0; i < 20; i++) w.Step();
            Assert.Equal(2, w.Clock.Day);
            return w;
        }
    }
}
