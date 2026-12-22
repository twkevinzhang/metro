namespace OpenCity.Sim.Tests;

/// <summary>Moving in and finding work.</summary>
public class JobMarketTests
{
    [Fact]
    public void OnlyFirmsOnTheSameRoads_AreInReach()
    {
        var t = new Town();
        var home = t.AddHome(30);
        int near = t.AddFirm(31, street: Town.Island), far = t.AddFirm(100);
        for (var i = 0; i < 20; i++) t.Life.Add(home, Residents.None);
        for (var step = 0; step < 5; step++) t.Life.FindWork(0, t.Linked());
        Assert.Equal((0, 20), (t.StaffOf(near).Occupants, t.StaffOf(far).Occupants));
    }

    [Fact]
    public void TheNearestOfThoseLookedAt_IsTaken()
    {
        var t = new Town();
        var home = t.AddHome(30);
        int near = t.AddFirm(40), far = t.AddFirm(130);
        for (var i = 0; i < 100; i++) t.Life.Add(home, Residents.None);
        t.Life.FindWork(0, t.Linked());
        Assert.Equal(100, t.StaffOf(near).Occupants + t.StaffOf(far).Occupants);
        Assert.InRange(t.StaffOf(far).Occupants, 0, 8); // missed the near one in all six looks
    }

    [Fact]
    public void FirmsThatAreFullDarkOrGivenUp_HireNobody()
    {
        var t = new Town();
        var home = t.AddHome(30);
        int full = t.AddFirm(40, capacity: 1), dark = t.AddFirm(41), gone = t.AddFirm(42);
        t.Darken(dark);
        t.GiveUp(gone);
        for (var i = 0; i < 10; i++) t.Life.Add(home, Residents.None);
        t.Life.FindWork(0, t.Linked());
        Assert.Equal((1, 0, 0), (t.StaffOf(full).Occupants, t.StaffOf(dark).Occupants, t.StaffOf(gone).Occupants));
    }

    [Theory]
    [InlineData(0, true, 200)]
    [InlineData(190, true, 10)]
    [InlineData(0, false, 0)]
    public void OutOfTownJobs_AreLimited_AndNeedARoadOut(int taken, bool leadsOut, int expected)
    {
        var t = new Town();
        var home = t.AddHome(30, capacity: 1000);
        for (var i = 0; i < 400; i++) t.Life.Add(home, Residents.None);
        for (var step = 0; step < 40; step++) t.Life.FindWork(taken + t.Life.Count().OutsideJobs, leadsOut ? t.Linked(Town.Main) : t.Linked(Town.Island));
        Assert.Equal(expected, t.Life.Count().OutsideJobs);
    }

    /// <summary>The city grows by the same random numbers, so these have to be drawn in this order and no others.</summary>
    [Fact]
    public void Hours_AreDrawnForWorkThenHome_ThenTheOffice()
    {
        var t = new Town(seed: 9);
        int factory = t.AddFirm(60), office = t.AddFirm(61, industry: IndustryKind.Headquarters);
        int a = t.Life.Add(Residents.Outside, factory), b = t.Life.Add(Residents.Outside, office), c = t.Life.Add(Residents.Outside, factory);
        var rng = new Random(9);
        Assert.Equal((rng.Next(390, 511), rng.Next(990, 1111)), (t.People.WorkMinute[a], t.People.HomeMinute[a]));
        rng.Next(390, 511);
        Assert.Equal(rng.Next(990, 1111), t.People.HomeMinute[b]);
        Assert.Equal(rng.Next(510, 541), t.People.WorkMinute[b]);
        Assert.Equal((rng.Next(390, 511), rng.Next(990, 1111)), (t.People.WorkMinute[c], t.People.HomeMinute[c]));
    }

    [Fact]
    public void HeadquartersStaff_LeaveBetween830And900_Once()
    {
        var t = new Town();
        var home = t.AddHome(30);
        var office = t.AddFirm(60, industry: IndustryKind.Headquarters);
        for (var i = 0; i < 50; i++) t.Life.Add(home, Residents.None);
        t.Life.FindWork(0, t.Linked());
        for (var m = 0; m < 1440; m++)
        {
            t.Life.CommuteMinute(m);
            if (m is < 510 or > 540) Assert.Empty(t.Told);
            t.Told.Clear();
        }
        Assert.Equal(50, t.Life.Today(office).Due);
    }

    [Fact]
    public void Homes_FillUpAStepAtATime_WhileThereIsDemand()
    {
        var t = new Town();
        int home = t.AddHome(30, capacity: 40), dark = t.AddHome(31, capacity: 40), tiny = t.AddHome(32, capacity: 1);
        t.Darken(dark);
        t.Life.MoveIn(0, 3, t.Linked());
        Assert.Equal(0, t.StaffOf(home).Occupants);
        t.Life.MoveIn(0.1f, 3, t.Linked());
        Assert.Equal((20, 0, 1), (t.StaffOf(home).Occupants, t.StaffOf(dark).Occupants, t.StaffOf(tiny).Occupants));
        for (var i = 0; i < 3; i++) t.Life.MoveIn(0.1f, 3, t.Linked());
        Assert.Equal(40, t.StaffOf(home).Occupants);
    }

    [Theory]
    [InlineData(Town.Main, true)]
    [InlineData(Town.Island, false)] // no road joins it to the works
    public void Commuters_MoveIntoHomesFromWhichTheyCanReachTheirJob(int street, bool moves)
    {
        var t = new Town();
        int home = t.AddHome(30, street: street), firm = t.AddFirm(60);
        var r = t.Life.Add(Residents.Outside, firm);
        t.People.LastDrive[r] = 50;
        t.Life.MoveIn(1, 3, t.Linked(Town.Main, Town.Island));
        Assert.Equal(moves ? (home, 0f) : (Residents.Outside, 50f), (t.People.Home[r], t.People.LastDrive[r]));
        Assert.Equal(1, t.StaffOf(firm).Occupants);
    }

    [Theory]
    [InlineData(1000, 25)]
    [InlineData(7, 7)]
    [InlineData(-5, 0)]
    public void Outsiders_TakeAQuarterOfTheOpenPlaces_WithinTheirLimit(int left, int expected)
    {
        var t = new Town();
        int firm = t.AddFirm(60, capacity: 100), island = t.AddFirm(60, capacity: 100, street: Town.Island);
        t.Life.FindWork(0, t.Linked(Town.Main));
        t.Life.HireOutsiders(left, 3, t.Linked(Town.Main), [], 8);
        Assert.Equal((expected, 0), (t.StaffOf(firm).Occupants, t.StaffOf(island).Occupants));
    }

    [Fact]
    public void ALineFromOutside_BringsPeopleWhereNoRoadDoes_ButOnlyNearItsStations()
    {
        var t = new Town();
        int near = t.AddFirm(60, capacity: 100), far = t.AddFirm(80, capacity: 100);
        t.Life.FindWork(0, t.Linked());
        t.Life.HireOutsiders(1000, 1, t.Linked(), [[new(66, Town.Main - 2)]], walkCells: 8);
        Assert.Equal((25, 0), (t.StaffOf(near).Occupants, t.StaffOf(far).Occupants));
        // each line brings forty at most at this pace
        t.Life.HireOutsiders(1000, 1, t.Linked(), [[new(60, Town.Main), new(80, Town.Main)], [new(80, Town.Main)]], walkCells: 8);
        Assert.Equal((25 + 18, 22 + 19), (t.StaffOf(near).Occupants, t.StaffOf(far).Occupants));
    }

    [Theory]
    [InlineData(100, false, 200)]
    [InlineData(1000, false, 500)]
    [InlineData(1000, true, 700)]
    public void OutsidersHoldTheirShareOfTheJobs(int jobs, bool byMetro, int limit) => Assert.Equal(limit, ResidentLife.OutsiderLimit(jobs, byMetro));

    [Fact]
    public void NobodyIsHiredFromOutside_WhileOneInTwentyIsOutOfWork() =>
        Assert.Equal((true, false), (ResidentLife.HiresOutside(5, 100), ResidentLife.HiresOutside(6, 100)));
}
