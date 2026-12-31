namespace OpenCity.Sim.Tests;

/// <summary>The places at the freight station.</summary>
public class RailheadTests
{
    private readonly SimClock _clock = new();

    [Fact]
    public void TwoHundredADay_AHundredOfThemInbound()
    {
        var rail = new Railhead(_clock);
        for (var i = 0; i < 100; i++) rail.Leaves(i, inbound: true);
        Assert.Equal((false, true), (rail.TakesIn, rail.TakesOut));
        for (var i = 100; i < 200; i++) rail.Leaves(i, inbound: false);
        Assert.Equal((false, false, 200), (rail.TakesIn, rail.TakesOut, rail.Taken));
        // only what leaves town counts, and only once it is there
        for (var i = 0; i < 150; i++) rail.Ended(i, failed: false);
        Assert.Equal(50, rail.Exports);
        Assert.Equal(50, rail.CloseDay());
        Assert.Equal((0, 0, 50, 100, true), (rail.Taken, rail.Exports, rail.OutYesterday, rail.InYesterday, rail.TakesIn));
        rail.Ended(199, failed: false);
        Assert.Equal((0, 1), (rail.Taken, rail.Exports));
    }

    [Fact]
    public void ALorryThatNeverGetsThere_GivesItsPlaceBack_ButNotOneOfAnotherDay()
    {
        var rail = new Railhead(_clock);
        rail.Leaves(-7, inbound: false);
        rail.Leaves(-8, inbound: true);
        rail.Leaves(-9, inbound: true);
        rail.Ended(-7, failed: true);
        rail.Ended(-8, failed: true);
        rail.Ended(-8, failed: true);
        rail.Ended(1234, failed: true);
        Assert.Equal((0, 1, 0), (rail.Out, rail.In, rail.Exports));
        rail.CloseDay();
        _clock.Tick += SimClock.TicksPerDay;
        rail.Leaves(-10, inbound: true);
        rail.Ended(-9, failed: true);
        Assert.Equal(1, rail.In);
    }

    [Fact]
    public void ASaveKeepsTheDay_WithoutTheLorriesOnTheRoad()
    {
        var rail = new Railhead(_clock);
        for (var i = 0; i < 5; i++) rail.Leaves(i, inbound: i < 2);
        rail.Ended(0, failed: false);
        rail.Ended(4, failed: false);
        var back = new Railhead(_clock);
        back.Restore(rail.Capture());
        Assert.Equal((1, 1, 1), (back.Out, back.In, back.Exports));
    }
}
