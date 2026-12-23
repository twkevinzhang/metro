using OpenCity.Sim;

namespace OpenCity.Sim.Tests.Core;

public class SimHostTests
{
    private sealed class Probe : ISimCommand
    {
        public long AppliedAtTick = -1;
        public void Apply(SimWorld w) => AppliedAtTick = w.Clock.Tick;
    }

    private static SimHost NewHost() => new(SimWorld.CreateEmpty(seed: 1));

    [Fact]
    public void Pump_Normal1Second_Advances50Ticks()
    {
        var h = NewHost();
        h.Speed = GameSpeed.Normal;
        var total = 0;
        for (var i = 0; i < 5; i++) total += h.Pump(0.2);
        Assert.Equal(50, total);
    }

    [Fact]
    public void FastAndFastest_ADayInFourMinutes_AndInHalfAMinute()
    {
        Assert.Equal(SimClock.TicksPerDay / 240, SimHost.TicksPerSecond(GameSpeed.Fast));
        Assert.Equal(SimClock.TicksPerDay / 30, SimHost.TicksPerSecond(GameSpeed.Fastest));
        var h = NewHost();
        h.Speed = GameSpeed.Fast;
        var total = 0;
        for (var i = 0; i < 10; i++) total += h.Pump(0.1);
        // what the computer cannot keep up with is dropped, never made up for
        Assert.InRange(total, 1, SimHost.TicksPerSecond(GameSpeed.Fast));
    }

    /// <summary>At the fast speeds nobody is driven: journeys are reckoned, and the cars are back the moment the player slows down or stops to look.</summary>
    [Theory]
    [InlineData(GameSpeed.Normal)]
    [InlineData(GameSpeed.Paused)]
    public void FastSpeeds_ReckonTheTraffic_AndSlowingDownPutsItBackOnTheRoad(GameSpeed slower)
    {
        var w = City.MallTown.Create(homes: 8, factories: 8);
        while (w.Clock.HourOfDay < 7.5) w.Step();
        Assert.True(w.Traffic.Count > 0);
        var h = new SimHost(w) { Speed = GameSpeed.Fastest };
        h.Pump(0.01);
        Assert.Equal((true, 0), (w.Leaping, w.Traffic.Count));
        Assert.True(w.Traffic.UnderWay > 0);
        h.Speed = slower;
        // a paused city gets a game minute for that, and then stands still
        for (var i = 0; i < (slower == GameSpeed.Paused ? 1 : 4); i++) h.Pump(0.25);
        Assert.False(w.Leaping);
        Assert.True(w.Traffic.Count > 0);
        var tick = w.Clock.Tick;
        if (slower == GameSpeed.Paused) Assert.Equal((0, tick), (h.Pump(1), w.Clock.Tick));
        Assert.Null(h.LastError);
    }

    [Fact]
    public void Pump_CapsCatchUp()
    {
        var h = NewHost();
        h.Speed = GameSpeed.Normal;
        Assert.Equal(12, h.Pump(5.0));
    }

    [Fact]
    public void Pump_AppliesCommandsWhilePaused()
    {
        var h = NewHost();
        h.Speed = GameSpeed.Paused;
        var p = new Probe();
        h.Enqueue(p);
        Assert.Equal(0, h.Pump(0.2));
        Assert.Equal(0, p.AppliedAtTick);
    }

    [Fact]
    public void Stop_JoinsThread()
    {
        var h = NewHost();
        h.Speed = GameSpeed.Fastest;
        h.Start();
        Thread.Sleep(150);
        var stopped = Task.Run(h.Stop).Wait(2000);
        Assert.True(stopped);
        long tick = 0;
        h.ReadLocked(w => tick = w.Clock.Tick);
        Assert.True(tick > 0);
    }

    [Fact]
    public void Skip_RunsToTheExactTick_ThenGoesOnAtTheOldSpeed()
    {
        var h = NewHost();
        h.Speed = GameSpeed.Paused;
        Assert.Null(h.SkipProgress);
        h.SkipTo(h.World.Clock.Tick + 5000);
        Assert.Equal(0f, h.SkipProgress);
        for (var i = 0; i < 10_000 && h.SkipProgress is not null; i++) h.Pump(0.01);
        Assert.Null(h.SkipProgress);
        Assert.Equal(5000, h.World.Clock.Tick);
        Assert.Equal(GameSpeed.Paused, h.Speed);
        Assert.Equal(0, h.Pump(1));
        Assert.Equal(5000, h.World.Clock.Tick);
    }

    [Fact]
    public void Skip_CanBeStoppedOnTheWay_AndNeverGoesBack()
    {
        var h = NewHost();
        h.SkipTo(100_000_000);
        h.Pump(0.01);
        var at = h.World.Clock.Tick;
        Assert.InRange(at, 1, 99_999_999);
        h.StopSkip();
        Assert.Null(h.SkipProgress);
        Assert.False(h.World.Leaping);
        h.Speed = GameSpeed.Paused;
        h.Pump(1);
        Assert.Equal(at, h.World.Clock.Tick);
        h.SkipTo(at - 1);
        Assert.Null(h.SkipProgress);
    }

    [Fact]
    public void Skip_EndsWhenTheCityGoesBankrupt_OrAnotherTakesItsPlace()
    {
        var h = NewHost();
        h.SkipTo(100_000_000);
        h.World.Budget.Bankrupt = true;
        h.Pump(0.01);
        Assert.Null(h.SkipProgress);
        h.World.Budget.Bankrupt = false;
        h.SkipTo(100_000_000);
        h.Replace(SimWorld.CreateEmpty(seed: 2));
        Assert.Null(h.SkipProgress);
    }

    [Fact]
    public void Skip_LetsReadersIn()
    {
        var h = NewHost();
        h.Start();
        h.SkipTo(100_000_000);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 20; i++) h.ReadLocked(_ => { });
        h.Stop();
        Assert.True(sw.ElapsedMilliseconds < 2000, $"{sw.ElapsedMilliseconds} ms");
    }
}
