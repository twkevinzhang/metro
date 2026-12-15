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
        Assert.InRange(before, 0.001f, Specs.ElementaryWeight);

        Assert.True(w.PlaceUtility(FreeLot(w, 3), BuildingKind.University));
        Assert.True(w.Education > before);
        Assert.All(homes, b => Assert.True(b!.Education >= w.UniversityCover * Specs.UniversityWeight - 0.001f));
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
        Assert.True(w.PlaceUtility(new Int2(70, 90), BuildingKind.University));
        Assert.Equal(0, w.UniversityCover);
    }
}
