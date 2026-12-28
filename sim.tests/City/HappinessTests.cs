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
        Assert.All(homes, h => Assert.Equal(Happiness.Of(new(h.CommuteYesterday, h.Health, h.Leisure, h.Happiness.Day.AtWork)), h.Happiness.Value, 3));
        Assert.NotEqual(homes[0].Happiness.Value, homes[1].Happiness.Value);
        var people = homes.Sum(h => h.Occupants);
        Assert.Equal(homes.Sum(h => h.Occupants * h.Happiness.Value) / people, w.CityHappiness!.Value, 3);
    }

    /// <summary>The lights go out late in a good day: the city on average is still content, and there is a protest in the morning all the same.</summary>
    [Fact]
    public void WithTooManyCutOff_PeopleProtest_HoweverHappyTheCityIs()
    {
        var w = MallTown.Create(homes: 64, factories: 40);
        Assert.True(w.PlaceRoad(new(60, MallTown.Y - 4), new(60, MallTown.Y - 1), 2));
        ToMidnight(w);
        w.RunTo(w.Clock.Day + 1, 7);
        Assert.Null(w.ProtestNow);
        w.RunTo(w.Clock.Day, 22);
        foreach (var b in w.Buildings.Where(b => b is { Kind: BuildingKind.PowerPlant }).ToList()) w.Demolish(b!.Id);
        w.RunTo(w.Clock.Day + 1, 0);
        Assert.True(w.TooManyCut && w.CityHappiness >= Happiness.StartsBelow, $"happiness {w.CityHappiness}");
        w.RunTo(w.Clock.Day, 7);
        Assert.NotNull(w.ProtestNow);
        Assert.Equal(AdviceFact.CutProtest, w.AdviceFrom(Adviser.Homes).Fact);
    }

    /// <summary>Everything works; then both plants go, and later come back.</summary>
    [Fact]
    public void ABlackout_StopsServicesAndFirms_AndBringsPeopleOntoTheStreets_UntilItIsOver()
    {
        var w = MallTown.Create(homes: 64, factories: 40);
        foreach (var (x, kind) in new[] { (102, BuildingKind.Clinic), (105, BuildingKind.PoliceStation), (108, BuildingKind.FireStation), (111, BuildingKind.SmallPark) })
            Assert.True(w.PlaceUtility(new(x, MallTown.Y + 1), kind));
        Assert.True(w.Population >= Happiness.LeastPeople, $"population {w.Population}");
        // a crossing between the homes and the factories, or there is no stretch of street to stand on
        Assert.True(w.PlaceRoad(new(60, MallTown.Y - 4), new(60, MallTown.Y - 1), 2));
        ToMidnight(w);
        w.RunTo(w.Clock.Day + 1, 0);
        var before = w.CityHappiness!.Value;
        Assert.True(before >= Happiness.StartsBelow && w.ClinicCover > 0 && w.PoliceCover > 0, $"happiness {before}");

        foreach (var b in w.Buildings.Where(b => b is { Kind: BuildingKind.PowerPlant or BuildingKind.WaterPump }).ToList()) w.Demolish(b!.Id);
        Assert.Equal((0f, 0f, 0f), (w.ClinicCover, w.PoliceCover, w.FireCover));
        w.RunTo(w.Clock.Day + 1, 0);
        var dark = w.CityHappiness!.Value;
        Assert.All(w.Buildings.Where(b => b is { Zone: ZoneType.Industrial, Occupants: > 0 }), b => Assert.Equal(0, b!.Attendance));
        Assert.True(dark < Happiness.StartsBelow, $"happiness {before} -> {dark}, parts {w.HappinessParts}");
        w.RunTo(w.Clock.Day, 7);
        Assert.True(w.ProtestNow is not null, $"happiness {before} -> {dark}, parts {w.HappinessParts}, people {w.Population}, stretch {w.RichestStretch()?.Length}");

        Assert.True(w.PlaceUtility(new(90, MallTown.Y + 1), BuildingKind.PowerPlant) && w.PlaceUtility(new(92, MallTown.Y + 1), BuildingKind.WaterPump));
        Assert.True(w.ClinicCover > 0);
        for (var day = 0; day < 4 && w.ProtestNow is not null; day++) w.RunTo(w.Clock.Day + 1, 7);
        Assert.True(w.ProtestNow is null, $"still there at {w.CityHappiness}, parts {w.HappinessParts}");
    }
}
