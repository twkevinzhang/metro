namespace OpenCity.Sim;

/// <summary>The figures firms go by, kind by kind.</summary>
public static class FirmSpecs
{
    /// <summary>Highest tax rate a kind stays for.</summary>
    public static int TaxTolerance(IndustryKind k) => k switch { IndustryKind.Logistics => 13, IndustryKind.Electronics => 12, IndustryKind.Headquarters => 11, _ => 14 };
    /// <summary>A firm wants out when fewer of its staff than this get to work.</summary>
    public const float ExitAttendance = 0.5f;
    /// <summary>Logistics wants the highway within this many cells.</summary>
    public const int LogisticsHighwayCells = 30;
    /// <summary>City-wide education electronics and headquarters need, and land value headquarters need.</summary>
    public const float ElectronicsEducation = 0.4f, HeadquartersEducation = 0.75f, HeadquartersLandValue = 0.6f;
    public static float EducationNeeded(IndustryKind k) => k switch { IndustryKind.Electronics => ElectronicsEducation, IndustryKind.Headquarters => HeadquartersEducation, _ => 0 };
    /// <summary>Prepared land counts as idle once this many connected cells have been empty for more than this many days.</summary>
    public const int IdleBlockCells = 9, IdleDays = 5;
    /// <summary>Average commute a firm puts up with, and one that keeps every firm away (game minutes).</summary>
    public const float CommuteGood = 30f, CommuteAwful = 75f;
    /// <summary>The same for lorry trips, as a multiple of the time they take on empty streets; <see cref="Shared.FreightAwful"/> keeps every firm away.</summary>
    public const float FreightGood = 1.5f;
    /// <summary>Lorry loads a logistics park has room for, for each level.</summary>
    public const int LoadsPerLevel = 8;
    /// <summary>Loads a park does not send out of town while there are malls that may order them.</summary>
    public const int LoadsKeptForMalls = 1;
    /// <summary>How much a kind's appetite hangs on the commute; the rest hangs on its lorries getting through.</summary>
    public static float CommuteWeight(IndustryKind k) => k switch { IndustryKind.Logistics => 0.1f, IndustryKind.Electronics => 0.7f, IndustryKind.Headquarters => 1f, _ => 0.3f };
    /// <summary>What perfect access adds to a kind's appetite, and what the appetite is without any.</summary>
    public const float AccessGain = 1.4f, NoAccess = 0.4f;
    /// <summary>Days from one boom of a kind's market to the next.</summary>
    public static int MarketPeriodDays(IndustryKind k) => k switch { IndustryKind.Logistics => 31, IndustryKind.Electronics => 37, IndustryKind.Headquarters => 43, _ => 23 };
    /// <summary>The market swings this far either way around its middle.</summary>
    public const float MarketMiddle = 0.8f, MarketSwing = 0.2f;
    /// <summary>Share of jobs left open that a kind accepts before it stops expanding for want of workers.</summary>
    public const float VacancyTolerated = 0.15f;
    /// <summary>Demand lost for every open job beyond that, as a multiple of its share.</summary>
    public const float ShortageWeight = 2f;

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
    /// <summary>Lorry loads a factory packs per city step, for each level. A logistics park makes nothing: it passes on what it is brought.</summary>
    public static float LoadsPerStep(IndustryKind k) => k switch { IndustryKind.Manufacturing => 0.006f, IndustryKind.Electronics => 0.002f, _ => 0f };
    /// <summary>Whether firms of this kind run lorries at all.</summary>
    public static bool RunsLorries(IndustryKind k) => k == IndustryKind.Logistics || LoadsPerStep(k) > 0;
    /// <summary>Seconds to pull out, get over a junction and pull in again, on every leg.</summary>
    public const float LegSeconds = 12f;
    /// <summary>How far each new trip moves a firm's average.</summary>
    public const float FreightMeanStep = 0.05f;
    /// <summary>What preparing one cell costs, once.</summary>
    public static int PrepCost(IndustryKind k) => k switch { IndustryKind.Manufacturing => 200, IndustryKind.Logistics => 300, IndustryKind.Electronics => 600, IndustryKind.Headquarters => 1_200, _ => 0 };
    /// <summary>What one prepared cell costs per day, built on or not.</summary>
    public static int CellUpkeep(IndustryKind k) => k switch { IndustryKind.Manufacturing => 2, IndustryKind.Logistics => 3, IndustryKind.Electronics => 8, IndustryKind.Headquarters => 15, _ => 0 };
}
