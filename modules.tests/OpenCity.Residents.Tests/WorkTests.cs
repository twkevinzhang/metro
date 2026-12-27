namespace OpenCity.Sim.Tests;

/// <summary>To work and home again, and what bad trips lead to.</summary>
public class WorkTests
{
    private static (Town Town, int Home, int Firm) WithStaff(int n, int home = 30)
    {
        var t = new Town();
        int h = t.AddHome(home), f = t.AddFirm(60);
        for (var i = 0; i < n; i++) t.Life.Add(h, f);
        return (t, h, f);
    }

    [Fact]
    public void AWorkday_CountsWhoWasDue_AndWhoMadeIt()
    {
        var (t, home, firm) = WithStaff(10);
        t.CommuteDay();
        var staff = t.Everybody.ToList();
        Assert.All(staff, r => Assert.Equal(ResidentState.ToWork, t.People.State[r]));
        foreach (var r in staff.Take(4)) t.Arrive(r, 20);
        foreach (var r in staff.Skip(4)) t.Fail(r);
        var day = t.Life.Today(firm);
        Assert.Equal((10, 4, 10), (day.Due, day.Arrived, day.CommuteCount));
        Assert.Equal(4 * 20 + 6 * 45, day.CommuteSum, 2);
        Assert.Equal(0.4f, day.Attendance);
        // the homes hear of the same trips, and so does whoever keeps count by kind of industry
        Assert.Equal((10, day.CommuteSum), (t.StaffOf(home).CommuteCountToday, t.StaffOf(home).CommuteSumToday));
        Assert.Equal(day.CommuteSum, t.Told.OfType<Commuted>().Where(c => c.Job == firm).Sum(c => c.Minutes), 2);

        Assert.Equal(day, t.Life.Close(firm));
        Assert.Equal(new WorkDay(0, 0, 0, 0), t.Life.Today(firm));
        Assert.Equal(10, t.StaffOf(firm).Occupants);
    }

    [Theory]
    [InlineData(45, 1)]
    [InlineData(46, 0)]
    public void MoreThanFortyFiveMinutes_IsNotThere(float minutes, int arrived)
    {
        var (t, _, firm) = WithStaff(1);
        t.CommuteDay();
        t.Arrive(0, minutes);
        Assert.Equal(arrived, t.Life.Today(firm).Arrived);
        Assert.Equal(Math.Min(minutes, 45), t.Life.Today(firm).CommuteSum, 2);
        Assert.Equal(ResidentState.Work, t.People.State[0]);
    }

    [Fact]
    public void StillOnLastNightsWayHome_IsDueButNotThere()
    {
        var (t, _, firm) = WithStaff(1);
        t.People.State[0] = ResidentState.ToHome;
        t.CommuteDay();
        Assert.Empty(t.Told);
        Assert.Equal(new WorkDay(1, 0, 0, 0), t.Life.Today(firm));
    }

    [Fact]
    public void TheSick_AreDueButStayAtHome_AndTakeTurns()
    {
        var (t, home, firm) = WithStaff(100);
        t.StaffOf(home).SickShare = 0.08f;
        var off = new int[100];
        for (var day = 0; day < 50; day++)
        {
            t.Clock.Tick = (long)day * SimClock.TicksPerDay;
            foreach (var r in t.Everybody) t.People.State[r] = ResidentState.Home;
            t.CommuteDay();
            var sick = t.Everybody.Where(r => t.People.State[r] == ResidentState.Home).ToList();
            Assert.InRange(sick.Count, 6, 10);
            foreach (var r in sick) off[r]++;
            Assert.Equal(100, t.Life.Close(firm).Due);
        }
        Assert.All(off, n => Assert.InRange(n, 3, 5)); // 8% of 50 days
        Assert.Equal(100, t.StaffOf(firm).Occupants); // nobody loses a job over it
    }

    private static void GoToWork(Town t, int r, bool fail)
    {
        t.People.State[r] = ResidentState.Home;
        t.Life.CommuteMinute(t.People.WorkMinute[r]);
        if (fail) t.Fail(r);
        else t.Arrive(r, 20);
    }

    [Fact]
    public void ThreeBadTripsInARow_CostTheJob()
    {
        var (t, home, firm) = WithStaff(1);
        foreach (var fail in new[] { true, true, false, true, true }) GoToWork(t, 0, fail);
        Assert.Equal(firm, t.People.Job[0]); // the good one in between made up for the first two
        GoToWork(t, 0, true);
        Assert.Equal((Residents.None, 0, 1), (t.People.Job[0], t.StaffOf(firm).Occupants, t.StaffOf(home).Occupants));
        Assert.Equal(0f, t.People.LastDrive[0]);
        Assert.True(t.People.Alive[0]);
    }

    [Fact]
    public void ACommuterWhoQuits_StopsComing()
    {
        var t = new Town();
        var firm = t.AddFirm(60);
        var r = t.Life.Add(Residents.Outside, firm);
        for (var i = 0; i < 3; i++) GoToWork(t, r, fail: true);
        Assert.All(t.Told.OfType<SetsOut>(), s => Assert.Equal((Residents.Outside, firm, VehicleKinds.Commuter), (s.From, s.To, s.Kind)));
        Assert.False(t.People.Alive[r]);
        Assert.Equal(0, t.StaffOf(firm).Occupants);
    }

    [Fact]
    public void ACommuterLaidOffOnTheWayHome_GetsThereFirst()
    {
        var t = new Town();
        var firm = t.AddFirm(60);
        int going = t.Life.Add(Residents.Outside, firm), working = t.Life.Add(Residents.Outside, firm);
        t.People.State[going] = ResidentState.ToHome;
        t.People.State[working] = ResidentState.Work;
        t.Life.LayOff(firm, keep: 0);
        Assert.Equal((true, false, 0), (t.People.Alive[going], t.People.Alive[working], t.StaffOf(firm).Occupants));
        t.Arrive(going, 20);
        Assert.False(t.People.Alive[going]);
        Assert.Equal(0, t.StaffOf(firm).Occupants);
    }

    [Fact]
    public void LayOff_KeepsAsManyAsItIsTold()
    {
        var (t, home, firm) = WithStaff(10);
        t.Life.LayOff(firm, keep: 4);
        Assert.Equal((4, 10), (t.StaffOf(firm).Occupants, t.StaffOf(home).Occupants));
        Assert.Equal([6, 7, 8, 9], t.Everybody.Where(r => t.People.Job[r] == firm));
    }

    [Fact]
    public void MoveOut_KeepsTheLongestResidents_AndFreesTheirJobs()
    {
        var (t, home, firm) = WithStaff(10);
        t.Life.MoveOut(home, keep: 4);
        Assert.Equal((4, 4), (t.StaffOf(firm).Occupants, t.StaffOf(home).Occupants));
        Assert.Equal([0, 1, 2, 3], t.Everybody);
    }

    [Fact]
    public void Evict_SendsResidentsAway_AndStaffHome()
    {
        var t = new Town();
        int home = t.AddHome(30), other = t.AddHome(40), firm = t.AddFirm(60);
        int leaves = t.Life.Add(home, firm), stays = t.Life.Add(other, firm), outsider = t.Life.Add(Residents.Outside, firm);
        (t.People.LastDrive[stays], t.People.WorkRide[stays]) = (30, ShopMode.Car);
        t.Life.Evict(home);
        Assert.Equal((false, 0, 2), (t.People.Alive[leaves], t.StaffOf(home).Occupants, t.StaffOf(firm).Occupants));
        t.Life.Evict(firm);
        Assert.Equal((true, false, 0), (t.People.Alive[stays], t.People.Alive[outsider], t.StaffOf(firm).Occupants));
        Assert.Null(t.People.WorkRide[stays]);
        Assert.Equal((Residents.None, 0f, 1), (t.People.Job[stays], t.People.LastDrive[stays], t.StaffOf(other).Occupants));
    }

    [Fact]
    public void FiveMidnightsWithoutAJob_AndTheyLeave()
    {
        var t = new Town();
        var home = t.AddHome(30);
        int seeks = t.Life.Add(home, Residents.None), retired = t.Life.Add(home, Residents.None, worker: false);
        for (var i = 0; i < 4; i++) t.Life.JoblessLeave();
        Assert.True(t.People.Alive[seeks]);
        t.Life.JoblessLeave();
        Assert.Equal((false, true, 1), (t.People.Alive[seeks], t.People.Alive[retired], t.StaffOf(home).Occupants));
    }

    /// <summary>A trip that ends where it starts is over within the very call that announces it.</summary>
    [Fact]
    public void ATripMayBeOverAtOnce()
    {
        var (t, _, firm) = WithStaff(3);
        t.Answer = e => { if (e is SetsOut s) t.Life.TripEnded(s.Token, false, 0); };
        t.CommuteDay();
        Assert.Equal((3, 3), (t.Life.Today(firm).Due, t.Life.Today(firm).Arrived));
        Assert.All(t.Everybody, r => Assert.Equal(ResidentState.Home, t.People.State[r])); // there and back
    }

    [Fact]
    public void TheWorkplaceKnowsHowItsStaffCame_AndKeepsItForADay()
    {
        var (t, home, firm) = WithStaff(7);
        t.CommuteDay();
        var staff = t.Everybody.ToList();
        t.Life.GoesWithoutCar(staff[6], ShopMode.Walk);
        t.Arrive(staff[6], 10);
        t.Life.GoesWithoutCar(staff[0], ShopMode.Metro);
        t.Life.GoesWithoutCar(staff[1], ShopMode.Metro);
        t.Life.GoesWithoutCar(staff[2], ShopMode.Bus);
        // a passenger who gave the ride up drove the rest of the way; one who never got there came by nothing
        t.Life.GoesWithoutCar(staff[3], ShopMode.Bus);
        t.Life.ChangedToCar(t.People.Token(staff[3]));
        foreach (var r in staff.Take(5)) t.Arrive(r, 20);
        t.Fail(staff[5]);
        Assert.Equal([2, 1, 2, 1, 0], t.StaffOf(firm).CameBy);
        Assert.Equal([0, 0, 0, 0, 0], t.StaffOf(home).CameBy);

        t.Life.Close(firm);
        Assert.Equal([0, 0, 0, 0, 0], t.StaffOf(firm).CameBy);
        Assert.Equal([2, 1, 2, 1, 0], t.StaffOf(firm).CameByYesterday);
        t.Life.Close(firm);
        Assert.Equal([0, 0, 0, 0, 0], t.StaffOf(firm).CameByYesterday);
    }

    [Fact]
    public void ABadDrive_IsRemembered_AndFadesWithEveryRide()
    {
        var (t, home, _) = WithStaff(1);
        t.Life.CommuteMinute(t.People.WorkMinute[0]);
        Assert.Equal(0, t.Told.OfType<SetsOut>().Last().RememberedDrive);
        t.Life.GoesByCar(0, road: true);
        t.Arrive(0, 40);
        Assert.Equal(40, t.People.LastDrive[0], 3);

        t.Life.CommuteMinute(t.People.HomeMinute[0]);
        var back = t.Told.OfType<SetsOut>().Last();
        Assert.Equal((home, true), (back.To, back.Commute));
        Assert.Equal(400, back.RememberedDrive, 2); // 40 game minutes, in physics seconds
        t.Life.GoesWithoutCar(0, ShopMode.Metro);
        t.Life.SetOff(0, commute: true);
        t.Arrive(0, 10);
        Assert.Equal(38, t.People.LastDrive[0], 3);
        Assert.Equal(ShopMode.Metro, t.People.Ride[0]);
    }

    [Fact]
    public void NoWayOut_IsNotABadDrive()
    {
        var (t, _, _) = WithStaff(1);
        t.People.LastDrive[0] = 20;
        t.People.Drives[0] = true;
        t.Life.CommuteMinute(t.People.WorkMinute[0]);
        t.Life.NoWayOut(0);
        t.Fail(0);
        Assert.Equal((20f, 1), (t.People.LastDrive[0], (int)t.People.FailDays[0]));
    }

    [Fact]
    public void Count_TellsApartWhoLivesAndWhoWorksWhere()
    {
        var t = new Town();
        int home = t.AddHome(30), firm = t.AddFirm(60);
        t.Life.Add(home, firm);
        t.People.Job[t.Life.Add(home, Residents.None)] = Residents.Outside;
        t.Life.Add(home, Residents.None);
        t.Life.Add(home, Residents.None, worker: false);
        t.Life.Add(Residents.Outside, firm);
        Assert.Equal(new Census(Population: 4, Employed: 2, Unemployed: 1, Outsiders: 1, OutsideJobs: 1), t.Life.Count());

        t.People.State[0] = ResidentState.Work;
        t.People.State[3] = ResidentState.ToShop;
        int[] inside = [], jobless = [];
        t.Life.CountByBuilding(ref inside, ref jobless);
        Assert.Equal([2, 1], inside);
        Assert.Equal([1, 0], jobless);
    }

    [Fact]
    public void WhoeverCannotGetThere_StaysHome_AndGivesUpInTheEnd()
    {
        var (t, home, firm) = WithStaff(1);
        for (var day = 1; day <= ResidentSpecs.FailsToQuit; day++)
        {
            t.CommuteDay();
            Assert.Equal(firm, t.Life.BoundFor(t.People.Token(0)));
            t.Life.StaysHome(t.People.Token(0));
            Assert.Equal((ResidentState.Home, 0), (t.People.State[0], t.Life.Today(firm).Arrived));
        }
        Assert.Equal((Residents.None, home), (t.People.Job[0], t.People.Home[0]));
        // somebody from outside is gone then
        var r = t.Life.Add(Residents.Outside, firm);
        t.People.FailDays[r] = ResidentSpecs.FailsToQuit - 1;
        t.People.State[r] = ResidentState.ToWork;
        var token = t.People.Token(r);
        t.Life.StaysHome(token);
        Assert.False(t.People.TryResolve(token, out _));
        Assert.Contains(new LeftCity(token), t.Told);
    }

    [Fact]
    public void AFirmWithoutPower_KeepsItsStaffAtHome_AndLosesThemInTheEnd()
    {
        var (t, home, firm) = WithStaff(1);
        t.Darken(firm);
        for (var day = 1; day <= ResidentSpecs.FailsToQuit; day++)
        {
            t.AtMidnight(day);
            t.CommuteDay();
            Assert.Equal(ResidentState.Home, t.People.State[0]);
            Assert.Equal((1, 0f), (t.StaffOf(home).IdleToday, t.Life.Today(firm).Attendance));
            // nobody was stuck in traffic
            Assert.Equal(0, t.Life.Close(home).CommuteCount);
            t.Life.Close(firm);
        }
        Assert.Equal(Residents.None, t.People.Job[0]);
        var share = new float[0];
        t.Life.ShareAtWork(ref share);
        Assert.Equal((0f, 1f), (share[home], share[firm]));
    }
}
