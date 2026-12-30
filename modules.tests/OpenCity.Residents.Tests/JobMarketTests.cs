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
    public void TheNearestFirm_FillsUpFirst()
    {
        var t = new Town();
        int west = t.AddHome(30), east = t.AddHome(120);
        int near = t.AddFirm(40, capacity: 60), far = t.AddFirm(130);
        for (var i = 0; i < 100; i++) t.Life.Add(i < 80 ? west : east, Residents.None);
        t.Life.FindWork(0, t.Linked());
        Assert.Equal((60, 40), (t.StaffOf(near).Occupants, t.StaffOf(far).Occupants));
        Assert.All(t.Everybody.Where(r => t.People.Home[r] == east), r => Assert.Equal(far, t.People.Job[r]));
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
        for (var step = 0; step < 2; step++) t.Life.FindWork(taken + t.Life.Count().OutsideJobs, leadsOut ? t.Linked(Town.Main) : t.Linked(Town.Island));
        Assert.Equal(expected, t.Life.Count().OutsideJobs);
    }

    [Fact]
    public void Hours_AreSpreadEvenly()
    {
        var t = new Town();
        var firm = t.AddFirm(60);
        for (var i = 0; i < 1210; i++) t.Life.Add(Residents.Outside, firm);
        var staff = t.Everybody.ToList();
        Assert.All(staff.GroupBy(r => t.People.WorkMinute[r]), g => { Assert.InRange(g.Key, 390, 510); Assert.InRange(g.Count(), 7, 13); });
        Assert.All(staff.GroupBy(r => t.People.HomeMinute[r]), g => { Assert.InRange(g.Key, 990, 1110); Assert.InRange(g.Count(), 7, 13); });
        Assert.Equal((121, 121), (staff.Select(r => t.People.WorkMinute[r]).Distinct().Count(), staff.Select(r => t.People.HomeMinute[r]).Distinct().Count()));
    }

    [Fact]
    public void ElevenNewcomersInTwenty_Work()
    {
        var t = new Town();
        t.AddHome(30, capacity: 200);
        for (var i = 0; i < 6; i++) t.Life.MoveIn(1, t.Linked());
        Assert.InRange(t.Everybody.Count(r => t.People.Worker[r]) / (double)t.People.AliveCount, 0.54, 0.56);
    }

    [Fact]
    public void HeadquartersStaff_LeaveBetween830And900_Once()
    {
        var t = new Town();
        var home = t.AddHome(30);
        var office = t.AddFirm(60, industry: IndustryKind.Headquarters);
        for (var i = 0; i < 50; i++) t.Life.Grant(t.Life.Add(home, Residents.None), Schooling.University);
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
        t.Life.MoveIn(0, t.Linked());
        Assert.Equal(0, t.StaffOf(home).Occupants);
        t.Life.MoveIn(0.1f, t.Linked());
        Assert.Equal((6, 0, 1), (t.StaffOf(home).Occupants, t.StaffOf(dark).Occupants, t.StaffOf(tiny).Occupants));
        for (var i = 0; i < 6; i++) t.Life.MoveIn(0.1f, t.Linked());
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
        t.Life.MoveIn(1, t.Linked(Town.Main, Town.Island));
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
        t.Life.HireOutsiders(left, t.Linked(Town.Main));
        Assert.Equal((expected, 0), (t.StaffOf(firm).Occupants, t.StaffOf(island).Occupants));
    }

    [Fact]
    public void ALineFromOutside_BringsPeopleWhereNoRoadDoes()
    {
        var t = new Town();
        int near = t.AddFirm(60, capacity: 100), far = t.AddFirm(80, capacity: 100);
        t.TrainFromOutside.Add(near);
        t.Life.FindWork(0, t.Linked());
        t.Life.HireOutsiders(1000, t.Linked());
        Assert.Equal((25, 0), (t.StaffOf(near).Occupants, t.StaffOf(far).Occupants));
    }

    [Fact]
    public void Outsiders_TakeThePostThatCostsThemLeast_NotTheFirstOnTheList()
    {
        var t = new Town();
        int first = t.AddFirm(60), cheap = t.AddFirm(80), dear = t.AddFirm(100);
        (t.FromOutside[first], t.FromOutside[cheap], t.FromOutside[dear]) = (20, 12, 30);
        t.Life.FindWork(0, t.Linked(Town.Main));
        t.Life.HireOutsiders(10, t.Linked(Town.Main));
        Assert.Equal((0, 10, 0), (t.StaffOf(first).Occupants, t.StaffOf(cheap).Occupants, t.StaffOf(dear).Occupants));
        // no more than forty a step: a quarter of what is open at the cheap one, then the next
        t.Life.HireOutsiders(1000, t.Linked(Town.Main));
        Assert.Equal((17, 33, 0), (t.StaffOf(first).Occupants, t.StaffOf(cheap).Occupants, t.StaffOf(dear).Occupants));
    }

    [Fact]
    public void AFirmThatCanBeReachedAgain_IsNotLeftWaiting()
    {
        var t = new Town();
        var firm = t.AddFirm(60);
        t.NoSpace.Add(firm);
        t.Life.FindWork(0, t.Linked(Town.Main));
        t.Life.HireOutsiders(10, t.Linked(Town.Main));
        t.NoSpace.Clear();
        t.Life.HireOutsiders(10, t.Linked(Town.Main));
        Assert.Equal(10, t.StaffOf(firm).Occupants);
    }

    /// <summary>The money for the car counts as well as the time, and so does parking it.</summary>
    [Fact]
    public void WhoHasTheWorstWayToWork_MovesInFirst()
    {
        var t = new Town { DriveMoney = 3, ParkingMinutes = 3 };
        int home = t.AddHome(30, capacity: 6), firm = t.AddFirm(60);
        int train = t.Life.Add(Residents.Outside, firm), car = t.Life.Add(Residents.Outside, firm), quick = t.Life.Add(Residents.Outside, firm);
        (t.People.WorkRide[train], t.People.LastCommute[train]) = (ShopMode.Metro, 30);
        (t.People.WorkRide[car], t.People.LastCommute[car]) = (ShopMode.Car, 25);
        (t.People.WorkRide[quick], t.People.LastCommute[quick]) = (ShopMode.Car, 10);
        var moved = new List<int>();
        for (var step = 0; step < 6; step++)
        {
            t.Life.MoveIn(1, t.Linked(Town.Main));
            moved.AddRange(new[] { train, car, quick }.Where(r => t.People.Home[r] == home && !moved.Contains(r)));
        }
        Assert.Equal([car, train, quick], moved);
    }

    [Theory]
    [InlineData(100, false, 200)]
    [InlineData(1000, false, 500)]
    [InlineData(1000, true, 700)]
    public void OutsidersHoldTheirShareOfTheJobs(int jobs, bool wideOpen, int limit) => Assert.Equal(limit, ResidentLife.OutsiderLimit(jobs, wideOpen));

    [Fact]
    public void NobodyIsHiredFromOutside_WhileOneInTwentyIsOutOfWork() =>
        Assert.Equal((true, false), (ResidentLife.HiresOutside(5, 100), ResidentLife.HiresOutside(6, 100)));

    [Fact]
    public void Hireable_AreThoseSchooledEnough_WhoHoldNoJobThatGood()
    {
        var t = new Town();
        var home = t.AddHome(30);
        int factory = t.AddFirm(40), chips = t.AddFirm(41, industry: IndustryKind.Electronics), office = t.AddFirm(42, industry: IndustryKind.Headquarters);
        void Add(Schooling level, int job, bool worker = true) => t.Life.Grant(t.Life.Add(home, job, worker), level);
        Add(Schooling.University, Residents.None);
        Add(Schooling.University, factory);
        Add(Schooling.University, chips);
        Add(Schooling.University, office);
        Add(Schooling.University, Residents.Outside);
        Add(Schooling.HighSchool, Residents.None);
        Add(Schooling.Elementary, Residents.None);
        Add(Schooling.University, Residents.None, worker: false);
        t.Life.Add(Residents.Outside, factory);
        Assert.Equal(4, t.Life.Hireable(Schooling.HighSchool)); // jobless, factory, out of town, and the high-school leaver
        Assert.Equal(4, t.Life.Hireable(Schooling.University)); // jobless, factory, chips, out of town
    }

    [Fact]
    public void TheUnschooled_AndOutsiders_AreNotTakenOnWhereSchoolingIsAsked()
    {
        var t = new Town();
        var home = t.AddHome(30);
        int chips = t.AddFirm(31, industry: IndustryKind.Electronics), office = t.AddFirm(32, industry: IndustryKind.Headquarters), factory = t.AddFirm(120);
        for (var i = 0; i < 10; i++) t.Life.Add(home, Residents.None);
        t.Life.FindWork(0, t.Linked(Town.Main));
        t.Life.HireOutsiders(1_000, t.Linked(Town.Main));
        Assert.Equal((0, 0), (t.StaffOf(chips).Occupants, t.StaffOf(office).Occupants));
        Assert.True(t.StaffOf(factory).Occupants > 10); // the ten residents, and people from outside
    }

    [Fact]
    public void AGraduate_TakesTheBestPostThereIs_AndAnyPostWhenThereIsNone()
    {
        var t = new Town();
        var home = t.AddHome(30);
        int factory = t.AddFirm(31), office = t.AddFirm(130, capacity: 1, industry: IndustryKind.Headquarters);
        int a = t.Life.Add(home, Residents.None), b = t.Life.Add(home, Residents.None);
        t.Life.Grant(a, Schooling.University);
        t.Life.Grant(b, Schooling.University);
        t.Life.FindWork(0, t.Linked());
        Assert.Equal((office, factory), (t.People.Job[a], t.People.Job[b]));
    }

    [Fact]
    public void WhoHasLearnedMore_MovesToABetterPost_FromHomeOnly()
    {
        var t = new Town();
        var home = t.AddHome(30);
        int factory = t.AddFirm(31), other = t.AddFirm(33), chips = t.AddFirm(130, industry: IndustryKind.Electronics);
        int a = t.Life.Add(home, factory), b = t.Life.Add(home, factory), c = t.Life.Add(home, factory);
        t.Life.Grant(a, Schooling.HighSchool);
        t.Life.Grant(b, Schooling.HighSchool);
        t.People.State[b] = ResidentState.Work;
        t.Life.FindWork(0, t.Linked());
        t.Life.SwitchJobs();
        Assert.Equal((chips, factory, factory), (t.People.Job[a], t.People.Job[b], t.People.Job[c]));
        Assert.Equal((2, 0, 1), (t.StaffOf(factory).Occupants, t.StaffOf(other).Occupants, t.StaffOf(chips).Occupants));
        t.People.State[b] = ResidentState.Home;
        t.Life.FindWork(0, t.Linked());
        t.Life.SwitchJobs();
        Assert.Equal(chips, t.People.Job[b]);
        Assert.Equal(1, t.StaffOf(factory).Occupants);
    }

    [Fact]
    public void HeadquartersStaffWhoSwitchIn_KeepOfficeHours()
    {
        var t = new Town();
        var home = t.AddHome(30);
        int factory = t.AddFirm(31), office = t.AddFirm(40, industry: IndustryKind.Headquarters);
        var r = t.Life.Add(home, factory);
        t.Life.Grant(r, Schooling.University);
        t.Life.FindWork(0, t.Linked());
        t.Life.SwitchJobs();
        Assert.Equal(office, t.People.Job[r]);
        Assert.InRange(t.People.WorkMinute[r], ResidentSpecs.HeadquartersWorkFrom, ResidentSpecs.HeadquartersWorkTo);
    }

    [Fact]
    public void WithOnlyPostsForGraduatesInTown_TheUnschooledWorkOutOfTown()
    {
        var t = new Town();
        var home = t.AddHome(30);
        t.AddFirm(40, industry: IndustryKind.Headquarters);
        var r = t.Life.Add(home, Residents.None);
        t.Life.FindWork(0, t.Linked(Town.Main));
        Assert.Equal(Residents.Outside, t.People.Job[r]);
    }

    /// <summary>Has everybody look around once on each day of a week.</summary>
    private static void AWeek(Town t)
    {
        for (var day = 0; day < ResidentSpecs.DaysBetweenLooks; day++)
        {
            t.Life.FindWork(0, t.Linked());
            t.ComeHome(day);
            t.Life.SwitchJobs();
        }
    }

    [Theory]
    [InlineData(80, true)]   // 50 cells instead of 100
    [InlineData(81, false)]
    public void WhoWorksFarAway_MovesToAnOpenPostHalfAsFar(int cell, bool moves)
    {
        var t = new Town();
        int home = t.AddHome(30), far = t.AddFirm(130), near = t.AddFirm(cell);
        var r = t.Life.Add(home, far);
        AWeek(t);
        Assert.Equal(moves ? near : far, t.People.Job[r]);
        Assert.Equal(moves ? (0, 1) : (1, 0), (t.StaffOf(far).Occupants, t.StaffOf(near).Occupants));
    }

    [Fact]
    public void EachLooksForANearerPost_OnOneDayInSeven()
    {
        var t = new Town();
        int home = t.AddHome(30), far = t.AddFirm(130);
        t.AddFirm(31);
        for (var i = 0; i < 70; i++) t.Life.Add(home, far);
        for (var day = 1; day <= 7; day++)
        {
            t.Life.FindWork(0, t.Linked());
            t.ComeHome(day);
            t.Life.SwitchJobs();
            Assert.Equal(70 - 10 * day, t.StaffOf(far).Occupants);
        }
    }

    [Fact]
    public void NobodyTakesAPostThatAsksForLess_BecauseItIsNearer()
    {
        var t = new Town();
        int home = t.AddHome(30), office = t.AddFirm(130, industry: IndustryKind.Headquarters);
        t.AddFirm(31);
        var r = t.Life.Add(home, office);
        t.Life.Grant(r, Schooling.University);
        AWeek(t);
        Assert.Equal(office, t.People.Job[r]);
    }

    [Fact]
    public void WhoIsNotAtHome_KeepsTheFarPost()
    {
        var t = new Town();
        int home = t.AddHome(30), far = t.AddFirm(130);
        t.AddFirm(31);
        var r = t.Life.Add(home, far);
        t.People.State[r] = ResidentState.Work;
        AWeek(t);
        Assert.Equal(far, t.People.Job[r]);
    }

    [Fact]
    public void WhoWorksOutOfTown_ComesBackToAnyPostTheyAreSchooledFor()
    {
        var t = new Town();
        int home = t.AddHome(30), office = t.AddFirm(31, industry: IndustryKind.Headquarters);
        var r = t.Life.Add(home, Residents.Outside);
        AWeek(t);
        Assert.Equal((Residents.Outside, 0), (t.People.Job[r], t.StaffOf(office).Occupants));
        var factory = t.AddFirm(130);
        AWeek(t);
        Assert.Equal((factory, 1), (t.People.Job[r], t.StaffOf(factory).Occupants));
    }

    [Theory]
    [InlineData(20, false)]
    [InlineData(21, true)]
    public void WhoseLastCommuteTookOver20Minutes_LooksWithoutWaitingForTheirDay(float minutes, bool moves)
    {
        var t = new Town();
        int home = t.AddHome(30), far = t.AddFirm(130), near = t.AddFirm(31);
        var r = t.Life.Add(home, far);
        t.People.LastCommute[r] = minutes;
        t.Life.FindWork(0, t.Linked());
        t.ComeHome(day: r + 1); // not the day this one looks around anyway
        t.Life.SwitchJobs();
        Assert.Equal(moves ? near : far, t.People.Job[r]);
    }

    [Fact]
    public void AfterMoving_TheOldCommuteIsForgotten()
    {
        var t = new Town();
        int home = t.AddHome(30), far = t.AddFirm(130), near = t.AddFirm(60);
        var r = t.Life.Add(home, far);
        t.People.LastCommute[r] = 40;
        t.Life.FindWork(0, t.Linked());
        t.ComeHome(day: r + 1);
        t.Life.SwitchJobs();
        t.AddFirm(31);
        t.Life.FindWork(0, t.Linked());
        t.ComeHome(day: r + 1);
        t.Life.SwitchJobs();
        Assert.Equal(near, t.People.Job[r]);
    }

    [Fact]
    public void ThePostSoonestReached_IsTaken_NotTheNearest()
    {
        var t = new Town();
        int home = t.AddHome(30), near = t.AddFirm(35), far = t.AddFirm(130);
        t.WayTo[near] = (40, float.PositiveInfinity);
        t.WayTo[far] = (60, 15);
        var r = t.Life.Add(home, Residents.None);
        t.Life.FindWork(0, t.Linked());
        Assert.Equal(far, t.People.Job[r]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // nobody hears of a firm behind so many nearer ones
    public void FirmsDownTheLine_AreHeardOf(bool line)
    {
        var t = new Town();
        var home = t.AddHome(30);
        for (var k = 0; k < 8; k++) t.WayTo[t.AddFirm(35 + k)] = (40, float.PositiveInfinity);
        var far = t.AddFirm(130);
        t.WayTo[far] = (60, 15);
        if (line) t.Trains.Add(new(new(127, Town.Main), 8, 500));
        var r = t.Life.Add(home, Residents.None);
        t.Life.FindWork(0, t.Linked());
        Assert.Equal(line, t.People.Job[r] == far);
    }

    [Theory]
    [InlineData(ShopMode.Metro, 30, false)]
    [InlineData(ShopMode.Bus, 30, false)]
    [InlineData(ShopMode.Metro, 31, true)]
    [InlineData(ShopMode.Car, 30, true)]
    public void WhoRidesToWorkInGoodTime_DoesNotLookForAQuickerWay(ShopMode by, float minutes, bool moves)
    {
        var t = new Town();
        int home = t.AddHome(30), far = t.AddFirm(130), near = t.AddFirm(31);
        var r = t.Life.Add(home, far);
        (t.People.WorkRide[r], t.People.LastCommute[r]) = (by, minutes);
        AWeek(t);
        Assert.Equal(moves ? near : far, t.People.Job[r]);
    }

    [Fact]
    public void WhoRidesToWork_StillTakesABetterPost()
    {
        var t = new Town();
        int home = t.AddHome(30), factory = t.AddFirm(60), chips = t.AddFirm(130, industry: IndustryKind.Electronics);
        var r = t.Life.Add(home, factory);
        t.Life.Grant(r, Schooling.HighSchool);
        (t.People.WorkRide[r], t.People.LastCommute[r]) = (ShopMode.Metro, 10);
        t.Life.FindWork(0, t.Linked());
        t.Life.SwitchJobs();
        Assert.Equal(chips, t.People.Job[r]);
    }

    /// <summary>The far firm is 10 minutes away on empty roads. If the drive took four times that, the other one's 6 will be 24.</summary>
    [Theory]
    [InlineData(6, false)]
    [InlineData(5, true)]
    public void HowQuickAFirmLooksAtNight_IsReckonedWithTheJamOfTheMorning(float other, bool moves)
    {
        var t = new Town();
        int home = t.AddHome(30), far = t.AddFirm(130), near = t.AddFirm(60);
        t.WayTo[far] = (10, float.PositiveInfinity);
        t.WayTo[near] = (other, float.PositiveInfinity);
        var r = t.Life.Add(home, far);
        (t.People.WorkRide[r], t.People.LastCommute[r]) = (ShopMode.Car, 40);
        AWeek(t);
        Assert.Equal(moves ? near : far, t.People.Job[r]);
    }

    [Fact]
    public void WhenManyLookAround_TheRestDoSoInTheNextStep()
    {
        var t = new Town();
        var home = t.AddHome(30, capacity: 1000);
        var near = t.AddFirm(31, capacity: 1000);
        for (var k = 0; k < 100; k++) t.Life.Add(home, t.AddFirm(100));
        foreach (var r in t.Everybody) t.People.LastCommute[r] = 40;
        t.ComeHome(0);
        t.Life.FindWork(0, t.Linked());
        t.Life.SwitchJobs();
        Assert.InRange(t.StaffOf(near).Occupants, ResidentSpecs.FirmsLookedUpPerStep / 2, ResidentSpecs.FirmsLookedUpPerStep);
        t.Life.FindWork(0, t.Linked());
        t.Life.SwitchJobs();
        Assert.Equal(100, t.StaffOf(near).Occupants);
    }

    // ---- where people need a space for the car ----

    [Fact]
    public void AFirmWithoutASpace_IsTakenOnlyByThoseWhoCanRideThere()
    {
        var t = new Town();
        int home = t.AddHome(30), full = t.AddFirm(50, 1), other = t.AddFirm(90, 1);
        t.NoSpace.Add(full);
        var a = t.Life.Add(home, Residents.None);
        t.Life.FindWork(0, t.Linked());
        Assert.Equal(other, t.People.Job[a]);
        Assert.Equal([(a, other, ShopMode.Car)], t.Hired);
        t.WayTo[full] = (5, 20);
        var b = t.Life.Add(home, Residents.None);
        t.Trains.Add(new(new(50, Town.Main), 5, 60));
        t.Life.FindWork(0, t.Linked());
        Assert.Equal(full, t.People.Job[b]);
    }

    [Fact]
    public void JoblessTakeWorkOutOfTown_WhenNoFirmCanBeReached()
    {
        var t = new Town();
        int home = t.AddHome(30), full = t.AddFirm(90);
        t.NoSpace.Add(full);
        var r = t.Life.Add(home, Residents.None);
        t.Life.FindWork(0, t.Linked(Town.Main));
        Assert.Equal(Residents.Outside, t.People.Job[r]);
        t.Life.HireOutsiders(100, t.Linked(Town.Main));
        Assert.Equal(0, t.StaffOf(full).Occupants);
    }

    // ---- money ----

    [Theory]
    [InlineData(0, false)]
    [InlineData(6, true)]
    public void OfTwoPosts_TheOneThatCostsLess_IsTaken(float driveMoney, bool rides)
    {
        var t = new Town { DriveMoney = driveMoney };
        int home = t.AddHome(30), byRoad = t.AddFirm(35), byTrain = t.AddFirm(130);
        t.WayTo[byRoad] = (15, float.PositiveInfinity);
        t.WayTo[byTrain] = (100, 18);
        var r = t.Life.Add(home, Residents.None);
        t.Life.FindWork(0, t.Linked());
        Assert.Equal(rides ? byTrain : byRoad, t.People.Job[r]);
    }

    /// <summary>Forty minutes by car now: with the money for it added on, a train may take that much longer.</summary>
    [Theory]
    [InlineData(22, 0, false)]
    [InlineData(22, 6, true)]
    [InlineData(24, 6, false)]
    public void ToChangeJobs_TheWayHasToCostHalf(float byTrain, float driveMoney, bool moves)
    {
        var t = new Town { DriveMoney = driveMoney };
        int home = t.AddHome(30), far = t.AddFirm(130), near = t.AddFirm(60);
        t.WayTo[near] = (100, byTrain);
        var r = t.Life.Add(home, far);
        (t.People.WorkRide[r], t.People.LastCommute[r]) = (ShopMode.Car, 40);
        AWeek(t);
        Assert.Equal(moves ? near : far, t.People.Job[r]);
    }

    /// <summary>Rounded down, a quarter of the last three places would be nobody, and a small firm never full enough to grow.</summary>
    [Theory]
    [InlineData(10)]
    [InlineData(6)]
    [InlineData(1)]
    public void ASmallFirm_FillsUpWithOutsidersAlone(int capacity)
    {
        var t = new Town();
        var firm = t.AddFirm(40, capacity: capacity);
        for (var step = 0; step < 12; step++)
        {
            t.Life.FindWork(0, t.Linked());
            t.Life.HireOutsiders(1000, t.Linked(Town.Main));
        }
        Assert.Equal(capacity, t.StaffOf(firm).Occupants);
    }
}
