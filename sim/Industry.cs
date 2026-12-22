namespace OpenCity.Sim;

/// <summary>Figures of industry under one name. Those of the firms are <see cref="FirmSpecs"/>; the rest belong to the land, the grid and the residents.</summary>
public static class IndustrySpecs
{
    /// <summary>Highest tax rate a kind stays for.</summary>
    public static int TaxTolerance(IndustryKind k) => FirmSpecs.TaxTolerance(k);
    /// <summary>A firm wants out when fewer of its staff than this get to work.</summary>
    public const float ExitAttendance = FirmSpecs.ExitAttendance;
    public const int ExitDays = LandSpecs.ExitDays;
    /// <summary>Chance per day that a building fed up with the traffic really moves out.</summary>
    public const double JamExitChance = LandSpecs.JamExitChance;
    /// <summary>Logistics wants the highway within this many cells.</summary>
    public const int LogisticsHighwayCells = FirmSpecs.LogisticsHighwayCells;
    /// <summary>City-wide education electronics and headquarters need, and land value headquarters need.</summary>
    public const float ElectronicsEducation = FirmSpecs.ElectronicsEducation, HeadquartersEducation = FirmSpecs.HeadquartersEducation, HeadquartersLandValue = FirmSpecs.HeadquartersLandValue;
    public static float EducationNeeded(IndustryKind k) => FirmSpecs.EducationNeeded(k);
    /// <summary>Prepared land counts as idle once this many connected cells have been empty for more than this many days.</summary>
    public const int IdleBlockCells = FirmSpecs.IdleBlockCells, IdleDays = FirmSpecs.IdleDays;
    /// <summary>Empty land is worth what the buildings within this many cells are worth on average, or <see cref="BareLandValue"/> where there are none.</summary>
    public const int LandValueRadius = LandSpecs.ValueRadius;
    public const float BareLandValue = LandSpecs.BareValue;
    /// <summary>Average commute a firm puts up with, and one that keeps every firm away (game minutes).</summary>
    public const float CommuteGood = FirmSpecs.CommuteGood, CommuteAwful = FirmSpecs.CommuteAwful;
    /// <summary>The same for lorry trips, as a multiple of the time they take on empty streets.</summary>
    public const float FreightGood = FirmSpecs.FreightGood, FreightAwful = Shared.FreightAwful;
    /// <summary>Lorries a logistics park can send out to malls in one day, for each level.</summary>
    public const int DeliveriesPerLevel = FirmSpecs.DeliveriesPerLevel;
    /// <summary>Speed lorries would make on an empty two-lane street, in metres per second.</summary>
    public const float FreeFlowSpeed = Shared.FreeFlowSpeed;
    /// <summary>How much a kind's appetite hangs on the commute; the rest hangs on its lorries getting through.</summary>
    public static float CommuteWeight(IndustryKind k) => FirmSpecs.CommuteWeight(k);
    /// <summary>Days from one boom of a kind's market to the next.</summary>
    public static int MarketPeriodDays(IndustryKind k) => FirmSpecs.MarketPeriodDays(k);
    /// <summary>Share of jobs left open that a kind accepts before it stops expanding for want of workers.</summary>
    public const float VacancyTolerated = FirmSpecs.VacancyTolerated;
    /// <summary>Jobs beyond the map that residents can commute to.</summary>
    public const int OutsideJobs = ResidentSpecs.OutsideJobs;
    /// <summary>Headquarters staff all set out within this half hour (minutes of the day).</summary>
    public const int HeadquartersWorkFrom = ResidentSpecs.HeadquartersWorkFrom, HeadquartersWorkTo = ResidentSpecs.HeadquartersWorkTo;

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
