namespace OpenCity.Sim;

/// <summary>Traffic that has no business in the city.</summary>
public sealed partial class Traffic
{
    /// <summary>Vehicles a minute each way on the highway: in the rush hours, by day, and at night.</summary>
    private const float ThroughRush = 3f, ThroughDay = 2f, ThroughNight = 0.5f;
    private const double ThroughLorries = 0.35;
    /// <summary>Hours of the day between which it is day on the highway, and those of its two rush hours; each runs up to the second.</summary>
    private const float DayFrom = 6, DayTo = 21, MorningRushFrom = 7, MorningRushTo = 9, EveningRushFrom = 17, EveningRushTo = 19;

    private readonly Random _throughRng = new(12345);

    /// <summary>Vehicles that only pass through on the highway, counted as they enter today.</summary>
    public int ThroughToday { get; private set; }

    public void StartDay() => ThroughToday = 0;

    /// <summary>Cars and lorries that drive the highway end to end without stopping: busy by day, thin at night.</summary>
    public void PassThrough(int minute, double now)
    {
        if (HighwayEnd < 0 || HighwayEnd2 < 0) return;
        var hour = minute / 60f;
        var rate = hour is >= DayFrom and < DayTo ? (hour is >= MorningRushFrom and < MorningRushTo or >= EveningRushFrom and < EveningRushTo ? ThroughRush : ThroughDay) : ThroughNight;
        for (var dir = 0; dir < 2; dir++)
        {
            var n = (int)rate + (_throughRng.NextDouble() < rate - (int)rate ? 1 : 0);
            for (var k = 0; k < n; k++)
            {
                var (from, to) = dir == 0 ? (HighwayEnd, HighwayEnd2) : (HighwayEnd2, HighwayEnd);
                Send(new TripRequest(new(TripPurpose.Passing, 0), _throughRng.NextDouble() < ThroughLorries ? VehicleKinds.Truck : VehicleKinds.Car, from, to, FromOutside: true), now);
                ThroughToday++;
            }
        }
    }
}
