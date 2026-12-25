namespace OpenCity.Sim;

/// <summary>How many lorries firms run and how long each is busy. A running city can be given other values.</summary>
public sealed class LorryFleet
{
    /// <summary>Lorries a logistics park has at levels 1, 2 and 3, for malls and for the way out of town alike.</summary>
    public int[] LogisticsLorries { get; set; } = [3, 6, 9];
    /// <summary>Game minutes it takes to load a logistics park's lorry once it is back.</summary>
    public int LoadMinutes { get; set; } = 30;

    /// <summary>How many times the loads of <see cref="FirmSpecs.LoadsPerStep"/> factories pack: 1 as the game has it.</summary>
    public float FactoryLoads { get; set; } = 1f;

    /// <summary>Lorries a firm has: a logistics park runs a fleet that grows with it.</summary>
    public int Lorries(IndustryKind k, int level) => k == IndustryKind.Logistics ? LogisticsLorries[Math.Clamp(level, 1, 3) - 1] : 1;

    /// <summary>The same as <see cref="LoadMinutes"/> in physics seconds.</summary>
    public double LoadSeconds => LoadMinutes * SimClock.TicksPerGameMinute * SimClock.PhysicsPerTick;
}
