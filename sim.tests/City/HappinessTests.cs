using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class HappinessTests
{
    /// <summary>Goes straight to a few moments before midnight and through it. Cities start at 06:00.</summary>
    internal static void ToMidnight(SimWorld w)
    {
        const long first = 18 * 60 * SimClock.TicksPerGameMinute;
        var day = w.Clock.Day;
        var next = first;
        while (next <= w.Clock.Tick) next += SimClock.TicksPerDay;
        w.Clock.Tick = next - 2;
        while (w.Clock.Day == day) w.Step();
    }

    [Fact]
    public void EmptyCity_HasNoHappiness()
    {
        var w = SimWorld.CreateEmpty(1);
        ToMidnight(w);
        Assert.Null(w.CityHappiness);
    }

    [Fact]
    public void Midnight_WeighsHomesByResidents()
    {
        var w = MallTown.Create(homes: 2, factories: 2);
        var homes = w.Buildings.Where(b => b is { Zone: ZoneType.Residential }).Select(b => b!).ToArray();
        (homes[0].CommuteSumToday, homes[0].CommuteCountToday) = (300, 10); // half marks for the commute
        (homes[1].CommuteSumToday, homes[1].CommuteCountToday) = (450, 10); // none
        ToMidnight(w);
        Assert.Equal(30, homes[0].CommuteYesterday);
        Assert.All(homes, h => Assert.Equal(Happiness.Of(new(h.CommuteYesterday, h.Health, h.Leisure, h.HasUtilities)), h.Happiness.Value, 3));
        Assert.NotEqual(homes[0].Happiness.Value, homes[1].Happiness.Value);
        var people = homes.Sum(h => h.Occupants);
        Assert.Equal(homes.Sum(h => h.Occupants * h.Happiness.Value) / people, w.CityHappiness!.Value, 3);
    }
}
