namespace OpenCity.Sim.Tests;

public class MilestoneTests
{
    /// <summary>So many days alike, the first of them the first of the calendar; returns on how many of them something was reached.</summary>
    private static int Pass(Milestones m, int days, long net, int came = 90, int due = 100, int from = 1) =>
        Enumerable.Range(from, days).Count(d => m.Close(new(net, due, came), d + 1));

    [Fact]
    public void AWholeWeek_IsNeeded_AndThenItIsReachedOnce()
    {
        var m = new Milestones();
        Assert.Equal(0, Pass(m, 6, 60_000));
        Assert.Equal((false, 0), (m.Counts, m.Reached[0]));
        Assert.Equal(1, Pass(m, 3, 60_000, from: 7));
        // both stages that night, the day that begins being the eighth
        Assert.Equal([8, 8, 0, 0], m.Reached);
    }

    [Fact]
    public void EarningsAlone_DoNotDo_NorDoPeopleAtWorkAlone()
    {
        var jammed = new Milestones();
        Assert.Equal(0, Pass(jammed, 20, 200_000, came: 79));
        var poor = new Milestones();
        Assert.Equal(0, Pass(poor, 20, 29_999));
        var idle = new Milestones();
        Assert.Equal(0, Pass(idle, 20, 200_000, came: 0, due: 0));
        Assert.Null(idle.AtWork);
        Assert.Equal(1, Pass(new(), 20, 30_000, came: 80));
    }

    [Fact]
    public void PeopleAreCounted_NotTheSharesOfTheDays()
    {
        var m = new Milestones();
        // a day on which one of two came weighs little beside six on which nearly all of a thousand did
        Pass(m, 6, 40_000, came: 850, due: 1_000);
        Assert.True(m.Close(new(40_000, 2, 0), 8));
    }

    [Fact]
    public void WhatIsReached_StaysReached()
    {
        var m = new Milestones();
        Pass(m, 7, 80_000);
        Assert.Equal(0, Pass(m, 10, -5_000, from: 8));
        Assert.Equal([8, 8, 8, 0], m.Reached);
        Assert.Equal(-5_000, m.Net);
    }
}
