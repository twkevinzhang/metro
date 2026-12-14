namespace OpenCity.Sim;

public enum ZoneType : byte { None = 0, Residential = 1, Commercial = 2, Industrial = 3 }

public enum BuildingKind : byte { Zoned = 0, PowerPlant = 1, WaterPump = 2, MetroStation = 3, SewagePlant = 4, GarbageDump = 5 }

public sealed class Building
{
    public int Id;
    public Int2 Cell;
    public int Size = 1;
    public BuildingKind Kind;
    public ZoneType Zone;
    public byte Level = 1;
    public int Occupants;
    public float LandValue = 0.7f;
    public int BadDays;
    public int AbandonedDays;
    public bool Abandoned;
    public bool Powered;
    public bool Watered;
    public bool Sewered;
    /// <summary>Garbage units waiting for a truck.</summary>
    public int Garbage;
    public int LastCollectedDay;
    /// <summary>Uncollected for <see cref="Specs.TrashDays"/> days: bags pile up on the curb.</summary>
    public bool TrashPile;
    /// <summary>For a dump: units brought back today.</summary>
    public int CollectedToday;
    public int Seed;
    public int AccessCell = -1;

    // per-day accumulators
    public int ArrivalsToday;
    public float CommuteSumToday;
    public int CommuteCountToday;
    public float Attendance = 1f;

    public int Capacity => Specs.Capacity(Zone, Level);
    public int UtilityLoad => Kind == BuildingKind.Zoned && !Abandoned ? Level * (Zone == ZoneType.Industrial ? 2 : 1) : 0;
    public bool HasUtilities => Powered && Watered;
}

public static class Specs
{
    public const long StartMoney = 100_000;
    public const int RoadCostPer2Lanes = 100;
    public const int RoadUpkeepPer2Lanes = 2;
    public const int BulldozeCost = 20;
    public const int PowerPlantCost = 20_000;
    public const int WaterPumpCost = 15_000;
    public const int PowerPlantUpkeep = 300;
    public const int WaterPumpUpkeep = 200;
    public const int UtilityCapacity = 400;
    public const int LoanAmount = 50_000;
    public const int MaxLoans = 3;
    public const double LoanDailyInterest = 0.001;
    public const int BankruptDays = 3;
    public const float CommuteFailMinutes = 90f;
    public const int SewagePlantCost = 12_000;
    public const int SewagePlantUpkeep = 180;
    public const int GarbageDumpCost = 10_000;
    public const int GarbageDumpUpkeep = 150;
    public const int DumpDailyCapacity = 12_000;
    public const int DumpTrucks = 10;
    public const int TruckCapacity = 200;
    public const int TrashDays = 3;
    public const float NoSewerPenalty = 0.15f;
    public const float TrashPenalty = 0.2f;

    public static int Capacity(ZoneType z, int level) => z switch
    {
        ZoneType.Residential => level switch { 1 => 8, 2 => 40, _ => 160 },
        ZoneType.Commercial => level switch { 1 => 4, 2 => 20, _ => 80 },
        ZoneType.Industrial => level switch { 1 => 10, 2 => 40, _ => 120 },
        _ => 0,
    };

    public static int UtilityCost(BuildingKind k) => k switch
    {
        BuildingKind.PowerPlant => PowerPlantCost,
        BuildingKind.MetroStation => MetroNetwork.StationCost,
        BuildingKind.SewagePlant => SewagePlantCost,
        BuildingKind.GarbageDump => GarbageDumpCost,
        _ => WaterPumpCost,
    };
    public static int UtilityUpkeep(BuildingKind k) => k switch
    {
        BuildingKind.PowerPlant => PowerPlantUpkeep,
        BuildingKind.MetroStation => MetroNetwork.StationUpkeep,
        BuildingKind.SewagePlant => SewagePlantUpkeep,
        BuildingKind.GarbageDump => GarbageDumpUpkeep,
        _ => WaterPumpUpkeep,
    };
}
