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

    /// <summary>The same city twice: one player put everything into roads, the other into buses and trains.</summary>
    [Fact]
    public void TheLargeOnes_DifferInHowPeopleGetAbout()
    {
        SimWorld roads = Load(DemoSize.Roads), transit = Load(DemoSize.Transit);
        Assert.Equal((0, 0), (roads.Metro.Lines.Count, roads.Buses.Lines.Count));
        Assert.True(transit.Metro.Lines.Count >= 3, $"{transit.Metro.Lines.Count} metro lines");
        Assert.InRange(transit.Population, roads.Population * 0.9, roads.Population * 1.1);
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
        // the works that went up on Thursday night have grown, and their new staff come from out of town
        var sunday = Morning(w);
        Assert.InRange(sunday.Came, 0, saturday.Came - 0.05f);
        Assert.InRange(sunday.Minutes, saturday.Minutes * 1.5f, Specs.CommuteFailMinutes);
    }

    [Theory]
    [InlineData(DemoSize.Roads, 0.85f)]
    [InlineData(DemoSize.Transit, 0.93f)]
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
