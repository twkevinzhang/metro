using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public sealed class AutosavePlanTests
{
    private const long Hour = 60 * SimClock.TicksPerGameMinute, Day = 24 * Hour;

    private static AutosavePlan Begun(bool bare = false)
    {
        var p = new AutosavePlan();
        p.Begin(10 * Hour, orders: 7, now: 0, bare);
        return p;
    }

    [Fact]
    public void Midnight_SavesOncePerDay()
    {
        var p = Begun();
        Assert.False(p.Midnight(Day - 1, 7, 1000));
        Assert.True(p.Midnight(Day, 7, 1001));
        Assert.False(p.Midnight(Day + 5, 7, 5000));
        Assert.True(p.Midnight(2 * Day, 7, 5001));
    }

    [Fact]
    public void Midnight_WaitsForTheNextOne_WhenTheLastSaveIsUnderFiveMinutesOld()
    {
        var p = Begun();
        Assert.False(p.Midnight(Day, 7, 240));
        Assert.False(p.Midnight(Day + Hour, 7, 400)); // not in the middle of the day
        Assert.True(p.Midnight(2 * Day, 7, 480));
        Assert.False(p.Midnight(3 * Day, 7, 720));
        Assert.True(p.Midnight(4 * Day, 7, 960));
    }

    [Fact]
    public void Leaving_SavesOnlyWhatWouldBeLost()
    {
        var p = Begun();
        Assert.False(p.Leaving(10 * Hour + 20, 7));
        Assert.True(p.Leaving(10 * Hour + 20, 8)); // built something
        Assert.True(p.Leaving(11 * Hour, 7)); // or watched it for an hour
        p.Saved(11 * Hour, 8);
        Assert.False(p.Leaving(11 * Hour, 8));
    }

    [Fact]
    public void AnEmptyMap_IsNotSaved_UntilSomethingIsBuilt()
    {
        var p = Begun(bare: true);
        Assert.False(p.Midnight(Day, 7, 1000));
        Assert.False(p.Leaving(Day, 7));
        Assert.True(p.Leaving(Day, 8));
        Assert.True(p.Midnight(2 * Day, 8, 2000));
        p.Saved(2 * Day, 8);
        Assert.True(p.Leaving(3 * Day, 8));
    }
}
