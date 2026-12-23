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

    /// <summary>The next morning, by noon: the share of those due who are at work, and how long they took.</summary>
    private static (float Came, float Minutes) Morning(SimWorld w)
    {
        while (w.Clock.HourOfDay >= 12) w.Step();
        while (w.Clock.HourOfDay < 12) w.Step();
        var work = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned } && b.Zone != ZoneType.Residential).ToList();
        return (work.Sum(b => b!.ArrivalsToday) / (float)work.Sum(b => b!.DueToday), work.Sum(b => b!.CommuteSumToday) / work.Sum(b => b!.CommuteCountToday));
    }

    /// <summary>In a jam many never get there, and only those who do count towards the average trip: so it goes by how many came.</summary>
    [Fact]
    public void TheSmallOne_RunsWellOnFriday_AndJamsOnSaturday()
    {
        var w = DemoSave.Load(DemoSize.Small);
        var friday = Morning(w);
        // some may be at home ill: there is no clinic
        Assert.InRange(friday.Came, 0.9f, 1);
        Assert.InRange(friday.Minutes, 1, 12);
        Assert.InRange(Morning(w).Came, 0, friday.Came - 0.1f);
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
