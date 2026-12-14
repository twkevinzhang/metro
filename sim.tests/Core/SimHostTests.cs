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
}
