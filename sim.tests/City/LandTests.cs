namespace OpenCity.Sim.Tests.City;

/// <summary>What a plot needs before something can stand on it, why it stays empty, and what its value does to the taxes.</summary>
public class LandTests
{
    private const int Y = 80;

    private static SimWorld Town()
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(SimWorld.HighwayX + 1, Y), new(70, Y), 4);
        return w;
    }

    public static TheoryData<BuildingKind> NeedRoad => [BuildingKind.PowerPlant, BuildingKind.WaterPump, BuildingKind.SewagePlant, BuildingKind.GarbageDump,
        BuildingKind.ElementarySchool, BuildingKind.HighSchool, BuildingKind.University, BuildingKind.PoliceStation, BuildingKind.FireStation, BuildingKind.Clinic];

    [Theory]
    [MemberData(nameof(NeedRoad))]
    public void Building_NeedsARoadBesideIt(BuildingKind kind)
    {
        var w = Town();
        var money = w.Budget.Money;
        Assert.False(w.CanPlace(new(40, Y + 2), kind));
        Assert.False(w.PlaceUtility(new(40, Y + 2), kind));
        Assert.Equal(money, w.Budget.Money);
        Assert.True(w.CanPlace(new(40, Y + 1), kind));
        Assert.True(w.PlaceUtility(new(40, Y + 1), kind));
    }

    [Theory]
    [InlineData(BuildingKind.SmallPark)]
    [InlineData(BuildingKind.LargePark)]
    [InlineData(BuildingKind.Playground)]
    [InlineData(BuildingKind.SportsPark)]
    [InlineData(BuildingKind.AmusementPark)]
    public void Park_MayStandAwayFromRoads(BuildingKind kind)
    {
        var w = Town();
        Assert.True(w.PlaceUtility(new(40, Y + 5), kind));
        var moved = w.BuildingOn(new Int2(40, Y + 5))!;
        Assert.True(w.CanMove(moved.Id, new(50, Y + 8)));
    }

    [Fact]
    public void StationAndMove_NeedARoadToo()
    {
        var w = Town();
        Assert.False(w.PlaceStation(new(40, Y + 2)));
        Assert.True(w.PlaceStation(new(40, Y + 1)));
        var station = w.BuildingOn(new Int2(40, Y + 1))!;
        Assert.False(w.CanMove(station.Id, new(50, Y + 2)));
        Assert.True(w.CanMove(station.Id, new(50, Y + 1)));
        // a cell away from it: the highway is no street to open onto
        Assert.True(w.CanPlace(new(SimWorld.HighwayX - 2, 20), BuildingKind.SmallPark));
        Assert.False(w.CanPlace(new(SimWorld.HighwayX - 2, 20), BuildingKind.MetroStation));
    }

    [Fact]
    public void EmptyLand_SaysWhatKeepsItEmpty()
    {
        var w = Town();
        w.PaintIndustry(new(40, Y + 1), new(43, Y + 1), IndustryKind.Headquarters);
        w.PaintIndustry(new(50, Y + 1), new(52, Y + 1), IndustryKind.Manufacturing);
        w.PaintZone(new(55, Y + 1), new(57, Y + 3), ZoneType.Residential, false);
        Assert.Equal(IndustryBlock.Education, w.LandBlockAt(Grid.Index(41, Y + 1)));
        Assert.Equal(IndustryBlock.None, w.LandBlockAt(Grid.Index(51, Y + 1)));
        Assert.Equal(IndustryBlock.None, w.LandBlockAt(Grid.Index(56, Y + 1)));
        Assert.Equal(IndustryBlock.Road, w.LandBlockAt(Grid.Index(56, Y + 2)));
        Assert.Equal(IndustryBlock.None, w.LandBlockAt(Grid.Index(60, Y + 5)));

        // one mark per stretch of land with the same fault, on a cell of it
        var blocks = w.BlockedLand();
        Assert.Equal(2, blocks.Count);
        Assert.Contains(blocks, b => b.Why == IndustryBlock.Education && b.Cell.Y == Y + 1 && b.Cell.X is >= 40 and <= 43);
        Assert.Contains(blocks, b => b.Why == IndustryBlock.Road && b.Cell.Y is Y + 2 or Y + 3 && b.Cell.X is >= 55 and <= 57);
    }

    [Fact]
    public void EmptyLand_SaysWhatPipesAndWiresWouldReachIt()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 1_000_000;
        w.PlaceRoad(new(60, 80), new(90, 80), 2);
        w.PlaceUtility(new(62, 81), BuildingKind.PowerPlant);
        Assert.Equal((true, false, false), w.SuppliesAt(new Int2(80, 79)));
        w.PlaceUtility(new(66, 81), BuildingKind.SewagePlant);
        // it stands still until it has water as well
        Assert.Equal((true, false, false), w.SuppliesAt(new Int2(80, 79)));
        w.PlaceUtility(new(70, 81), BuildingKind.WaterPump);
        Assert.Equal((true, true, true), w.SuppliesAt(new Int2(80, 79)));
        Assert.Equal((false, false, false), w.SuppliesAt(new Int2(80, 70)));
    }

    [Fact]
    public void Tax_IsTheSameWhereverABuildingStands()
    {
        var w = Town();
        w.PlaceUtility(new(40, Y + 1), BuildingKind.GarbageDump);
        w.PlaceUtility(new(60, Y + 1), BuildingKind.LargePark);
        foreach (var (zone, industry) in new[] { (ZoneType.Residential, IndustryKind.None), (ZoneType.Commercial, IndustryKind.None), (ZoneType.Industrial, IndustryKind.Headquarters) })
        {
            long At(int x) => w.TaxOf(new Building { Id = 0, Cell = new(x, Y - 1), Kind = BuildingKind.Zoned, Zone = zone, Industry = industry, Occupants = 1000, ArrivalsToday = 1000 });
            Assert.True(At(40) > 0);
            Assert.Equal(At(40), At(60));
        }
    }

    [Fact]
    public void DemoCity_KeepsEverythingItPlaces()
    {
        var w = DemoCity.Create(42, 40);
        // left out of the town on purpose, as many tests and the bench are measured against it: built here instead, along a street in its east half
        var (x, y) = (DemoCity.WestX + 31, Grid.Size / 2 - 20 + 6);
        (BuildingKind Kind, Int2 At)[] leftOut = [(BuildingKind.CoachTerminal, new(x, y)), (BuildingKind.CarPark, new(x + 5, y)), (BuildingKind.ParkingGarage, new(x, y + 5))];
        // a service point needs a walking street and a landmark has to be earned, see WalkwayTests and SignatureTests
        var missing = Enum.GetValues<BuildingKind>().Where(k => k is not (BuildingKind.Zoned or BuildingKind.MetroPortal or BuildingKind.ServicePoint) && !Specs.IsSignature(k) && !w.Buildings.Any(b => b?.Kind == k));
        Assert.Equal(leftOut.Select(l => l.Kind), missing);

        w.Budget.Money = 1_000_000;
        foreach (var (kind, at) in leftOut)
        {
            Assert.Equal(Obstacle.None, w.WhyNoLot(at, kind));
            Assert.True(w.PlaceUtility(at, kind));
            Assert.Equal(kind, w.BuildingOn(at)?.Kind);
        }
        Assert.All(w.Buildings.Where(b => b is not null && b.Kind != BuildingKind.Zoned && !Specs.IsPark(b.Kind)), b => Assert.True(b!.AccessCell >= 0));
    }
}
