using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class AdviceTests
{
    public static IEnumerable<object[]> Everybody => Enum.GetValues<Adviser>().Select(a => new object[] { a });

    [Theory, MemberData(nameof(Everybody))]
    public void EmptyCity_NobodyHasAnythingToComplainAbout(Adviser who)
    {
        var said = SimWorld.CreateEmpty(1).AdviceFrom(who);
        Assert.Equal((AdviceGrade.Fine, AdviceFact.None), (said.Grade, said.Fact));
    }

    private static SimWorld Town() => MallTown.Create(homes: 20, factories: 20);

    private static Building[] Zoned(SimWorld w, ZoneType? zone = null) =>
        w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned } && (zone is null || b.Zone == zone)).Select(b => b!).ToArray();

    [Theory]
    [InlineData(0.7f, AdviceGrade.Fine)]
    [InlineData(0.69f, AdviceGrade.Trouble)]
    [InlineData(0.6f, AdviceGrade.Trouble)]
    [InlineData(0.59f, AdviceGrade.Awful)]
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

    private const int Highway = SimWorld.HighwayX;

    /// <summary>Cars crawl on so many cells of the highway, or of the street in the east of the town.</summary>
    private static void Jam(SimWorld w, int cells, bool highway = true)
    {
        for (var i = 0; i < cells; i++)
        {
            var link = highway ? RoadNetwork.LinkId(Grid.Index(Highway, 1 + i), (int)Dir4.S) : RoadNetwork.LinkId(Grid.Index(30 + i, MallTown.Y), (int)Dir4.E);
            Assert.True(w.Roads.LinkExists(link));
            w.Traffic.SetLinkSpeed(link, 1);
        }
    }

    /// <summary>Clears the roads and has everybody at work after a short commute.</summary>
    private static SimWorld QuietTown()
    {
        var w = Town();
        for (var link = 0; link < RoadNetwork.LinkCount; link++) w.Traffic.SetLinkSpeed(link, 0);
        foreach (var h in Zoned(w, ZoneType.Residential)) h.CommuteYesterday = 10;
        Late(w, 0);
        return w;
    }

    private static void Late(SimWorld w, int percent)
    {
        foreach (var f in Zoned(w, ZoneType.Industrial))
        {
            f.LastDay.Clear();
            (f.DueToday, f.ArrivalsToday, f.CommuteCountToday) = (0, 0, 0);
            f.LastDay.DayBegins(f);
            // everybody has been heard of
            (f.DueToday, f.ArrivalsToday, f.CommuteCountToday) = (100, 100 - percent, 100);
            f.LastDay.Read(f, 9);
        }
    }

    [Theory]
    [InlineData(20, AdviceGrade.Fine, AdviceFact.Commute, 10, RoadTip.None)]
    [InlineData(21, AdviceGrade.Trouble, AdviceFact.Jam, 21, RoadTip.OnlyDoor)]
    [InlineData(61, AdviceGrade.Awful, AdviceFact.Jam, 61, RoadTip.OnlyDoor)]
    public void Roads_AJamNow_CountsHoweverShortTheCommutesOfResidentsAre(int cells, AdviceGrade grade, AdviceFact fact, float value, RoadTip tip)
    {
        var w = QuietTown();
        Jam(w, cells);
        Assert.Equal(new Advice(grade, fact, value, tip), w.AdviceFrom(Adviser.Roads));
    }

    [Theory]
    [InlineData(10, AdviceGrade.Fine, AdviceFact.Commute)]
    [InlineData(11, AdviceGrade.Trouble, AdviceFact.Late)]
    [InlineData(31, AdviceGrade.Awful, AdviceFact.Late)]
    public void Roads_GoByStaffWhoDidNotGetToWork(int percent, AdviceGrade grade, AdviceFact fact)
    {
        var w = QuietTown();
        Late(w, percent);
        var said = w.AdviceFrom(Adviser.Roads);
        Assert.Equal((grade, fact), (said.Grade, said.Fact));
        // no road was jammed all day
        Assert.Equal(grade == AdviceGrade.Fine ? RoadTip.None : RoadTip.Transit, said.Tip);
    }

    [Fact]
    public void Roads_TheWorstComesFirst()
    {
        var w = QuietTown();
        Jam(w, 21);
        Late(w, 40);
        Assert.Equal(AdviceFact.Late, w.AdviceFrom(Adviser.Roads).Fact);
        Jam(w, 61);
        Assert.Equal(AdviceFact.Jam, w.AdviceFrom(Adviser.Roads).Fact);
    }

    [Fact]
    public void Roads_TheTipGoesByWhereTheJamIs()
    {
        var w = QuietTown();
        Jam(w, 30, highway: false);
        Assert.Equal(RoadTip.Widen, w.AdviceFrom(Adviser.Roads).Tip);
        Jam(w, 40);
        Assert.Equal(RoadTip.OnlyDoor, w.AdviceFrom(Adviser.Roads).Tip);
        // a second way in
        Assert.True(w.PlaceRoad(new(Highway, 120), new(Highway + 10, 120), 2));
        w.Step();
        Jam(w, 40);
        Assert.Equal(RoadTip.Interchange, w.AdviceFrom(Adviser.Roads).Tip);
    }

    [Fact]
    public void Roads_WithoutAMetroToBuild_TheTipsSpeakOfBuses()
    {
        var w = QuietTown();
        w.FreeMetroForTests(false);
        Late(w, 40);
        Assert.Equal(RoadTip.Buses, w.AdviceFrom(Adviser.Roads).Tip);
        Jam(w, 61, highway: false);
        Assert.Equal(RoadTip.WidenOrBuses, w.AdviceFrom(Adviser.Roads).Tip);
        w.FreeMetroForTests(true);
        Assert.Equal(RoadTip.Widen, w.AdviceFrom(Adviser.Roads).Tip);
    }

    [Fact]
    public void Roads_WithAnInterchangeInPlaceOfTheLights_AskForAnotherWayIn()
    {
        var w = QuietTown();
        Assert.True(w.PlaceInterchange(new(Highway, MallTown.Y), InterchangeKind.Trumpet));
        w.Step();
        Jam(w, 40);
        Assert.Equal(RoadTip.AnotherDoor, w.AdviceFrom(Adviser.Roads).Tip);
    }

    [Fact]
    public void Roads_ThatHaveClearedSince_AreJudgedByTheJamsOfTheDay()
    {
        var w = QuietTown();
        Late(w, 40);
        Jam(w, 61);
        w.Jams.Read(w.Roads, w.Traffic, 9);
        w.Trips.Hour = 13;
        for (var link = 0; link < RoadNetwork.LinkCount; link++) w.Traffic.SetLinkSpeed(link, 0);
        var said = w.AdviceFrom(Adviser.Roads);
        Assert.Equal((AdviceFact.Late, RoadTip.OnlyDoor), (said.Fact, said.Tip));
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
        // no train has run yet: there is nothing to say how full it is
        Assert.Equal(new Advice(AdviceGrade.Fine, AdviceFact.Load, -1), w.AdviceFrom(Adviser.Metro));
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
