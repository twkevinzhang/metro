namespace OpenCity.Sim;

/// <summary>Figures of industry under one name. Those of the firms are <see cref="FirmSpecs"/>; the rest belong to the land, the grid and the residents.</summary>
public static class IndustrySpecs
{
    /// <summary>Highest tax rate a kind stays for.</summary>
    public static int TaxTolerance(IndustryKind k) => FirmSpecs.TaxTolerance(k);
    /// <summary>Logistics wants the highway within this many cells.</summary>
    public const int LogisticsHighwayCells = FirmSpecs.LogisticsHighwayCells;
    /// <summary>What empty land is worth with no buildings around.</summary>
    public const float BareLandValue = LandSpecs.BareValue;
    /// <summary>Average commute a firm puts up with (game minutes).</summary>
    public const float CommuteGood = FirmSpecs.CommuteGood;
    /// <summary>Lorries a logistics park can send out to malls in one day, for each level.</summary>
    public const int DeliveriesPerLevel = FirmSpecs.DeliveriesPerLevel;
    /// <summary>Jobs beyond the map that residents can commute to.</summary>
    public const int OutsideJobs = ResidentSpecs.OutsideJobs;

    /// <summary>Size of arrays indexed by <see cref="IndustryKind"/>.</summary>
    public const int Kinds = FirmSpecs.Kinds;
    public static readonly IndustryKind[] All = FirmSpecs.All;

    /// <summary>Jobs in one building.</summary>
    public static int Capacity(IndustryKind k, int level) => FirmSpecs.Capacity(k, level);

    /// <summary>Tax each job pays, against a factory job.</summary>
    public static float TaxFactor(IndustryKind k) => FirmSpecs.TaxFactor(k);
    /// <summary>How much of a factory's harm to nearby homes this kind does (0..1).</summary>
    public static float Pollution(IndustryKind k) => FirmSpecs.Pollution(k);
    /// <summary>Power, water and sewer units per building level.</summary>
    public static int LoadPerLevel(IndustryKind k) => UtilitySpecs.LoadPerLevel(k);
    /// <summary>Chance per city step and building level of sending the firm's lorry on a round, if it is in.</summary>
    public static float FreightRate(IndustryKind k) => FirmSpecs.FreightRate(k);
    /// <summary>What preparing one cell costs, once.</summary>
    public static int PrepCost(IndustryKind k) => FirmSpecs.PrepCost(k);
    /// <summary>What one prepared cell costs per day, built on or not.</summary>
    public static int CellUpkeep(IndustryKind k) => FirmSpecs.CellUpkeep(k);
}
