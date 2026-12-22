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
    /// <inheritdoc cref="LorryFleet.LogisticsPace"/>
    public double LogisticsPace { get => Fleet.LogisticsPace; set => Fleet.LogisticsPace = value; }

    /// <inheritdoc cref="LorryFleet.Lorries"/>
    public int Lorries(IndustryKind k, int level) => Fleet.Lorries(k, level);

    /// <inheritdoc cref="LorryFleet.Pace"/>
    public double Pace(IndustryKind k) => Fleet.Pace(k);
}
