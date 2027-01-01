namespace OpenCity.Sim.Tests.City;

/// <summary>The three cities on the start screen, as the player finds them.</summary>
public class DemoSaveTests
{
    private static int Count(SimWorld w, IndustryKind k) => w.Buildings.Count(b => b is { Abandoned: false } && b.Industry == k);

    /// <summary>As the game loads it: the lights keep to their fixed round unless the player switches that off.</summary>
    private static SimWorld Load(DemoSize size)
    {
        var w = DemoSave.Load(size);
        w.Traffic.FixedSignals = true;
        return w;
    }

    [Fact]
    public void TheSmallOne_IsHandedOverOnASaturdayMorning_BeforeBetterFirmsCome()
    {
        var w = Load(DemoSize.Small);
        Assert.Equal((5, 6), (w.Clock.Weekday, (int)w.Clock.HourOfDay));
        Assert.InRange(w.Population, 15_000, 35_000);
        Assert.Equal((0, 0), (Count(w, IndustryKind.Electronics), Count(w, IndustryKind.Headquarters)));
        Assert.True(w.Budget.Money > 0);
    }

    [Theory]
    [InlineData(DemoSize.Roads)]
    [InlineData(DemoSize.Transit)]
    public void TheLargeOnes_HaveEveryKindOfIndustry(DemoSize size)
    {
        var w = Load(size);
        Assert.Equal(6, (int)w.Clock.HourOfDay);
        Assert.True(w.Population > Load(DemoSize.Small).Population);
        Assert.All(IndustrySpecs.All, k => Assert.True(Count(w, k) > 0, $"no {k}"));
        Assert.True(w.Budget.Money > 0);
    }

    /// <summary>The same city twice: one player put everything into roads, some of them elevated, the other into trains.</summary>
    [Fact]
    public void TheLargeOnes_DifferInHowPeopleGetAbout()
    {
        SimWorld roads = Load(DemoSize.Roads), transit = Load(DemoSize.Transit);
        Assert.Empty(roads.Metro.Lines);
        Assert.True(roads.Roads.Ramps.Count >= 20, $"{roads.Roads.Ramps.Count} ramps");
        Assert.Contains(roads.Roads.Arterial, a => a != 0);
        Assert.Empty(transit.Roads.Ramps);
        Assert.True(transit.Metro.Lines.Count >= 3, $"{transit.Metro.Lines.Count} metro lines");
        // for each person living there: the one on trains is the larger of the two
        static float Spaces(SimWorld w) => w.Buildings.Where(b => b is not null && Specs.IsCarPark(b.Kind)).Sum(b => w.ParkingOf(b!.Id).Spaces) / (float)w.Population;
        Assert.InRange(Spaces(transit), 0.001f, Spaces(roads) / 2);
        // no bus leaves without a depot
        Assert.All(new[] { roads, transit }, w => Assert.All(new[] { BuildingKind.BusDepot, BuildingKind.CoachTerminal }, k => Assert.Contains(w.Buildings, b => b?.Kind == k)));
    }

    [Theory]
    [InlineData(DemoSize.Small)]
    [InlineData(DemoSize.Roads)]
    [InlineData(DemoSize.Transit)]
    public void DriversNeedASpace(DemoSize size)
    {
        var w = Load(size);
        Assert.True(w.NeedsParking);
        // played when a car park had to have a straight stretch of street at its gate, and it keeps the gate it had; one lost its own to a junction
        var parks = w.Buildings.Where(b => b is not null && Specs.IsCarPark(b.Kind)).Select(b => b!).ToList();
        Assert.InRange(parks.Count(b => b.AccessCell < 0), 0, 1);
        Assert.All(parks.Where(b => b.AccessCell >= 0), b => Assert.True(w.AccessFor(b.Cell, b.Kind, b.Id) == b.AccessCell && !w.Roads.IsBend(b.AccessCell, out _, out _)));
    }

    /// <summary>Each shows off what it has earned: a landmark for each of the first two stages, and the transit city the airport and the metro on top.</summary>
    [Theory]
    [InlineData(DemoSize.Small, BuildingKind.WholesaleMarket, BuildingKind.CentralPark)]
    [InlineData(DemoSize.Roads, BuildingKind.NightMarket, BuildingKind.ConventionCenter)]
    [InlineData(DemoSize.Transit, BuildingKind.NightMarket, BuildingKind.ConventionCenter, BuildingKind.Airport)]
    public void TheyShowTheirLandmarks(DemoSize size, params BuildingKind[] landmarks)
    {
        var w = Load(size);
        Assert.All(landmarks, k => Assert.Contains(w.Buildings, b => b?.Kind == k));
    }

    /// <summary>What is left for the player are the big questions, traffic first: police, fire brigade, doctors and schools reach nearly everybody, so none of them calls for attention.</summary>
    [Theory]
    [InlineData(DemoSize.Small)]
    [InlineData(DemoSize.Roads)]
    [InlineData(DemoSize.Transit)]
    public void ServicesReachNearlyEverybody(DemoSize size)
    {
        var w = Load(size);
        Assert.All(new[] { BuildingKind.PoliceStation, BuildingKind.FireStation, BuildingKind.Clinic, BuildingKind.ElementarySchool },
            service => Assert.InRange(w.LeftOut(service), 0, CivicSpecs.LeftOutTolerated));
        Assert.DoesNotContain(w.Buildings, b => b is { Abandoned: true } or { TrashPile: true });
        // the small town has schools for its children, but not the graduates that electronics and headquarters ask for
        if (size == DemoSize.Small) Assert.True(w.Hireable(IndustryKind.Electronics) < FirmSpecs.TalentNeeded(IndustryKind.Electronics));
    }

    /// <summary>The next morning, by noon: the share of those due who are at work, and how long they took.</summary>
    private static (float Came, float Minutes) Morning(SimWorld w)
    {
        while (w.Clock.HourOfDay >= 12) w.Step();
        while (w.Clock.HourOfDay < 12) w.Step();
        var work = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned } && b.Zone != ZoneType.Residential).ToList();
        return (work.Sum(b => b!.ArrivalsToday) / (float)work.Sum(b => b!.DueToday), work.Sum(b => b!.CommuteSumToday) / work.Sum(b => b!.CommuteCountToday));
    }

    [Fact]
    public void TheSmallOne_StillRunsOnSaturday_AndJamsOnSunday()
    {
        var w = Load(DemoSize.Small);
        var saturday = Morning(w);
        Assert.InRange(saturday.Came, 0.9f, 1);
        // the works that went up on Friday night have grown, and their new staff come from out of town
        var sunday = Morning(w);
        Assert.InRange(sunday.Came, 0, saturday.Came - 0.05f);
        Assert.InRange(sunday.Minutes, saturday.Minutes * 1.3f, Specs.CommuteFailMinutes);
    }

    [Theory]
    [InlineData(DemoSize.Roads, 0.75f)]
    [InlineData(DemoSize.Transit, 0.75f)]
    public void TheLargeOnes_KeepMoving(DemoSize size, float came)
    {
        var w = Load(size);
        for (var day = 0; day < 2; day++)
        {
            var morning = Morning(w);
            Assert.InRange(morning.Came, came, 1);
            Assert.InRange(morning.Minutes, 1, 26);
        }
    }
}
