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

    private static LandState Derelict(params bool[] nights)
    {
        var s = new LandState { BadDays = 4, Exit = ExitReason.Commute };
        DerelictClock.Abandon(s);
        foreach (var mended in nights) DerelictClock.CloseEmptyDay(s, mended);
        return s;
    }

    [Fact]
    public void TheyComeBack_OnTheFourthGoodDayInARow()
    {
        Assert.False(DerelictClock.ComesBack(Derelict(true, true, true)));
        Assert.False(DerelictClock.ComesBack(Derelict(true, true, true, false, true)));
        Assert.True(DerelictClock.ComesBack(Derelict(false, true, true, true, true)));
    }

    [Fact]
    public void WhoeverComesBack_StartsAfresh()
    {
        var s = Derelict(true, true, true, true);
        s.Level = 3;
        DerelictClock.Reopen(s);
        Assert.Equal((false, 0, -1, ExitReason.None, 0, 0, (byte)3), (s.Abandoned, s.BadDays, s.GoodDays, s.Exit, s.EmptyDays, s.MendedDays, s.Level));
    }

    [Fact]
    public void AfterSevenDaysEmpty_ItIsPastSaving_UnlessThingsAreLookingUp()
    {
        Assert.False(DerelictClock.IsLost(Derelict(false, false, false, false, false, false)));
        Assert.True(DerelictClock.IsLost(Derelict(false, false, false, false, false, false, false)));
        Assert.False(DerelictClock.IsLost(Derelict(false, false, false, false, false, false, true)));
    }
}
