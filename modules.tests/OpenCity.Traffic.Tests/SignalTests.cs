using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

public class SignalTests
{
    [Theory]
    [InlineData(20)]
    [InlineData(40)]
    [InlineData(90)]
    public void ACycle_SetsHowLongAStreetKeepsGreen(double cycle)
    {
        var cell = At(20, 20);
        var changes = new List<double>();
        for (var t = 0.5; t < 400; t++)
        {
            Assert.NotEqual(SignalTimetable.GreenAt(cell, 0, t, cycle), SignalTimetable.GreenAt(cell, 1, t, cycle));
            if (SignalTimetable.GreenAt(cell, 0, t, cycle) != SignalTimetable.GreenAt(cell, 0, t + 1, cycle)) changes.Add(t);
        }
        Assert.All(changes.Zip(changes.Skip(1)), p => Assert.Equal(cycle / 2, p.Second - p.First));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(90)]
    public void TheNextGreen_IsNowOrWhenTheLightChanges(double cycle)
    {
        var cell = At(21, 20);
        for (var dir = 0; dir < 4; dir++)
        for (var t = 0.5; t < 200; t++)
        {
            var next = SignalTimetable.NextGreen(cell, dir, t, cycle);
            Assert.InRange(next, t, t + cycle / 2);
            Assert.True(SignalTimetable.GreenAt(cell, dir, next + 0.01, cycle));
            if (SignalTimetable.GreenAt(cell, dir, t, cycle)) Assert.Equal(t, next);
            else Assert.False(SignalTimetable.GreenAt(cell, dir, next - 0.01, cycle));
        }
    }

    [Fact]
    public void TheCityCanSetTheCycle_WhileItRuns()
    {
        var s = new Streets().Lay(10, 10, 30, 10, 2).Lay(20, 5, 20, 15, 2);
        s.Traffic.FixedSignals = true;
        s.Traffic.SignalCycle = 90;
        var changes = new List<double>();
        var was = s.Traffic.IsGreen(At(20, 10), 0);
        while (s.Now < 300)
        {
            s.Run(1);
            if (s.Traffic.IsGreen(At(20, 10), 0) is var green && green != was) (was, _) = (green, 0);
            else continue;
            changes.Add(s.Now);
        }
        Assert.All(changes.Zip(changes.Skip(1)), p => Assert.InRange(p.Second - p.First, 44.7, 45.3));
        Assert.True(changes.Count >= 6);
    }
}
