namespace OpenCity.Sim.Tests;

/// <summary>Going to school: who gets a seat, how long it takes, and what a home makes of it.</summary>
public class SchoolTests
{
    private static Schools Open(Town t, int elementary, int high, int university, int[] nearElementary, int[] nearHigh)
    {
        bool[] e = new bool[Grid.CellCount], h = new bool[Grid.CellCount];
        foreach (var id in nearElementary) e[Grid.Index(t.Lot(id).Cell)] = true;
        foreach (var id in nearHigh) h[Grid.Index(t.Lot(id).Cell)] = true;
        return new(elementary, high, university, e, h);
    }

    private static int At(Town t, Schooling s) => t.Everybody.Count(r => t.People.Schooled[r] == s);

    [Fact]
    public void Newcomers_AndCommutersFromOutside_HaveNoSchooling()
    {
        var t = new Town();
        int home = t.AddHome(30), firm = t.AddFirm(40);
        var a = t.Life.Add(home, Residents.None);
        var b = t.Life.Add(Residents.Outside, firm);
        Assert.Equal((Schooling.None, Schooling.None), (t.People.Schooled[a], t.People.Schooled[b]));
    }

    [Fact]
    public void SeatsLimitEachIntake_ThreeDaysEach()
    {
        var t = new Town();
        var home = t.AddHome(30, capacity: 700);
        for (var i = 0; i < 700; i++) t.Life.Add(home, Residents.None, worker: i % 2 == 0);
        var s = Open(t, 600, 0, 0, [home], []);
        t.Life.SchoolDay(0, s);
        Assert.Equal(new SchoolCount(600, 600, 100, 0, 0), t.Life.CountSchool(Schooling.Elementary, s));
        t.Life.SchoolDay(1, s);
        t.Life.SchoolDay(2, s);
        Assert.Equal(0, At(t, Schooling.Elementary));
        Assert.Equal(600, t.Life.CountSchool(Schooling.Elementary, s).GraduatingTomorrow);
        t.Life.SchoolDay(3, s);
        Assert.Equal(600, At(t, Schooling.Elementary));
        for (var d = 4; d <= 6; d++) t.Life.SchoolDay(d, s);
        Assert.Equal(700, At(t, Schooling.Elementary));
    }

    [Fact]
    public void FromNothingToUniversity_TakesThirteenDays()
    {
        var t = new Town();
        var home = t.AddHome(30);
        var r = t.Life.Add(home, Residents.None);
        var s = Open(t, 10, 10, 10, [home], [home]);
        for (var d = 0; d <= 12; d++) t.Life.SchoolDay(d, s);
        Assert.Equal(Schooling.HighSchool, t.People.Schooled[r]);
        t.Life.SchoolDay(13, s);
        Assert.Equal(Schooling.University, t.People.Schooled[r]);
        t.Life.SchoolDay(14, s);
        Assert.Equal(Schooling.University, t.People.Schooled[r]);
    }

    [Fact]
    public void OutOfReach_OrWithoutAUniversity_NobodyMovesUp()
    {
        var t = new Town();
        int near = t.AddHome(30), far = t.AddHome(120);
        int a = t.Life.Add(near, Residents.None), b = t.Life.Add(far, Residents.None), c = t.Life.Add(Residents.Outside, t.AddFirm(40));
        var s = Open(t, 10, 10, 0, [near], [near]);
        for (var d = 0; d < 30; d++) t.Life.SchoolDay(d, s);
        Assert.Equal((Schooling.HighSchool, Schooling.None, Schooling.None), (t.People.Schooled[a], t.People.Schooled[b], t.People.Schooled[c]));
        Assert.Equal(new SchoolCount(10, 0, 0, 1, 0), t.Life.CountSchool(Schooling.Elementary, s));
    }

    [Fact]
    public void WhoHasWaitedLongest_GoesFirst_WhateverTheirNumber()
    {
        var t = new Town();
        int home = t.AddHome(30), elsewhere = t.AddHome(120);
        var none = Open(t, 0, 0, 0, [home], []);
        t.Life.Add(elsewhere, Residents.None); // takes the lowest number for now
        var early = t.Life.Add(home, Residents.None);
        t.Life.SchoolDay(0, none);
        t.Life.MoveOut(elsewhere, keep: 0);
        var late = t.Life.Add(home, Residents.None);
        Assert.True(late < early);
        t.Life.SchoolDay(1, none);
        Assert.Equal((0, 1), (t.People.WaitingSince[early], t.People.WaitingSince[late]));
        t.Life.SchoolDay(2, Open(t, 1, 0, 0, [home], []));
        Assert.Equal((true, false), (t.People.Enrolled[early], t.People.Enrolled[late]));
    }

    [Fact]
    public void FewerSeats_TheLatestIntakeStops_AndKeepsItsDays()
    {
        var t = new Town();
        var home = t.AddHome(30);
        int a = t.Life.Add(home, Residents.None), b = t.Life.Add(home, Residents.None);
        t.Life.SchoolDay(0, Open(t, 1, 0, 0, [home], []));
        t.Life.SchoolDay(1, Open(t, 2, 0, 0, [home], []));
        Assert.True(t.People.Enrolled[a] && t.People.Enrolled[b]);
        var one = Open(t, 1, 0, 0, [home], []);
        Assert.Equal(1, t.Life.CountSchool(Schooling.Elementary, one).Seats); // more pupils than seats until midnight: nothing below zero
        Assert.Equal(2, t.Life.CountSchool(Schooling.Elementary, one).Studying);
        t.Life.SchoolDay(2, one);
        Assert.Equal((true, false, (byte)1), (t.People.Enrolled[a], t.People.Enrolled[b], t.People.StudyDays[b]));
        t.Life.SchoolDay(3, one);
        Assert.Equal(Schooling.Elementary, t.People.Schooled[a]);
        Assert.True(t.People.Enrolled[b]); // the seat a left
    }

    [Fact]
    public void HomeOutOfReach_StopsWithoutLosingDays()
    {
        var t = new Town();
        var home = t.AddHome(30);
        var r = t.Life.Add(home, Residents.None);
        t.Life.SchoolDay(0, Open(t, 5, 0, 0, [home], []));
        t.Life.SchoolDay(1, Open(t, 5, 0, 0, [home], []));
        t.Life.SchoolDay(2, Open(t, 5, 0, 0, [], []));
        Assert.Equal((false, (byte)1, -1), (t.People.Enrolled[r], t.People.StudyDays[r], t.People.WaitingSince[r]));
    }

    [Fact]
    public void WhoMovesAway_GivesUpTheSeat_AndTheNextInThatSlotStartsFresh()
    {
        var t = new Town();
        var home = t.AddHome(30);
        var s = Open(t, 1, 0, 0, [home], []);
        var r = t.Life.Add(home, Residents.None);
        t.Life.SchoolDay(0, s);
        t.Life.SchoolDay(1, s);
        t.Life.MoveOut(home, keep: 0);
        Assert.Equal(0, t.Life.CountSchool(Schooling.Elementary, s).Studying);
        var next = t.Life.Add(home, Residents.None);
        Assert.Equal(r, next);
        Assert.Equal((Schooling.None, false, (byte)0, -1), (t.People.Schooled[next], t.People.Enrolled[next], t.People.StudyDays[next], t.People.WaitingSince[next]));
    }

    [Fact]
    public void ACityWithoutSchools_TeachesNobody()
    {
        var t = new Town();
        var home = t.AddHome(30);
        for (var i = 0; i < 50; i++) t.Life.Add(home, Residents.None);
        var s = Open(t, 0, 0, 0, [], []);
        for (var d = 0; d < 10; d++) t.Life.SchoolDay(d, s);
        Assert.Equal(50, At(t, Schooling.None));
        Assert.Equal(new SchoolCount(0, 0, 0, 50, 0), t.Life.CountSchool(Schooling.Elementary, s));
    }

    [Fact]
    public void AHome_IsAsSchooledAsThoseWhoLiveThere()
    {
        var t = new Town();
        int home = t.AddHome(30), empty = t.AddHome(31);
        var levels = new[] { Schooling.None, Schooling.Elementary, Schooling.HighSchool, Schooling.University };
        foreach (var level in levels) t.Life.Grant(t.Life.Add(home, Residents.None), level);
        float[] by = [];
        t.Life.HomeSchooling(ref by);
        Assert.Equal((0f + 0.4f + 0.75f + 1f) / 4, by[home], 5);
        Assert.Equal(0, by[empty]);
    }
}
