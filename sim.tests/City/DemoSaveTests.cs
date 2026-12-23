namespace OpenCity.Sim.Tests.City;

/// <summary>The two cities on the start screen, as the player finds them.</summary>
public class DemoSaveTests
{
    private static int Count(SimWorld w, IndustryKind k) => w.Buildings.Count(b => b is { Abandoned: false } && b.Industry == k);

    [Fact]
    public void TheSmallOne_IsHandedOverOnAFridayMorning_BeforeBetterFirmsCome()
    {
        var w = DemoSave.Load(DemoSize.Small);
        Assert.Equal((4, 6), (w.Clock.Weekday, (int)w.Clock.HourOfDay));
        Assert.InRange(w.Population, 15_000, 35_000);
        Assert.Equal((0, 0), (Count(w, IndustryKind.Electronics), Count(w, IndustryKind.Headquarters)));
        Assert.True(w.Budget.Money > 0);
    }

    [Fact]
    public void TheLargeOne_HasEveryKindOfIndustry()
    {
        var w = DemoSave.Load(DemoSize.Large);
        Assert.Equal(6, (int)w.Clock.HourOfDay);
        Assert.True(w.Population > DemoSave.Load(DemoSize.Small).Population);
        Assert.All(IndustrySpecs.All, k => Assert.True(Count(w, k) > 0, $"no {k}"));
        Assert.True(w.Budget.Money > 0);
    }

    /// <summary>What is left for the player are the big questions, traffic first: police, fire brigade, doctors and schools reach nearly everybody, so none of them calls for attention.</summary>
    [Theory]
    [InlineData(DemoSize.Small)]
    [InlineData(DemoSize.Large)]
    public void ServicesReachNearlyEverybody(DemoSize size)
    {
        var w = DemoSave.Load(size);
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
    public void TheSmallOne_RunsWellOnFriday_AndStartsToJamOnSaturday()
    {
        var w = DemoSave.Load(DemoSize.Small);
        var friday = Morning(w);
        Assert.InRange(friday.Came, 0.95f, 1);
        Assert.InRange(friday.Minutes, 1, 10);
        // the works that went up on Thursday night grew overnight, and their new staff come from out of town through the one way in
        var saturday = Morning(w);
        Assert.InRange(saturday.Minutes, friday.Minutes * 2, 90);
        Assert.InRange(saturday.Came, 0, friday.Came - 0.03f);
    }

    [Fact]
    public void TheLargeOne_KeepsMoving()
    {
        var w = DemoSave.Load(DemoSize.Large);
        for (var day = 0; day < 2; day++)
        {
            var (came, minutes) = Morning(w);
            Assert.InRange(came, 0.95f, 1);
            Assert.InRange(minutes, 1, 26);
        }
    }
}
