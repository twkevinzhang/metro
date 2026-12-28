namespace OpenCity.Sim.Tests.City;

/// <summary>Schooling in a whole city: it comes with the days, not with the building.</summary>
public class SchoolingTests
{
    internal static SimWorld TownWithoutSchools()
    {
        var w = DemoCity.Create(3);
        w.Prebuild(600);
        w.Budget.Money = 1_000_000;
        foreach (var b in w.Buildings.ToArray())
            if (b is { Kind: BuildingKind.ElementarySchool or BuildingKind.HighSchool or BuildingKind.University }) w.Bulldoze(b.Cell, b.Cell);
        w.RecomputeCivic();
        return w;
    }

    /// <summary>Jumps to the last tick of the day and over it, as SafetyTests does: the day's books are closed, nobody drives.</summary>
    internal static void Midnights(SimWorld w, int n)
    {
        for (var i = 0; i < n; i++)
        {
            w.Clock.Tick = (w.Clock.Day + 1L) * SimClock.TicksPerDay - 1;
            w.Step();
        }
    }

    [Fact]
    public void ASchool_TeachesNobodyOnTheDayItOpens_AndItsPupilsThreeDaysOn()
    {
        var w = TownWithoutSchools();
        Assert.Equal(0, w.Education);
        Assert.True(w.PlaceUtility(CivicTests.FreeLot(w, 2), BuildingKind.ElementarySchool));
        Assert.Equal(0, w.Education);
        Assert.Equal(600, w.SchoolSeats(Schooling.Elementary));
        Assert.True(w.SchoolCount(Schooling.Elementary).Waiting > 0);
        Midnights(w, 1);
        Assert.InRange(w.SchoolCount(Schooling.Elementary).Studying, 1, 600);
        Assert.Equal(0, w.Education);
        Midnights(w, 3);
        Assert.True(w.Education > 0);
        Assert.Contains(w.Buildings, b => b is { Zone: ZoneType.Residential } && !w.ElementaryNear(b.Cell) && b.Education == 0);
    }

    [Fact]
    public void NobodyUnschooled_WorksWhereSchoolingIsAsked()
    {
        var w = IndustryTests.IndustryTown(IndustryKind.Electronics);
        IndustryTests.Ticks(w, SimWorld.CityStepTicks * 40);
        w.TeachEveryone(Schooling.HighSchool);
        IndustryTests.Ticks(w, SimWorld.CityStepTicks * 120);
        Assert.Contains(w.Buildings, b => b is { Industry: IndustryKind.Electronics, Occupants: > 0 });
        for (var r = 0; r < w.People.Capacity; r++)
            if (w.People.Alive[r] && w.People.Job[r] >= 0 && w.Buildings[w.People.Job[r]]!.Industry == IndustryKind.Electronics)
                Assert.True(w.People.Home[r] >= 0 && w.People.Schooled[r] >= Schooling.HighSchool);
    }

    [Theory]
    [InlineData(IndustryKind.Electronics, false)]
    [InlineData(IndustryKind.Manufacturing, true)]
    public void OnlyJobsThatAskForNoSchooling_DrawPeopleToTheCity(IndustryKind kind, bool draws)
    {
        var w = IndustryTests.IndustryTown(kind);
        IndustryTests.Ticks(w, SimWorld.CityStepTicks * 40);
        w.TeachEveryone(Schooling.HighSchool);
        IndustryTests.Ticks(w, SimWorld.CityStepTicks * 60);
        // counted afresh when a city is loaded
        int Open()
        {
            var file = new MemoryStream();
            SaveGame.Save(w, file);
            return SaveGame.Load(new MemoryStream(file.ToArray())).WorkToBeHad.Vacant;
        }
        var before = Open();
        var firm = w.Buildings.First(b => b is { Abandoned: false } && b.Industry == kind)!;
        var more = firm.Capacity;
        firm.Level++;
        more = firm.Capacity - more;
        Assert.True(more > 0);
        Assert.Equal(before + (draws ? more : 0), Open());
    }

    [Fact]
    public void AHome_TellsHowSchooledItsPeopleAre()
    {
        var w = IndustryTests.IndustryTown(IndustryKind.Manufacturing);
        IndustryTests.Ticks(w, SimWorld.CityStepTicks * 40);
        var home = w.Buildings.First(b => b is { Zone: ZoneType.Residential, Occupants: > 0 })!;
        Assert.Equal([home.Occupants, 0, 0, 0], w.SchoolingOf(home));
        w.TeachEveryone(Schooling.HighSchool);
        Assert.Equal([0, 0, home.Occupants, 0], w.SchoolingOf(home));
    }
}
