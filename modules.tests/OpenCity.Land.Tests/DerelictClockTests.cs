namespace OpenCity.Sim.Tests;

public class DerelictClockTests
{
    [Fact]
    public void BadDays_CountOnlyInARow()
    {
        var s = new LandState();
        DerelictClock.CloseDay(s, bad: true);
        DerelictClock.CloseDay(s, bad: true);
        Assert.Equal(2, s.BadDays);
        DerelictClock.CloseDay(s, bad: false);
        Assert.Equal(0, s.BadDays);
    }

    [Theory]
    [InlineData(ExitReason.Utilities)]
    [InlineData(ExitReason.Attendance)]
    [InlineData(ExitReason.Commute)]
    public void TheyGoOnTheFourthBadDay_WhateverTheReason(ExitReason exit)
    {
        Assert.False(DerelictClock.GivesUp(new LandState { BadDays = 3, Exit = exit }));
        Assert.True(DerelictClock.GivesUp(new LandState { BadDays = 4, Exit = exit }));
    }

    [Fact]
    public void Derelict_StaysDerelict()
    {
        var s = new LandState { BadDays = 4 };
        DerelictClock.Abandon(s);
        Assert.True(s.Abandoned);
    }
}
