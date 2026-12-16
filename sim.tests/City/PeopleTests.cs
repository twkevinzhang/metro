using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

/// <summary>What the money and people maps read.</summary>
public class PeopleTests
{
    private static void Run(SimWorld w, double hour)
    {
        var tick = (long)((hour * 3600 - SimClock.StartCalendarSeconds) / SimClock.CalendarPerTick);
        while (w.Clock.Tick < tick) w.Step();
    }

    [Fact]
    public void CountPeople_FindsThemAtHomeByNight_AtWorkByDay()
    {
        var w = DemoCity.Create(3);
        w.Prebuild(20);
        int[] inside = [], jobless = [];
        w.CountPeople(ref inside, ref jobless);
        int In(ZoneType z) => w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned } && b.Zone == z).Sum(b => inside[b!.Id]);
        int Living() => w.Buildings.Where(b => b is { Zone: ZoneType.Residential }).Sum(b => b!.Occupants);
        Assert.Equal(Living(), In(ZoneType.Residential));
        Assert.Equal(0, In(ZoneType.Industrial));
        Run(w, 11);
        w.CountPeople(ref inside, ref jobless);
        Assert.True(In(ZoneType.Residential) < Living() * 0.9);
        Assert.True(In(ZoneType.Industrial) > 100);
    }

    [Fact]
    public void CountPeople_FindsTheJobless()
    {
        var w = DemoCity.Create(3);
        w.Prebuild(20);
        var p = w.People;
        int[] inside = [], jobless = [];
        w.CountPeople(ref inside, ref jobless);
        var before = jobless.Sum();
        var r = Enumerable.Range(0, p.Capacity).First(i => p.Alive[i] && p.Worker[i] && p.Home[i] >= 0 && p.Job[i] >= 0);
        p.Job[r] = Residents.None;
        w.CountPeople(ref inside, ref jobless);
        Assert.Equal(before + 1, jobless.Sum());
        Assert.True(jobless[p.Home[r]] >= 1);
    }

    [Fact]
    public void TaxPaid_IsRememberedForTheDay_AndSaved()
    {
        var w = DemoCity.Create(3);
        w.Prebuild(20);
        Run(w, 24.1);
        var zoned = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned }).Select(b => b!).ToList();
        var paid = zoned.Sum(b => b.TaxPaid);
        Assert.True(paid > 1000);
        // the rest of the income is fares and tickets
        Assert.InRange(paid, w.Budget.LastIncome * 0.8, w.Budget.LastIncome);
        using var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        var l = SaveGame.Load(ms);
        Assert.All(zoned, b => Assert.Equal(b.TaxPaid, l.Buildings[b.Id]!.TaxPaid));
    }
}
