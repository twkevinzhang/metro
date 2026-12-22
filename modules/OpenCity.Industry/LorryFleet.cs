namespace OpenCity.Sim;

/// <summary>How many lorries firms run and how often. A running city can be given other values.</summary>
public sealed class LorryFleet
{
    /// <summary>Lorries of its own a logistics park may have out at once, at levels 1, 2 and 3.</summary>
    public int[] LogisticsLorries { get; set; } = [1, 1, 2];
    /// <summary>How many times as often as usual a logistics park sends out a lorry of its own.</summary>
    public double LogisticsPace { get; set; } = 1;

    /// <summary>Lorries a firm may have out at once: a logistics park runs a fleet that grows with it.</summary>
    public int Lorries(IndustryKind k, int level) => k == IndustryKind.Logistics ? LogisticsLorries[Math.Clamp(level, 1, 3) - 1] : 1;

    /// <summary>How many times as often as usual a firm sends out its lorry.</summary>
    public double Pace(IndustryKind k) => k == IndustryKind.Logistics ? LogisticsPace : 1;
}
