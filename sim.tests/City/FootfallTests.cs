using System.Text.Json;

namespace OpenCity.Sim.Tests.City;

/// <summary>How long people take to the shops, and how many a place can count on.</summary>
public class FootfallTests
{
    private const int Day = SimClock.TicksPerDay;
    private static readonly int Y = Grid.Size / 2;

    private static void Run(SimWorld w, int ticks)
    {
        for (var i = 0; i < ticks; i++) w.Step();
    }

    /// <summary>One long street with homes around station A and shops around station B, fifty cells apart.</summary>
    private static SimWorld LongStreet(bool metro, int shops = 84)
    {
        Int2 A = new(34, Y - 1), B = new(shops, Y - 1);
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(95, Y), 2);
        w.PlaceUtility(new(50, Y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(53, Y + 1), BuildingKind.WaterPump);
        w.PlaceUtility(new(56, Y + 1), BuildingKind.SewagePlant);
        Assert.True(w.PlaceStation(A));
        Assert.True(w.PlaceStation(B));
        if (metro) Assert.True(w.CreateMetroLine([A, B], false));
        return w;
    }

    private static int RoadBlock(int x) => SimWorld.BlockOf(Grid.Index(x, Y));

    [Fact]
    public void ShopMinutes_StationBeatsRoad_ForLongTrips()
    {
        var w = LongStreet(metro: true);
        Run(w, Day);
        int home = RoadBlock(34), shop = RoadBlock(84);
        var ride = w.ShopMinutes(home, shop, carFree: false);
        w.DeleteMetroLine(w.Metro.Lines[0].Id);
        Run(w, Day);
        var drive = w.ShopMinutes(home, shop, carFree: false);
        Assert.True(float.IsFinite(drive));
        Assert.True(ride < drive, $"ride={ride} drive={drive}");
    }

    [Fact]
    public void ShopMinutes_ANewLineCountsTheSameDay()
    {
        var w = LongStreet(metro: false);
        Run(w, SimWorld.CityStepTicks);
        var before = w.ShopMinutes(RoadBlock(34), RoadBlock(84), carFree: true);
        Assert.True(w.CreateMetroLine([new(34, Y - 1), new(84, Y - 1)], false));
        Run(w, SimWorld.CityStepTicks * 20);
        Assert.True(w.ShopMinutes(RoadBlock(34), RoadBlock(84), carFree: true) < before);
    }

    [Fact]
    public void ShopMinutes_UnreachableIsInfinite()
    {
        var w = LongStreet(metro: false);
        w.PlaceRoad(new(40, Y + 30), new(60, Y + 30), 2);
        Run(w, SimWorld.CityStepTicks);
        Assert.Equal(float.PositiveInfinity, w.ShopMinutes(RoadBlock(34), SimWorld.BlockOf(Grid.Index(50, Y + 30)), carFree: false));
        Assert.Equal(float.PositiveInfinity, w.ShopMinutes(RoadBlock(34), 0, carFree: false));
    }

    /// <summary>On a short trip the two kinds of people differ: drivers drive, the rest wait for the train.</summary>
    [Theory]
    [InlineData(true, ShopMode.Metro)]
    [InlineData(false, ShopMode.Car)]
    public void ChooseTrip_MatchesWhatStartTripDoes(bool carFree, ShopMode expected)
    {
        var w = LongStreet(metro: true, shops: 48);
        w.PaintZone(new(30, Y + 1), new(38, Y + 1), ZoneType.Residential);
        w.PaintIndustry(new(43, Y + 1), new(49, Y + 1), IndustryKind.Manufacturing);
        Run(w, Day * 2);
        var p = w.People;
        // six in the morning: everybody with a job is at home, about to choose
        var r = Enumerable.Range(0, p.Capacity).First(i => p.Alive[i] && p.Home[i] >= 0 && p.Job[i] >= 0 && Residents.CarFree(i) == carFree && p.State[i] == ResidentState.Home);
        int from = w.Buildings[p.Home[r]]!.AccessCell, to = w.Buildings[p.Job[r]]!.AccessCell;
        while (w.Clock.MinuteOfDay != p.WorkMinute[r] - 1) w.Step();
        while (w.Clock.Tick % SimClock.TicksPerGameMinute != SimClock.TicksPerGameMinute - 1) w.Step();
        var drive = Math.Max(w.Traffic.Paths.TravelSeconds(from, to), p.LastDrive[r] * 60 / (float)SimClock.CalendarPerPhysics);
        var choice = w.ChooseTrip(from, to, from, to, carFree, drive, MetroNetwork.ParkingSeconds);
        Assert.Equal(expected, choice.Mode);
        w.Step();
        Assert.Equal(ResidentState.ToWork, p.State[r]);
        Assert.Equal(choice.Mode == ShopMode.Car, p.Drives[r]);
    }

    [Fact]
    public void QueriesDoNotChangeTheCity()
    {
        SimWorld left = DemoCity.Create(5), watched = DemoCity.Create(5);
        for (var t = 0; t < Day; t++)
        {
            left.Step();
            watched.Step();
            if (t % 100 == 0) Ask(watched);
        }
        Assert.Equal(JsonSerializer.Serialize(SaveGame.Capture(left)), JsonSerializer.Serialize(SaveGame.Capture(watched)));
    }

    /// <summary>Everything the panels and maps read.</summary>
    private static void Ask(SimWorld w)
    {
        for (var block = 0; block < 1024; block += 37) w.ShopMinutes(block, RoadBlock(40), carFree: false);
        for (var cell = 0; cell < Grid.CellCount; cell += 7)
        {
            w.MallLevelAt(cell);
            w.LandBlockAt(cell);
        }
        foreach (var b in w.Buildings) if (b is not null) w.UpgradeNeeds(b);
    }

    // ---- how many customers a place can count on ----

    /// <summary>Shop land on both sides of the street between two columns.</summary>
    private static void ZoneShops(SimWorld w, int x0, int x1)
    {
        w.PaintZone(new(x0, Y - 1), new(x1, Y - 1), ZoneType.Commercial);
        w.PaintZone(new(x0, Y + 1), new(x1, Y + 1), ZoneType.Commercial);
    }

    [Fact]
    public void NoHomes_NobodyOpens()
    {
        var w = MallTown.Create(homes: 0, factories: 2);
        ZoneShops(w, 40, 50);
        Run(w, Day * 2);
        var cell = Grid.Index(45, Y - 1);
        Assert.Equal((0f, 0, IndustryBlock.Customers), (w.ExpectedCustomers(cell, 1), w.MallLevelAt(cell), w.LandBlockAt(cell)));
        Assert.Empty(w.Malls());
        // the street is gone: nothing can be said about the land any more
        w.Bulldoze(new(30, Y), new(60, Y));
        Run(w, SimWorld.CityStepTicks);
        Assert.Equal((-1, IndustryBlock.Road), (w.MallLevelAt(cell), w.LandBlockAt(cell)));
    }

    [Fact]
    public void FirstOfTheDayTakesTheCustomers()
    {
        var w = MallTown.Create(homes: 1, factories: 2);
        w.Budget.TaxC = 14; // twelve shoppers less a fifth: enough for one small mall, not for two
        ZoneShops(w, 40, 50);
        w.Prebuild(100);
        Assert.Single(w.Malls());
    }

    [Fact]
    public void OverzonedLandStaysEmpty()
    {
        var w = MallTown.Create(homes: 12, factories: 12);
        ZoneShops(w, 36, 60);
        ZoneShops(w, 70, 80);
        for (var day = 0; day < 10; day++)
        {
            foreach (var m in w.Malls()) m.Stock = 1_000_000; // no lorries yet: shelves would run dry
            Run(w, Day);
            Assert.True(w.Malls().Sum(b => CommerceSpecs.CustomersNeeded(b.Level)) <= w.Population * 0.30 * 1.2);
            Assert.DoesNotContain(w.Buildings, b => b is { Exit: ExitReason.Customers });
        }
        Assert.NotEmpty(w.Malls());
    }

    [Fact]
    public void ThoseTurnedAwayYesterday_AreCountedForOneNewcomerOnly()
    {
        var w = MallTown.Create(homes: 12, factories: 12, malls: [(34, 1)]);
        w.RunTo(2, 0); // one tiny mall for a whole town: nearly everybody stayed at home
        ZoneShops(w, 36, 60);
        w.Prebuild(100);
        Assert.InRange(w.Malls().Sum(b => CommerceSpecs.CustomersNeeded(b.Level)), w.Population * 0.30 * 0.5, w.Population * 0.30 * 1.2);
    }

    [Fact]
    public void Upgrade_LooksAtTheNextLevel()
    {
        var w = MallTown.Create(homes: 10, factories: 10, malls: [(46, 2)]);
        var mall = w.At(46);
        mall.LandValue = 1;
        mall.Occupants = mall.Capacity;
        w.LowDensity[Grid.Index(mall.Cell)] = false; // free to grow
        foreach (var b in w.Buildings) if (b is { Zone: ZoneType.Residential }) b.Occupants = 0;
        var homes = w.Buildings.Where(b => b is { Zone: ZoneType.Residential }).ToList();
        homes[0]!.Occupants = 333; // a hair under a hundred customers
        w.CountFootfall();
        Assert.Equal(UpgradeNeed.Customers, w.UpgradeNeeds(mall));
        homes[0]!.Occupants = 334;
        w.CountFootfall();
        Assert.Equal(UpgradeNeed.None, w.UpgradeNeeds(mall));
        Assert.Equal(3, w.MallLevelAt(Grid.Index(mall.Cell)));
    }

    [Fact]
    public void Estimate_TakesRivalsIntoAccount()
    {
        var w = MallTown.Create(homes: 10, factories: 10, malls: [(46, 2)]);
        var cell = Grid.Index(47, Y - 1);
        var beside = w.ExpectedCustomers(cell, 2);
        var alone = w.ExpectedCustomers(cell, 2, instead: w.At(46));
        Assert.InRange(beside, alone * 0.45f, alone * 0.55f);
        Assert.InRange(alone, w.Population * 0.28f, w.Population * 0.31f);
    }

    [Fact]
    public void MallsIgnoreTheOldDemand()
    {
        var w = MallTown.Create(homes: 2, factories: 2, malls: [(46, 1), (47, 2)]);
        w.LowDensity[Grid.Index(46, Y - 1)] = w.LowDensity[Grid.Index(47, Y - 1)] = false;
        Assert.True(w.DemandC < 0.25f);
        Assert.All(w.Malls(), b => Assert.False(w.UpgradeNeeds(b).HasFlag(UpgradeNeed.Demand)));
    }

    [Fact]
    public void HighShopTax_DrivesCustomersDown()
    {
        var w = MallTown.Create(homes: 4, factories: 4);
        var cell = Grid.Index(46, Y - 1);
        var usual = w.ExpectedCustomers(cell, 1);
        w.Budget.TaxC = 14;
        Assert.Equal(usual * 0.8f, w.ExpectedCustomers(cell, 1), 2);
        w.Budget.TaxC = 20;
        Assert.True(w.ExpectedCustomers(cell, 1) >= 0);
    }

    [Fact]
    public void EstimateIsClose()
    {
        var w = MallTown.Create(metro: true, malls: [(46, 2), (48, 2), (50, 2), (52, 3), (84, 3), (88, 2), (110, 2), (116, 3)]);
        w.RunTo(10, 0);
        var off = w.Malls().Select(b => (b.Cell.X, Guess: w.ExpectedCustomers(Grid.Index(b.Cell), b.Level, b), Real: b.RecentCustomers.Average())).ToList();
        Assert.True(off.Count(o => Math.Abs(o.Guess - o.Real) <= o.Real * 0.3) * 2 > off.Count, string.Join(" ", off.Select(o => $"{o.X}:{o.Guess:F0}/{o.Real:F0}")));
    }
}
