using OpenCity.Sim.Tests.City;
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
    public void Pump_Fastest_Advances150PerSecond()
    {
        var h = NewHost();
        h.Speed = GameSpeed.Fastest;
        var total = 0;
        for (var i = 0; i < 10; i++) total += h.Pump(0.1);
        Assert.Equal(150, total);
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
    public void Skip_LivesEveryMinute_LikeTimeRunNormally()
    {
        var skipped = new SimHost(DemoCity.Create(3));
        var lived = DemoCity.Create(3);
        skipped.SkipTo(6000);
        while (skipped.SkipProgress is not null) skipped.Pump(0.01);
        for (var i = 0; i < 6000; i++) lived.Step();
        Assert.Equal(lived.Population, skipped.World.Population);
        Assert.Equal(lived.Traffic.Count, skipped.World.Traffic.Count);
    }

    /// <summary>On into the third day, so that the malls have closed their books on a full one.</summary>
    [Fact]
    public void Skip_LeavesTheShopsAsTimeRunNormallyWould()
    {
        const int until = SimClock.TicksPerDay * 9 / 4;
        static SimWorld Town()
        {
            var w = MallTown.Create(homes: 16, factories: 12, malls: [(50, 2), (56, 1)]);
            MallTown.Grow(w, new(37, MallTown.Y - 1), ZoneType.Commercial, 1, low: true);
            w.Prebuild(5);
            return w;
        }
        var skipped = new SimHost(Town());
        var lived = Town();
        skipped.SkipTo(until);
        while (skipped.SkipProgress is not null) skipped.Pump(0.05);
        while (lived.Clock.Tick < until) lived.Step();
        static string Books(SimWorld w) => string.Join('\n', w.Buildings.Where(b => b is { Zone: ZoneType.Commercial })
            .Select(b => $"{b!.Cell} {b.Level} {b.Low} {b.Occupants} {b.CustomersToday} [{string.Join(' ', b.RecentCustomers)}] {string.Join(' ', b.ArrivedByYesterday)} {b.Grace} {b.WeakDays} {b.TaxPaid}"));
        Assert.Contains(lived.Buildings, b => b is { IsMall: true, RecentCustomers: [> 0, ..] });
        Assert.Contains(lived.Buildings, b => b is { IsCornerShop: true, Occupants: > 0 });
        Assert.Equal(Books(lived), Books(skipped.World));
        Assert.Equal(lived.Budget.Money, skipped.World.Budget.Money);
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
