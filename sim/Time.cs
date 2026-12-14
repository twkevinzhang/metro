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

    public long Tick { get; set; }
    public double PhysicsSeconds => Tick * PhysicsPerTick;
    public double CalendarSeconds => StartCalendarSeconds + Tick * CalendarPerTick;
    public int Day => (int)(CalendarSeconds / 86400);
    public double HourOfDay => CalendarSeconds % 86400 / 3600;
    public int MinuteOfDay => (int)(CalendarSeconds % 86400 / 60);

    public void Advance() => Tick++;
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
