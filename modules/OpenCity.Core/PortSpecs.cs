namespace OpenCity.Sim;

/// <summary>The figures the freight station and the airport go by. Minutes are those of the day.</summary>
public static class PortSpecs
{
    /// <summary>Lorries the freight station has room for in a day, both ways together, and how many of them may be bringing goods into town.</summary>
    public const int Lorries = 200, LorriesIn = 100;
    /// <summary>What the city gets for a load that leaves by rail.</summary>
    public const int ExportPay = 100;

    /// <summary>People who can fly in on one day.</summary>
    public const int Seats = 5_000;
    /// <summary>Those who come to shop land between these minutes, as many in one hour as in any other.</summary>
    public const int LandsFrom = 10 * 60, LandsTo = 20 * 60;
}
