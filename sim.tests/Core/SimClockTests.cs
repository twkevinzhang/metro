using OpenCity.Sim;

namespace OpenCity.Sim.Tests.Core;

public class SimClockTests
{
    [Fact]
    public void Advance_OneTick_Adds0_2PhysicsAnd1_2Calendar()
    {
        var c = new SimClock();
        var cal0 = c.CalendarSeconds;
        c.Advance();
        Assert.Equal(0.2, c.PhysicsSeconds, 6);
        Assert.Equal(1.2, c.CalendarSeconds - cal0, 6);
    }

    [Fact]
    public void Start_IsDay0At0600()
    {
        var c = new SimClock();
        Assert.Equal(0, c.Day);
        Assert.Equal(6.0, c.HourOfDay, 6);
    }

    [Fact]
    public void After72000Ticks_DayIs1()
    {
        var c = new SimClock { Tick = 72000 };
        Assert.Equal(1, c.Day);
        Assert.Equal(6.0, c.HourOfDay, 6);
    }

    [Fact]
    public void Sun_BelowHorizonAtMidnight_AboveAtNoon()
    {
        Assert.True(DayCycle.SunElevationDegrees(0) < 0);
        Assert.True(DayCycle.SunElevationDegrees(12) > 45);
    }

    [Fact]
    public void NightFactor_1AtMidnight_0AtNoon()
    {
        Assert.Equal(1f, DayCycle.NightFactor(0), 3);
        Assert.Equal(0f, DayCycle.NightFactor(12), 3);
    }
}
