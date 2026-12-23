using OpenCity.Sim;

namespace OpenCity.Sim.Tests.Core;

public class TimeJumpTests
{
    private static long At(int day, double hour) => (long)Math.Round((day * 86400 + hour * 3600 - SimClock.StartCalendarSeconds) / SimClock.CalendarPerTick);

    [Theory]
    [InlineData(0, 6)]
    [InlineData(2, 3.5)]
    [InlineData(4, 8)]
    [InlineData(5, 23.9)]
    public void Stops_RunForward_AndTomorrowMorningIsTomorrowAtEight(int day, double hour)
    {
        var now = At(day, hour);
        var stops = TimeJump.Stops(now);
        Assert.True(stops[0].Tick > now);
        for (var i = 1; i < stops.Count; i++) Assert.True(stops[i].Tick > stops[i - 1].Tick);
        Assert.Equal(At(day + 1, 8), stops.Single(s => s.Key == TimeJump.Morning).Tick);
        Assert.Contains(stops, s => s.Tick == now + SimClock.TicksPerDay);
        Assert.Contains(stops, s => s.Key == "3d" && s.Tick == now + 3 * SimClock.TicksPerDay);
        Assert.Equal([("1w", now + 7L * SimClock.TicksPerDay), ("2w", now + 14L * SimClock.TicksPerDay)], stops.TakeLast(2));
        // a day from eight in the morning is tomorrow morning: one stop, not two
        Assert.Equal(hour == 8 ? 9 : 10, stops.Count);
    }
}
