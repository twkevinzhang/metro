namespace OpenCity.Sim;

public enum GameSpeed { Paused = 0, Normal = 1, Fast = 2, Fastest = 3 }

/// <summary>Two clocks: physics time drives vehicles, calendar time drives the city (6 calendar s per physics s).</summary>
public sealed class SimClock
{
    public const double PhysicsPerTick = 0.2;
    public const double CalendarPerTick = 1.2;
    public const double CalendarPerPhysics = CalendarPerTick / PhysicsPerTick;
    public const double StartCalendarSeconds = 6 * 3600;
    public const int TicksPerRealSecond = 50;
    public const int TicksPerGameMinute = 50;
    public const int TicksPerDay = TicksPerGameMinute * 1440;

    public long Tick { get; set; }
    public double PhysicsSeconds => Tick * PhysicsPerTick;
    public double CalendarSeconds => StartCalendarSeconds + Tick * CalendarPerTick;
    public int Day => (int)(CalendarSeconds / 86400);
    /// <summary>0 = Monday to 6 = Sunday; a city starts on a Monday.</summary>
    public int Weekday => Day % 7;
    public double HourOfDay => CalendarSeconds % 86400 / 3600;
    public int MinuteOfDay => (int)(CalendarSeconds % 86400 / 60);

    public void Advance() => Tick++;
}

/// <summary>The moments ahead that the player can jump to.</summary>
public static class TimeJump
{
    public const string Morning = "morning";
    private const double MorningHour = 8;
    private static readonly (string key, double hours)[] Spans = [("1h", 1), ("3h", 3), ("6h", 6), ("12h", 12), ("24h", 24), ("2d", 48), ("3d", 72), ("5d", 120), ("7d", 168)];

    /// <summary>In the order they come. A span that ends exactly tomorrow morning gives way to it.</summary>
    public static List<(string Key, long Tick)> Stops(long now)
    {
        var day = (int)((SimClock.StartCalendarSeconds + now * SimClock.CalendarPerTick) / 86400);
        var morning = (long)Math.Round(((day + 1) * 86400 + MorningHour * 3600 - SimClock.StartCalendarSeconds) / SimClock.CalendarPerTick);
        var stops = new List<(string Key, long Tick)>();
        foreach (var (key, hours) in Spans)
        {
            var at = now + (long)(hours * 60 * SimClock.TicksPerGameMinute);
            if (at != morning) stops.Add((key, at));
        }
        stops.Add((Morning, morning));
        stops.Sort((a, b) => a.Tick.CompareTo(b.Tick));
        return stops;
    }
}

public static class DayCycle
{
    /// <summary>Sun rises 05:30, peaks 70° around noon, sets 18:30.</summary>
    public static double SunElevationDegrees(double hourOfDay) =>
        70 * Math.Sin(Math.PI * (hourOfDay - 5.5) / 13);

    /// <summary>0 in full day, 1 in deep night, ramps around dusk/dawn.</summary>
    public static float NightFactor(double hourOfDay)
    {
        var e = SunElevationDegrees(hourOfDay);
        return (float)Math.Clamp((3 - e) / 14, 0, 1);
    }
}
