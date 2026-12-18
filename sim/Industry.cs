namespace OpenCity.Sim;

/// <summary>What an industrial cell is set aside for. The player pays to prepare the land; firms of that kind move in when the market wants to.</summary>
public enum IndustryKind : byte { None = 0, Manufacturing = 1, Logistics = 2, Electronics = 3, Headquarters = 4 }

/// <summary>Why no firm will move onto a prepared cell.</summary>
public enum IndustryBlock : byte { None, NotIndustry, Highway, Education, LandValue, Road, Customers, ShopNearby }

/// <summary>What drives a firm out; four such days in a row and it closes. Customers: what closed a mall.</summary>
public enum ExitReason : byte { None, Attendance, Freight, Utilities, Tax, Customers }

public static class IndustrySpecs
{
    /// <summary>Highest tax rate a kind stays for.</summary>
    public static int TaxTolerance(IndustryKind k) => k switch { IndustryKind.Logistics => 13, IndustryKind.Electronics => 12, IndustryKind.Headquarters => 11, _ => 14 };
    /// <summary>A firm wants out when fewer of its staff than this get to work.</summary>
    public const float ExitAttendance = 0.5f;
    public const int ExitDays = 4;
    /// <summary>Chance per day that a building fed up with the traffic really moves out.</summary>
    public const double JamExitChance = 0.1;
    /// <summary>Logistics wants the highway within this many cells.</summary>
    public const int LogisticsHighwayCells = 30;
    /// <summary>City-wide education electronics and headquarters need, and land value headquarters need.</summary>
    public const float ElectronicsEducation = 0.4f, HeadquartersEducation = 0.75f, HeadquartersLandValue = 0.6f;
    public static float EducationNeeded(IndustryKind k) => k switch { IndustryKind.Electronics => ElectronicsEducation, IndustryKind.Headquarters => HeadquartersEducation, _ => 0 };
    /// <summary>Prepared land counts as idle once this many connected cells have been empty for more than this many days.</summary>
    public const int IdleBlockCells = 9, IdleDays = 5;
    /// <summary>Empty land is worth what the buildings within this many cells are worth on average, or <see cref="BareLandValue"/> where there are none.</summary>
    public const int LandValueRadius = 6;
    public const float BareLandValue = 0.5f;
    /// <summary>Average commute a firm puts up with, and one that keeps every firm away (game minutes).</summary>
    public const float CommuteGood = 30f, CommuteAwful = 75f;
    /// <summary>The same for lorry trips, as a multiple of the time they take on empty streets.</summary>
    public const float FreightGood = 1.5f, FreightAwful = 4f;
    /// <summary>Lorries a logistics park can send out to malls in one day, for each level.</summary>
    public const int DeliveriesPerLevel = 8;
    /// <summary>Speed lorries would make on an empty two-lane street, in metres per second.</summary>
    public const float FreeFlowSpeed = 11f;
    /// <summary>How much a kind's appetite hangs on the commute; the rest hangs on its lorries getting through.</summary>
    public static float CommuteWeight(IndustryKind k) => k switch { IndustryKind.Logistics => 0.1f, IndustryKind.Electronics => 0.7f, IndustryKind.Headquarters => 1f, _ => 0.3f };
    /// <summary>Days from one boom of a kind's market to the next.</summary>
    public static int MarketPeriodDays(IndustryKind k) => k switch { IndustryKind.Logistics => 31, IndustryKind.Electronics => 37, IndustryKind.Headquarters => 43, _ => 23 };
    /// <summary>Share of jobs left open that a kind accepts before it stops expanding for want of workers.</summary>
    public const float VacancyTolerated = 0.15f;
    /// <summary>Jobs beyond the map that residents can commute to.</summary>
    public const int OutsideJobs = 200;
    /// <summary>Headquarters staff all set out within this half hour (minutes of the day).</summary>
    public const int HeadquartersWorkFrom = 510, HeadquartersWorkTo = 540;

    /// <summary>Size of arrays indexed by <see cref="IndustryKind"/>.</summary>
    public const int Kinds = 5;
    public static readonly IndustryKind[] All = [IndustryKind.Manufacturing, IndustryKind.Logistics, IndustryKind.Electronics, IndustryKind.Headquarters];

    /// <summary>Jobs in one building.</summary>
    public static int Capacity(IndustryKind k, int level) => k switch
    {
        IndustryKind.Logistics => level switch { 1 => 6, 2 => 20, _ => 60 },
        IndustryKind.Electronics => level switch { 1 => 16, 2 => 64, _ => 200 },
        IndustryKind.Headquarters => level switch { 1 => 30, 2 => 120, _ => 400 },
        _ => level switch { 1 => 10, 2 => 40, _ => 120 },
    };

    /// <summary>Tax each job pays, against a factory job.</summary>
    public static float TaxFactor(IndustryKind k) => k switch { IndustryKind.Logistics => 1.6f, IndustryKind.Electronics => 2.2f, IndustryKind.Headquarters => 3f, _ => 1f };
    /// <summary>How much of a factory's harm to nearby homes this kind does (0..1).</summary>
    public static float Pollution(IndustryKind k) => k switch { IndustryKind.Manufacturing => 1f, IndustryKind.Electronics => 0.5f, _ => 0f };
    /// <summary>Power, water and sewer units per building level.</summary>
    public static int LoadPerLevel(IndustryKind k) => k switch { IndustryKind.Logistics => 1, IndustryKind.Electronics => 4, _ => 2 };
    /// <summary>Chance per city step and building level of sending the firm's lorry on a round, if it is in.</summary>
    public static float FreightRate(IndustryKind k) => k switch { IndustryKind.Manufacturing => 0.006f, IndustryKind.Logistics => 0.018f, IndustryKind.Electronics => 0.002f, _ => 0f };
    /// <summary>Lorries a firm may have out at once: a logistics park runs a fleet that grows with it.</summary>
    public static int Lorries(IndustryKind k, int level) => k == IndustryKind.Logistics ? level switch { 1 => 1, 2 => 3, _ => 8 } : 1;
    /// <summary>What preparing one cell costs, once.</summary>
    public static int PrepCost(IndustryKind k) => k switch { IndustryKind.Manufacturing => 200, IndustryKind.Logistics => 300, IndustryKind.Electronics => 600, IndustryKind.Headquarters => 1_200, _ => 0 };
    /// <summary>What one prepared cell costs per day, built on or not.</summary>
    public static int CellUpkeep(IndustryKind k) => k switch { IndustryKind.Manufacturing => 2, IndustryKind.Logistics => 3, IndustryKind.Electronics => 8, IndustryKind.Headquarters => 15, _ => 0 };
}
