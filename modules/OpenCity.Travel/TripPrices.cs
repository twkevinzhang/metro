namespace OpenCity.Sim;

/// <summary>What money means to somebody who chooses how to go. Left at 0 nobody looks at anything but the time.</summary>
/// <param name="SecondsPerDollar">Physics seconds somebody would rather lose than pay a dollar.</param>
/// <param name="FuelPerSecond">Dollars of fuel a physics second at the wheel burns. It goes to nobody in the city.</param>
public readonly record struct TripPrices(float SecondsPerDollar, float FuelPerSecond)
{
    /// <summary>The usual figures, by the game minute.</summary>
    public const float MinutesPerDollar = 1, FuelPerMinute = 0.2f;

    private const float SecondsPerMinute = 60 / (float)SimClock.CalendarPerPhysics;

    /// <summary>The same from figures by the game minute.</summary>
    public static TripPrices Of(float minutesPerDollar, float fuelPerMinute) => new(minutesPerDollar * SecondsPerMinute, fuelPerMinute / SecondsPerMinute);

    /// <summary>What these dollars are worth, in physics seconds.</summary>
    public float Worth(float dollars) => dollars * SecondsPerDollar;

    /// <summary>What a drive costs besides the time: fuel, and the fee for the space.</summary>
    /// <param name="drive">Physics seconds at the wheel.</param>
    public float Drive(float drive, float fee) => float.IsFinite(drive) ? Worth(drive * FuelPerSecond + fee) : 0;

    /// <summary>Whether somebody who goes by metro does better to take a bus to or from it.</summary>
    public bool BusToMetro(in RideQuote o) => o.Both + Worth(o.BothFares) < o.Metro + Worth(o.MetroFares);
}
