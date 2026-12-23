namespace OpenCity.Sim.Tests;

public class CoverageTests
{
    [Theory]
    [InlineData(BuildingKind.SmallPark, 1, 3, 0.14f)]
    [InlineData(BuildingKind.LargePark, 2, 6, 0.24f)]
    [InlineData(BuildingKind.Playground, 1, 4, 0.16f)]
    [InlineData(BuildingKind.SportsPark, 2, 7, 0.18f)]
    [InlineData(BuildingKind.AmusementPark, 3, 10, 0.20f)]
    public void Park_LiftsLandAround_FadingWithDistance(BuildingKind kind, int size, int radius, float bonus)
    {
        var t = new Town();
        t.Add(kind, 70, size: size, access: -1); // parks need no road
        t.LookOver();
        var lift = t.Civic.Coverage.ParkBonus;
        var next = lift[Grid.Index(70 + size, 81)];
        var far = lift[Grid.Index(70 + size - 1 + radius, 81)];
        Assert.InRange(next, bonus * 0.7f, bonus);
        Assert.InRange(far, 0.01f, bonus * 0.7f);
        Assert.Equal(0, lift[Grid.Index(70 + size + radius + 2, 81)]);
        Assert.Equal(next, t.Civic.Coverage.PlaceLift[Grid.Index(70 + size, 81)]);
        Assert.Equal([0], t.Civic.Coverage.Parks);

        t.Remove(0);
        t.LookOver();
        Assert.Equal(0, t.Civic.Coverage.ParkBonus[Grid.Index(70 + size, 81)]);
        Assert.Empty(t.Civic.Coverage.Parks);
    }

    [Fact]
    public void ManyServicesAndDumps_AddUpToALimit()
    {
        var t = new Town();
        for (var i = 0; i < 8; i++) t.Add(BuildingKind.LargePark, 60 + i, 84);
        for (var i = 0; i < 8; i++) t.Add(BuildingKind.ElementarySchool, 60 + i, 86);
        for (var i = 0; i < 8; i++) t.Add(BuildingKind.GarbageDump, 100 + i, 84);
        t.LookOver();
        Assert.Equal(0.6f, t.Civic.Coverage.PlaceLift[Grid.Index(64, 85)]);
        Assert.Equal(-0.25f, t.Civic.Coverage.PlaceLift[Grid.Index(104, 85)]);
    }

    [Fact]
    public void ParksAround_CountAsTheBestTwo()
    {
        float At(params (BuildingKind kind, int x)[] parks)
        {
            var t = new Town();
            foreach (var (kind, x) in parks) t.Add(kind, x, access: -1);
            t.LookOver();
            Assert.Equal(t.Civic.Coverage.ParkBonus[Grid.Index(71, 81)], t.Civic.Coverage.PlaceLift[Grid.Index(71, 81)], 4);
            return t.Civic.Coverage.ParkBonus[Grid.Index(71, 81)];
        }
        var one = At((BuildingKind.SmallPark, 70));
        var two = At((BuildingKind.SmallPark, 70), (BuildingKind.SmallPark, 72));
        Assert.Equal(one * 2, two, 4);
        // a third that is no better than the two there are adds nothing
        Assert.Equal(two, At((BuildingKind.SmallPark, 70), (BuildingKind.SmallPark, 72), (BuildingKind.SmallPark, 69)), 4);
        // a better one takes the place of the worse of the two
        var better = At((BuildingKind.SmallPark, 70), (BuildingKind.SmallPark, 72), (BuildingKind.Playground, 73));
        Assert.True(better > two);
        Assert.Equal(At((BuildingKind.SmallPark, 70), (BuildingKind.Playground, 73)), better, 4);
    }

    [Fact]
    public void ParkNear_IsTheParksOwnReach()
    {
        var t = new Town();
        t.Add(BuildingKind.Playground, 70, access: -1);
        t.LookOver();
        Assert.True(t.Civic.Coverage.ParkNear(new Int2(74, 81)));
        Assert.False(t.Civic.Coverage.ParkNear(new Int2(76, 81)));
        Assert.False(t.Civic.Coverage.ParkNear(new Int2(-1, 81)));
    }

    [Fact]
    public void Schools_EducateHomesInReach_AsFarAsSeatsGo()
    {
        var t = new Town { People = new(12_000, 12_000, 0, 0) };
        t.Add(BuildingKind.ElementarySchool, 60, size: 2);
        int near = t.AddHome(65, occupants: 30), far = t.AddHome(100, occupants: 10);
        t.LookOver();
        // 600 seats for 1,200 pupils
        Assert.Equal(0.5f, t.Civic.Coverage.ElementaryCover, 5);
        Assert.Equal(0.5f * 0.4f, t.States[near]!.Education, 5);
        Assert.Equal(0, t.States[far]!.Education);
        Assert.Equal(0.2f * 30 / 40, t.Civic.Coverage.Education, 5);
        Assert.True(t.Civic.Coverage.ElementaryNear(new(65, 81)));
        Assert.False(t.Civic.Coverage.HighSchoolNear(new(65, 81)));

        t.Add(BuildingKind.University, 110, size: 3); // serves the whole city: 2,500 seats for 600 students
        t.LookOver();
        Assert.Equal(1, t.Civic.Coverage.UniversityCover);
        Assert.Equal(0.25f, t.States[far]!.Education, 5);
        Assert.Equal(0.45f, t.States[near]!.Education, 5);
    }

    [Theory]
    [InlineData(BuildingKind.ElementarySchool)]
    [InlineData(BuildingKind.University)]
    [InlineData(BuildingKind.PoliceStation)]
    [InlineData(BuildingKind.FireStation)]
    [InlineData(BuildingKind.Clinic)]
    public void Service_WithoutARoad_DoesNotOpen(BuildingKind kind)
    {
        var t = new Town();
        var id = t.Add(kind, 60, size: 2, access: -1);
        t.LookOver();
        Assert.Equal((0, 0), Cover(t));
        Assert.Equal(0, t.Civic.Coverage.PlaceLift[Grid.Index(62, 81)]);

        t.SetAccess(id, Town.Street(60));
        t.LookOver();
        Assert.NotEqual((0, 0), Cover(t));
        Assert.True(t.Civic.Coverage.PlaceLift[Grid.Index(62, 81)] > 0);

        static (float, float) Cover(Town t)
        {
            var c = t.Civic.Coverage;
            return (c.ElementaryCover + c.UniversityCover, c.Police.Cover + c.Fire.Cover + c.Clinic.Cover);
        }
    }

    [Fact]
    public void Stations_ReachTheirSurroundings_AsFarAsTheirStaffGoes()
    {
        var t = new Town { People = new(1, 16_000, 0, 0) }; // everybody counts, not only who lives here
        t.Add(BuildingKind.PoliceStation, 60, size: 2);
        t.LookOver();
        Assert.Equal(0.5f, t.Civic.Coverage.Police.At(new Int2(61 + 14, 81)));
        Assert.Equal(0, t.Civic.Coverage.Police.At(new Int2(61 + 16, 81)));
        Assert.Equal(0, t.Civic.Coverage.Police.At(new Int2(-1, 81)));
        Assert.Equal(0, t.Civic.Coverage.Fire.At(new Int2(61, 81)));
    }

    [Theory]
    [InlineData(1_999, false)]
    [InlineData(2_000, true)]
    public void OnlyTowns_HaveCrimeAndFireRisk(int population, bool town)
    {
        var t = new Town { People = new(population, population, 0, 0) };
        var home = t.AddHome(70);
        t.States[home]!.Crime = t.States[home]!.FireRisk = 0.9f; // from a time when the place was larger
        t.LookOver();
        Assert.Equal(town, CivicServices.IsTown(population));
        // 0.25 + 0.35 * (1 - 0.5) + 0.15 without a school; 0.35 for a building of level 1
        Assert.Equal(town ? 0.575f : 0, t.States[home]!.Crime, 5);
        Assert.Equal(town ? 0.35f : 0, t.States[home]!.FireRisk, 5);
        // a village does not miss its clinic
        Assert.Equal(town ? 0.6f : 0.9f, t.States[home]!.Health, 5);
    }

    [Fact]
    public void Gap_IsWhatCrimeFireAndPoorHealthCost_AndOnlyHomesMindHealth()
    {
        var state = new CivicState { Crime = 0.5f, FireRisk = 0.4f, Health = 0.6f };
        Assert.Equal(0.05f + 0.052f + 0.06f, CivicServices.LandGap(state, ZoneType.Residential), 5);
        Assert.Equal(0.05f + 0.052f, CivicServices.LandGap(state, ZoneType.Commercial), 5);
    }
}
