namespace OpenCity.Sim;

/// <summary>Balance figures a running city can be given other values of, to compare them without a rebuild. They are not saved with it.</summary>
public sealed class Tuning
{
    internal CarpoolSettings Carpool { get; } = new();
    /// <inheritdoc cref="CarpoolSettings.Seats"/>
    public int CarSeats { get => Carpool.Seats; set => Carpool.Seats = value; }
    internal LorryFleet Fleet { get; } = new();
    /// <inheritdoc cref="LorryFleet.LogisticsLorries"/>
    public int[] LogisticsLorries { get => Fleet.LogisticsLorries; set => Fleet.LogisticsLorries = value; }
    /// <inheritdoc cref="LorryFleet.LoadMinutes"/>
    public int LoadMinutes { get => Fleet.LoadMinutes; set => Fleet.LoadMinutes = value; }

    /// <inheritdoc cref="LorryFleet.FactoryLoads"/>
    public float FactoryLoads { get => Fleet.FactoryLoads; set => Fleet.FactoryLoads = value; }
    /// <inheritdoc cref="MoveOut.FirmAttendance"/>
    public float ExitAttendance { get; set; } = MoveOut.FirmAttendance;
    /// <inheritdoc cref="LandSpecs.BustleNeeded"/>
    public int BustleNeeded { get; set; } = LandSpecs.BustleNeeded;

    /// <inheritdoc cref="Happiness.GrowsFrom"/>
    /// <remarks>Above 1 nobody ever is.</remarks>
    public float HappyEnough { get; set; } = Happiness.GrowsFrom;

    /// <summary>Game minutes somebody would rather lose on the way than pay a dollar; at 0 they look at nothing but the time.</summary>
    public float MinutesPerDollar { get; set; } = TripPrices.MinutesPerDollar;
    /// <summary>Dollars of fuel a game minute at the wheel burns.</summary>
    public float FuelPerMinute { get; set; } = TripPrices.FuelPerMinute;

    /// <inheritdoc cref="LorryFleet.Lorries"/>
    public int Lorries(IndustryKind k, int level) => Fleet.Lorries(k, level);
}
