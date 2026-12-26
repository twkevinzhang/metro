namespace OpenCity.Sim.Tests;

/// <summary>Who goes out to a park at the weekend and when; the parks themselves are played by the test.</summary>
public class OutingTests
{
    private const int Park = 1, Saturday = 5, Sunday = 6;

    /// <summary>A home full of people without a job and something that stands for a park, at the midnight a day begins with.</summary>
    private static Town WithHomebodies(int people, int day)
    {
        var t = new Town();
        var home = t.AddHome(30, capacity: people);
        Assert.Equal(Park, t.Add(ZoneType.None, 60, 100));
        for (var i = 0; i < people; i++) t.Life.Add(home, Residents.None, worker: false);
        t.AtMidnight(day);
        return t;
    }

    private static void RunDay(Town t)
    {
        for (var m = 0; m < 1440; m++)
        {
            t.Life.ShoppingMinute(m);
            t.Life.OutingMinute(m);
        }
    }

    private static HashSet<int> Asked(Town t) => [.. t.Told.OfType<WantsToVisit>().Select(w => w.Resident)];

    [Fact]
    public void Outings_OnlyAtTheWeekend_HalfOfEverybodyEachDay()
    {
        var t = WithHomebodies(1000, day: 2);
        t.PlanOutings(parks: Park);
        RunDay(t);
        Assert.Empty(t.Told);

        t.AtMidnight(Saturday);
        t.PlanOutings(parks: Park);
        RunDay(t);
        var saturday = Asked(t);
        Assert.Equal(saturday.Count, t.Told.Count); // nobody twice
        t.Told.Clear();
        t.AtMidnight(Sunday);
        t.PlanOutings(parks: Park);
        RunDay(t);
        var sunday = Asked(t);
        Assert.InRange(saturday.Count, 450, 550);
        Assert.Equal(1000, saturday.Count + sunday.Count);
        Assert.Empty(saturday.Intersect(sunday));
    }

    [Fact]
    public void Outings_SwapDaysFromWeekToWeek()
    {
        var t = WithHomebodies(100, Saturday);
        t.PlanOutings(parks: Park);
        RunDay(t);
        var first = Asked(t);
        t.Told.Clear();
        t.AtMidnight(Saturday + 7);
        t.PlanOutings(parks: Park);
        RunDay(t);
        Assert.Empty(first.Intersect(Asked(t)));
    }

    [Fact]
    public void Outings_SetOutBetweenTenAndEight()
    {
        var t = WithHomebodies(1000, Saturday);
        t.PlanOutings(parks: Park);
        for (var m = 0; m < 600; m++) t.Life.OutingMinute(m);
        Assert.Empty(t.Told);
        for (var m = 600; m < 1200; m++) t.Life.OutingMinute(m);
        var asked = t.Told.Count;
        Assert.InRange(asked, 450, 550);
        for (var m = 1200; m < 1440; m++) t.Life.OutingMinute(m);
        Assert.Equal(asked, t.Told.Count);
    }

    [Fact]
    public void Outings_SkipWhoeverShopsToday()
    {
        var t = WithHomebodies(1000, Saturday);
        t.PlanShopping(near: 3, malls: Park); // near enough for everybody to go every day
        t.PlanOutings(parks: Park);
        RunDay(t);
        Assert.Equal(1000, t.Told.OfType<WantsToShop>().Count());
        Assert.Empty(t.Told.OfType<WantsToVisit>());
    }

    [Fact]
    public void Outings_TakeTurnsWithTheParks_NearerOnesMoreOften()
    {
        var t = WithHomebodies(100, Saturday);
        Assert.Equal(Park + 1, t.Add(ZoneType.None, 61, 100));
        for (var week = 0; week < 20; week++)
            foreach (var day in (int[])[Saturday, Sunday])
            {
                t.AtMidnight(week * 7 + day);
                t.Life.PlanOutings([Park, Park + 1], (_, _) => [0.8f, 0.2f]);
                RunDay(t);
            }
        var visits = t.Told.OfType<WantsToVisit>().ToList();
        Assert.Equal(2000, visits.Count);
        Assert.All(visits.GroupBy(v => v.Resident), g =>
        {
            Assert.Contains(g, v => v.Park == Park + 1);
            Assert.True(g.Count(v => v.Park == Park) > g.Count(v => v.Park == Park + 1));
        });
    }

    [Fact]
    public void Outings_WithNoParksOrNoneInReach_PlanNothing()
    {
        var t = WithHomebodies(100, Saturday);
        t.Life.PlanOutings([], (_, _) => []);
        t.PlanOutings(near: 0, parks: Park);
        RunDay(t);
        Assert.Empty(t.Told);
    }

    [Fact]
    public void ALoadedCity_PlansOnlyWhatIsLeftOfTheDay()
    {
        var t = WithHomebodies(1000, Saturday);
        t.PlanOutings(fromMinute: 900, parks: Park);
        for (var m = 0; m < 900; m++) t.Life.OutingMinute(m);
        Assert.Empty(t.Told);
        for (var m = 900; m < 1440; m++) t.Life.OutingMinute(m);
        Assert.InRange(t.Told.Count, 100, 400);
    }

    /// <summary>One person whose turn it is today, asked to set out.</summary>
    private static (Town t, int r) OneOnTheirWay()
    {
        var t = WithHomebodies(2, Saturday);
        t.PlanOutings(parks: Park);
        t.Answer = e =>
        {
            if (e is WantsToVisit w) t.Life.GoToPark(w.Resident, w.Park);
        };
        RunDay(t);
        var r = Assert.Single(t.Told.OfType<WantsToVisit>()).Resident;
        var trip = Assert.Single(t.Told.OfType<SetsOut>());
        Assert.Equal((r, 0, Park, false, VehicleKinds.Visitor), (trip.Resident, trip.From, trip.To, trip.Commute, trip.Kind)); // the park map picks these cars out
        Assert.Equal(ResidentState.ToPark, t.People.State[r]);
        t.Answer = null;
        t.Told.Clear();
        return (t, r);
    }

    [Fact]
    public void Outing_ThereAndBack_CountsAsOut()
    {
        var (t, r) = OneOnTheirWay();
        t.Clock.Tick += 20 * SimClock.TicksPerGameMinute;
        var at = t.Clock.MinuteOfDay;
        t.Arrive(r, 20);
        Assert.Equal(new ReachedPark(r, Park), Assert.Single(t.Told));
        t.Life.StayAtPark(r);
        Assert.Equal(ResidentState.Park, t.People.State[r]);
        t.Told.Clear();

        for (var m = at; m < at + 60; m++) t.Life.OutingMinute(m);
        Assert.Empty(t.Told);
        t.Life.OutingMinute(at + 60);
        Assert.Equal(new LeftPark(Park), t.Told[0]);
        var home = Assert.IsType<SetsOut>(t.Told[1]);
        Assert.Equal((Park, 0, VehicleKinds.Visitor), (home.From, home.To, home.Kind));
        t.Arrive(r, 20);
        Assert.Equal(ResidentState.Home, t.People.State[r]);

        int[] went = [];
        t.Life.CountOutings(ref went);
        Assert.Equal(1, went[0]);
        t.Life.CountOutings(ref went);
        Assert.Equal(0, went[0]);
    }

    [Fact]
    public void Outing_ThatNeverArrives_DoesNotCount()
    {
        var (t, r) = OneOnTheirWay();
        t.Fail(r);
        Assert.Empty(t.Told);
        Assert.Equal(ResidentState.Home, t.People.State[r]);
        int[] went = [];
        t.Life.CountOutings(ref went);
        Assert.Equal(0, went[0]);
    }

    [Fact]
    public void Outing_TurnedAwayAtTheGate_GoesHomeWithoutCounting()
    {
        var (t, r) = OneOnTheirWay();
        t.Arrive(r, 20);
        t.Told.Clear();
        t.Life.LeavePark(r);
        Assert.IsType<SetsOut>(Assert.Single(t.Told)); // nobody was let in, so nobody left
        t.Arrive(r, 20);
        int[] went = [];
        t.Life.CountOutings(ref went);
        Assert.Equal(0, went[0]);
    }

    [Fact]
    public void WhoeverMovesAwayWhileInAPark_GivesTheirPlaceBack()
    {
        var (t, r) = OneOnTheirWay();
        t.Arrive(r, 20);
        t.Life.StayAtPark(r);
        t.Told.Clear();
        t.Life.MoveOut(0, keep: 0);
        Assert.Equal(new LeftPark(Park), Assert.Single(t.Told.OfType<LeftPark>()));
    }

    [Fact]
    public void ADemolishedPark_IsForgotten_AndItsVisitorsStillGetHome()
    {
        var (t, r) = OneOnTheirWay();
        t.Life.ForgetPark(Park);
        t.Arrive(r, 20);
        Assert.Equal(new ReachedPark(r, Residents.None), Assert.Single(t.Told));
        t.Life.LeavePark(r);
        Assert.Equal(Residents.None, ((SetsOut)t.Told[^1]).From);
        t.Fail(r);
        Assert.Equal(ResidentState.Home, t.People.State[r]);
    }

    [Fact]
    public void WentOut_ByWalkingOrShopping_CountsOncePerPerson()
    {
        var t = WithHomebodies(3, day: 0);
        t.Life.WentOut(0);
        t.Life.WentOut(0);
        t.People.State[1] = ResidentState.ToShop;
        t.Life.StayAtMall(1);
        int[] went = [];
        t.Life.CountOutings(ref went);
        Assert.Equal(2, went[0]);
    }

    [Fact]
    public void SomebodyInAPark_IsSavedAsBeingAtHome()
    {
        var (t, r) = OneOnTheirWay();
        Assert.All(t.Life.Capture(), p => Assert.Equal(ResidentState.Home, p.State));
        t.Arrive(r, 20);
        t.Life.StayAtPark(r);
        Assert.All(t.Life.Capture(), p => Assert.Equal(ResidentState.Home, p.State));
    }
}
