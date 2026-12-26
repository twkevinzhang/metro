using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class AdviceTests
{
    public static IEnumerable<object[]> Everybody => Enum.GetValues<Adviser>().Select(a => new object[] { a });

    [Theory, MemberData(nameof(Everybody))]
    public void EmptyCity_NobodyHasAnythingToComplainAbout(Adviser who)
    {
        var said = SimWorld.CreateEmpty(1).AdviceFrom(who);
        // spaces for cars are off unless the game asks for them
        Assert.Equal((AdviceGrade.Fine, who == Adviser.Parking ? AdviceFact.NotNeeded : AdviceFact.None), (said.Grade, said.Fact));
    }

    private static SimWorld Town() => MallTown.Create(homes: 20, factories: 20);

    private static Building[] Zoned(SimWorld w, ZoneType? zone = null) =>
        w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned } && (zone is null || b.Zone == zone)).Select(b => b!).ToArray();

    [Theory]
    [InlineData(0.6f, AdviceGrade.Fine)]
    [InlineData(0.59f, AdviceGrade.Trouble)]
    [InlineData(0.4f, AdviceGrade.Trouble)]
    [InlineData(0.39f, AdviceGrade.Awful)]
    public void Homes_GoByHappiness(float happiness, AdviceGrade grade)
    {
        var w = Town();
        w.CityHappiness = happiness;
        Assert.Equal(new Advice(grade, AdviceFact.Happiness, happiness), w.AdviceFrom(Adviser.Homes));
    }

    [Fact]
    public void Homes_AreAwfulForAsLongAsAProtestLasts()
    {
        var w = ProtestTests.Town();
        ProtestTests.Shop(w, 45, 100);
        ProtestTests.Feel(w, 0.3f);
        ProtestTests.Morning(w);
        Assert.NotNull(w.ProtestNow);
        w.CityHappiness = 0.45f;
        Assert.Equal(new Advice(AdviceGrade.Awful, AdviceFact.Protest, 0.45f), w.AdviceFrom(Adviser.Homes));
    }

    [Theory]
    [InlineData(2, AdviceGrade.Fine)]
    [InlineData(3, AdviceGrade.Trouble)]
    [InlineData(6, AdviceGrade.Trouble)]
    [InlineData(7, AdviceGrade.Awful)]
    public void Industry_GoesByFirmsThatWantToLeaveOrHaveLeft(int leaving, AdviceGrade grade)
    {
        var w = Town();
        var firms = Zoned(w, ZoneType.Industrial);
        Assert.Equal(20, firms.Length);
        foreach (var f in firms) (f.BadDays, f.Abandoned) = (0, false);
        for (var i = 0; i < leaving; i++) if (i == 0) firms[i].Abandoned = true; else firms[i].BadDays = 1;
        Assert.Equal(new Advice(grade, AdviceFact.Leaving, leaving / 20f), w.AdviceFrom(Adviser.Industry));
    }

    [Theory]
    [InlineData(25, AdviceGrade.Fine)]
    [InlineData(26, AdviceGrade.Trouble)]
    [InlineData(36, AdviceGrade.Awful)]
    public void Roads_GoByTheAverageCommute(int minutes, AdviceGrade grade)
    {
        var w = Town();
        foreach (var h in Zoned(w, ZoneType.Residential)) h.CommuteYesterday = minutes;
        var said = w.AdviceFrom(Adviser.Roads);
        Assert.Equal((grade, AdviceFact.Commute), (said.Grade, said.Fact));
        Assert.Equal(minutes, said.Value, 2);
    }

    [Theory]
    [InlineData(Adviser.Power)]
    [InlineData(Adviser.Water)]
    [InlineData(Adviser.Sewage)]
    public void Utilities_GoByBuildingsThatAreNotConnected(Adviser who)
    {
        var w = Town();
        var all = Zoned(w);
        void Cut(int n)
        {
            for (var i = 0; i < all.Length; i++) (all[i].Powered, all[i].Watered, all[i].Sewered) = who switch { Adviser.Power => (i >= n, true, true), Adviser.Water => (true, i >= n, true), _ => (true, true, i >= n) };
        }
        Assert.Equal(40, all.Length);
        foreach (var (n, grade) in new[] { (0, AdviceGrade.Fine), (1, AdviceGrade.Trouble), (4, AdviceGrade.Trouble), (5, AdviceGrade.Awful) })
        {
            Cut(n);
            Assert.Equal(new Advice(grade, AdviceFact.Cut, n / 40f), w.AdviceFrom(who));
        }
    }

    [Fact]
    public void Garbage_GoesByPiles()
    {
        var w = Town();
        var all = Zoned(w);
        foreach (var (n, grade) in new[] { (2, AdviceGrade.Fine), (3, AdviceGrade.Trouble), (8, AdviceGrade.Trouble), (9, AdviceGrade.Awful) })
        {
            for (var i = 0; i < all.Length; i++) all[i].TrashPile = i < n;
            Assert.Equal(new Advice(grade, AdviceFact.Piles, n / 40f), w.AdviceFrom(Adviser.Garbage));
        }
    }

    [Theory]
    [InlineData(Adviser.Police, BuildingKind.PoliceStation)]
    [InlineData(Adviser.Fire, BuildingKind.FireStation)]
    [InlineData(Adviser.Health, BuildingKind.Clinic)]
    [InlineData(Adviser.Education, BuildingKind.ElementarySchool)]
    public void Services_GoByPeopleOutOfReach_OnceTheTownIsBigEnough(Adviser who, BuildingKind service)
    {
        var w = Town();
        w.Population = 100;
        Assert.Equal(AdviceFact.None, w.AdviceFrom(who).Fact);
        w.Population = 5_000;
        Assert.Equal(1, w.LeftOut(service));
        Assert.Equal(new Advice(AdviceGrade.Awful, AdviceFact.OutOfReach, 1), w.AdviceFrom(who));
    }

    [Fact]
    public void Transit_WithoutALine_IsMissedOnlyWhenPeopleTravelLong()
    {
        var w = Town();
        foreach (var who in new[] { Adviser.Metro, Adviser.Bus })
        {
            foreach (var h in Zoned(w, ZoneType.Residential)) h.CommuteYesterday = 20;
            Assert.Equal(new Advice(AdviceGrade.Fine, AdviceFact.None, 0), w.AdviceFrom(who));
            foreach (var h in Zoned(w, ZoneType.Residential)) h.CommuteYesterday = 30;
            var said = w.AdviceFrom(who);
            Assert.Equal((AdviceGrade.Trouble, AdviceFact.NoLine), (said.Grade, said.Fact));
            Assert.Equal(30, said.Value, 2);
        }
    }

    [Fact]
    public void Bus_WithoutADepot_BlamesTheDepot_NotTheRoads()
    {
        var w = ProtestTests.Town();
        var y = Grid.Size / 2;
        Assert.True(w.LinkStop(new(43, y), -1));
        Assert.True(w.LinkStop(new(55, y), -1, new Int2(43, y)));
        w.Step();
        Assert.Equal(new Advice(AdviceGrade.Trouble, AdviceFact.NoDepot, 1), w.AdviceFrom(Adviser.Bus));
    }

    [Fact]
    public void Metro_WithALine_GoesByTheFullestOne()
    {
        var w = MallTown.Create(homes: 20, factories: 20, metro: true);
        var line = w.Metro.Lines[0];
        foreach (var (load, grade) in new[] { (0.5f, AdviceGrade.Fine), (0.95f, AdviceGrade.Fine), (0.97f, AdviceGrade.Awful) })
        {
            (line.LoadSumToday, line.LoadCountToday) = (load, 1);
            Assert.Equal(new Advice(grade, AdviceFact.Load, load), w.AdviceFrom(Adviser.Metro));
        }
    }

    [Theory]
    [InlineData(200, AdviceGrade.Fine)]
    [InlineData(201, AdviceGrade.Trouble)]
    [InlineData(501, AdviceGrade.Awful)]
    public void Events_GoByWhoMissedTheLastOne(int missed, AdviceGrade grade)
    {
        var w = Town();
        w.Bookings.Close(new(EventKind.Concert, default, 1, 1000, 0, 1000, 0, 0));
        w.Bookings.Close(new(EventKind.Concert, default, 2, 1000, 1000 - missed, missed, 0, 0));
        Assert.Equal(new Advice(grade, AdviceFact.Missed, missed / 1000f), w.AdviceFrom(Adviser.Events));
    }
}
