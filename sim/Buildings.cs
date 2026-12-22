namespace OpenCity.Sim;

/// <summary>
/// One building: what it is and where it stands, and what each module keeps about it. The figures are the modules' own;
/// here they only go by one name, and a building that stands in no city has its own set as well.
/// </summary>
public sealed class Building
{
    public int Id;
    public Int2 Cell;
    public int Size = 1;
    public BuildingKind Kind;
    public ZoneType Zone;
    /// <summary>What kind of industry an industrial building is; None for everything else.</summary>
    public IndustryKind Industry;
    /// <summary>A home or shop built as low density: it keeps that kind even when the land is repainted around it.</summary>
    public bool Low;
    public int Seed;
    public int AccessCell = -1;

    public Lot Lot => new(Id, Seed, Cell, Size, Kind, Zone, Industry, Low, AccessCell);

    public LandState LandState { get; } = new();
    public byte Level { get => LandState.Level; set => LandState.Level = value; }
    public float LandValue { get => LandState.LandValue; set => LandState.LandValue = value; }
    public float OwnValue { get => LandState.OwnValue; set => LandState.OwnValue = value; }
    public int BadDays { get => LandState.BadDays; set => LandState.BadDays = value; }
    public int AbandonedDays { get => LandState.AbandonedDays; set => LandState.AbandonedDays = value; }
    public bool Abandoned { get => LandState.Abandoned; set => LandState.Abandoned = value; }
    public ExitReason Exit { get => LandState.Exit; set => LandState.Exit = value; }
    public float Attendance { get => LandState.Attendance; set => LandState.Attendance = value; }
    public float CommuteYesterday { get => LandState.CommuteYesterday; set => LandState.CommuteYesterday = value; }

    public StaffState StaffState { get; } = new();
    public int Occupants { get => StaffState.Occupants; set => StaffState.Occupants = value; }
    public int ArrivalsToday { get => StaffState.ArrivalsToday; set => StaffState.ArrivalsToday = value; }
    public int DueToday { get => StaffState.DueToday; set => StaffState.DueToday = value; }
    public float CommuteSumToday { get => StaffState.CommuteSumToday; set => StaffState.CommuteSumToday = value; }
    public int CommuteCountToday { get => StaffState.CommuteCountToday; set => StaffState.CommuteCountToday = value; }

    public UtilityState UtilityState { get; } = new();
    public bool Powered { get => UtilityState.Powered; set => UtilityState.Powered = value; }
    public bool Watered { get => UtilityState.Watered; set => UtilityState.Watered = value; }
    public bool Sewered { get => UtilityState.Sewered; set => UtilityState.Sewered = value; }

    public GarbageState GarbageState { get; } = new();
    public int Garbage { get => GarbageState.Garbage; set => GarbageState.Garbage = value; }
    public int LastCollectedDay { get => GarbageState.LastCollectedDay; set => GarbageState.LastCollectedDay = value; }
    public bool TrashPile { get => GarbageState.TrashPile; set => GarbageState.TrashPile = value; }
    public int CollectedToday { get => GarbageState.CollectedToday; set => GarbageState.CollectedToday = value; }

    public CivicState CivicState { get; } = new();
    public float Education { get => CivicState.Education; set => CivicState.Education = value; }
    public int VisitorsToday { get => CivicState.VisitorsToday; set => CivicState.VisitorsToday = value; }
    public int VisitorsYesterday { get => CivicState.VisitorsYesterday; set => CivicState.VisitorsYesterday = value; }
    public float Crime { get => CivicState.Crime; set => CivicState.Crime = value; }
    public float CrimeHeat { get => CivicState.CrimeHeat; set => CivicState.CrimeHeat = value; }
    public float FireRisk { get => CivicState.FireRisk; set => CivicState.FireRisk = value; }
    public float Health { get => CivicState.Health; set => CivicState.Health = value; }

    public FirmState FirmState { get; } = new();
    public float FreightMean { get => FirmState.FreightMean; set => FirmState.FreightMean = value; }
    public float FreightActualToday { get => FirmState.FreightActualToday; set => FirmState.FreightActualToday = value; }
    public int FreightTripsToday { get => FirmState.FreightTripsToday; set => FirmState.FreightTripsToday = value; }
    public float FreightRatio { get => FirmState.FreightRatio; set => FirmState.FreightRatio = value; }
    public int DeliveriesToday { get => FirmState.DeliveriesToday; set => FirmState.DeliveriesToday = value; }
    public float LastDeliveryRatio { get => FirmState.LastDeliveryRatio; set => FirmState.LastDeliveryRatio = value; }
    public HashSet<int> ServedMalls => FirmState.ServedMalls;

    public MallState MallState { get; } = new();
    public int CustomersToday { get => MallState.CustomersToday; set => MallState.CustomersToday = value; }
    public int CustomersBound { get => MallState.CustomersBound; set => MallState.CustomersBound = value; }
    public int Stock { get => MallState.Stock; set => MallState.Stock = value; }
    public int OnTheWay { get => MallState.OnTheWay; set => MallState.OnTheWay = value; }
    public int EmptyToday { get => MallState.EmptyToday; set => MallState.EmptyToday = value; }
    public int EmptyYesterday { get => MallState.EmptyYesterday; set => MallState.EmptyYesterday = value; }
    public int OutsideLoadsToday { get => MallState.OutsideLoadsToday; set => MallState.OutsideLoadsToday = value; }
    public int ParkLoadsToday { get => MallState.ParkLoadsToday; set => MallState.ParkLoadsToday = value; }
    public int[] RecentOutsideLoads { get => MallState.RecentOutsideLoads; set => MallState.RecentOutsideLoads = value; }
    public int[] RecentParkLoads { get => MallState.RecentParkLoads; set => MallState.RecentParkLoads = value; }
    public int[] ArrivedBy { get => MallState.ArrivedBy; set => MallState.ArrivedBy = value; }
    public int[] ArrivedByYesterday { get => MallState.ArrivedByYesterday; set => MallState.ArrivedByYesterday = value; }
    public int[] RecentCustomers { get => MallState.RecentCustomers; set => MallState.RecentCustomers = value; }
    public bool OpenAllDay { get => MallState.OpenAllDay; set => MallState.OpenAllDay = value; }
    public int Grace { get => MallState.Grace; set => MallState.Grace = value; }
    public int WeakDays { get => MallState.WeakDays; set => MallState.WeakDays = value; }

    public TaxState TaxState { get; } = new();
    public long TaxPaid { get => TaxState.TaxPaid; set => TaxState.TaxPaid = value; }

    public BoardingState BoardingState { get; } = new();
    public int BoardedToday { get => BoardingState.BoardedToday; set => BoardingState.BoardedToday = value; }
    public int BoardedYesterday { get => BoardingState.BoardedYesterday; set => BoardingState.BoardedYesterday = value; }

    /// <summary>A large shop that lives off the customers who travel to it; low-density shops serve the homes around them instead.</summary>
    public bool IsMall => Kind == BuildingKind.Zoned && Zone == ZoneType.Commercial && !Low;
    /// <summary>A small shop that the homes around it walk to.</summary>
    public bool IsCornerShop => Kind == BuildingKind.Zoned && Zone == ZoneType.Commercial && Low;

    public int Capacity => Industry != IndustryKind.None ? IndustrySpecs.Capacity(Industry, Level) : Specs.Capacity(Zone, Level, Low);
    /// <summary>Power, water and sewer units each level of this building takes.</summary>
    public int LoadPerLevel => Industry != IndustryKind.None ? IndustrySpecs.LoadPerLevel(Industry) : Zone == ZoneType.Industrial ? 2 : 1;
    public int UtilityLoad => Kind == BuildingKind.Zoned && !Abandoned ? Level * LoadPerLevel : 0;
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
    /// <summary>Days in a row the books may close below zero before the city is bankrupt.</summary>
    public const int BankruptDays = 5;
    /// <summary>A construction bond is paid back in equal parts over this many days, with this much interest in all.</summary>
    public const int BondDays = 30;
    public const double BondInterest = 0.15;
    /// <summary>All bonds together may owe at most this many times yesterday's income.</summary>
    public const int BondCapIncomeMultiple = 15;
    public const float CommuteFailMinutes = Shared.CommuteFailMinutes;
    public const int SewagePlantCost = 12_000;
    public const int SewagePlantUpkeep = 180;
    public const int GarbageDumpCost = 10_000;
    public const int GarbageDumpUpkeep = 150;
    public const int BusDepotCost = 8_000, BusDepotUpkeep = 100;
    public const int DumpDailyCapacity = GarbageSpecs.DumpDailyCapacity;
    public const int DumpTrucks = GarbageSpecs.DumpTrucks;
    public const int TruckCapacity = GarbageSpecs.TruckCapacity;
    public const int TrashDays = GarbageSpecs.TrashDays;
    public const float NoSewerPenalty = 0.15f;
    public const float TrashPenalty = 0.2f;

    public static int Capacity(ZoneType z, int level, bool low = false) => z switch
    {
        ZoneType.Residential when low => level switch { 1 => 8, 2 => 14, _ => 24 },
        ZoneType.Commercial when low => level switch { 1 => 4, 2 => 8, _ => 14 },
        ZoneType.Residential => level switch { 1 => 8, 2 => 40, _ => 160 },
        ZoneType.Commercial => level switch { 1 => 4, 2 => 20, _ => 80 },
        ZoneType.Industrial => level switch { 1 => 10, 2 => 40, _ => 120 },
        _ => 0,
    };

    public const int ElementaryCost = 8_000, ElementaryUpkeep = 120, ElementarySeats = CivicSpecs.ElementarySeats, ElementaryRadius = CivicSpecs.ElementaryRadius;
    public const int HighSchoolCost = 14_000, HighSchoolUpkeep = 200, HighSchoolSeats = CivicSpecs.HighSchoolSeats, HighSchoolRadius = CivicSpecs.HighSchoolRadius;
    public const int UniversityCost = 40_000, UniversityUpkeep = 500, UniversitySeats = CivicSpecs.UniversitySeats;
    public const int SmallParkCost = 1_500, SmallParkUpkeep = 15, SmallParkRadius = CivicSpecs.SmallParkRadius;
    public const int LargeParkCost = 6_000, LargeParkUpkeep = 50, LargeParkRadius = CivicSpecs.LargeParkRadius;
    public const float SmallParkBonus = CivicSpecs.SmallParkBonus, LargeParkBonus = CivicSpecs.LargeParkBonus;
    public const int PlaygroundCost = 2_500, PlaygroundUpkeep = 30, PlaygroundRadius = CivicSpecs.PlaygroundRadius;
    public const int SportsParkCost = 9_000, SportsParkUpkeep = 90, SportsParkRadius = CivicSpecs.SportsParkRadius;
    public const int AmusementParkCost = 30_000, AmusementParkUpkeep = 450, AmusementParkRadius = CivicSpecs.AmusementParkRadius;
    public const float PlaygroundBonus = CivicSpecs.PlaygroundBonus, SportsParkBonus = CivicSpecs.SportsParkBonus, AmusementParkBonus = CivicSpecs.AmusementParkBonus;
    /// <summary>Every visitor of an amusement park pays this at the gate.</summary>
    public const int AmusementTicket = 6;
    /// <summary>Minutes between visitor cars setting out for a park, 10:00 to 20:00 (0 = people only walk there).</summary>
    public static int VisitorCarMinutes(BuildingKind k) => CivicSpecs.VisitorCarMinutes(k);
    /// <summary>Residents in reach who walk to the park on a day, per thousand.</summary>
    public static int WalkInPermille(BuildingKind k) => CivicSpecs.WalkInPermille(k);
    /// <summary>Game minutes a visitor who came by car stays before driving home.</summary>
    public const int VisitMinutes = CivicSpecs.VisitMinutes;

    public static bool IsPark(BuildingKind k) => CivicSpecs.IsPark(k);
    /// <summary>How many cells around its lot a park lifts land value and draws visitors from (0 = not a park).</summary>
    public static int ParkRadius(BuildingKind k) => CivicSpecs.ParkRadius(k);
    public static float ParkBonus(BuildingKind k) => CivicSpecs.ParkBonus(k);
    /// <summary>What a placed building does to the land value next to it, and how many cells around its lot feel it, fading with distance. Nothing for the rest.</summary>
    public static (float Value, int Radius) LandEffect(BuildingKind k) => CivicSpecs.LandEffect(k);
    /// <summary>However many services and parks stand around a place, they lift it by this much at most: the best land still needs a short commute.</summary>
    public const float LandLiftMax = CivicSpecs.LandLiftMax;
    /// <summary>However many plants and dumps stand around a place, they spoil it by this much at most.</summary>
    public const float LandSpoilMax = CivicSpecs.LandSpoilMax;
    /// <summary>Share of residents who are of each school age.</summary>
    public const float ElementaryShare = CivicSpecs.ElementaryShare, HighSchoolShare = CivicSpecs.HighSchoolShare, UniversityShare = CivicSpecs.UniversityShare;
    /// <summary>How much each stage adds to a home's education (sums to 1).</summary>
    public const float ElementaryWeight = CivicSpecs.ElementaryWeight, HighSchoolWeight = CivicSpecs.HighSchoolWeight, UniversityWeight = CivicSpecs.UniversityWeight;
    public const float EducationLandValue = 0.1f;

    /// <summary>Tax of a building on land worth $, $$ and $$$: its level says how many people it holds, its land what each of them is worth.</summary>
    public static readonly float[] LandTax = [0.7f, 1f, 1.3f];
    /// <summary>The class of a land value, 1 to 3: the number of $ on the card.</summary>
    public static int LandTier(float value) => value < 0.45f ? 1 : value < 0.72f ? 2 : 3;
    /// <summary>Fully schooled residents pay this much more tax; workplaces gain <see cref="EducationJobTax"/> from the city average.</summary>
    public const float EducationHomeTax = 0.3f, EducationJobTax = 0.2f;

    public const int PoliceCost = 12_000, PoliceUpkeep = 220, PoliceServes = CivicSpecs.PoliceServes;
    public const int FireStationCost = 12_000, FireStationUpkeep = 200, FireStationServes = CivicSpecs.FireStationServes;
    public const int ClinicCost = 15_000, ClinicUpkeep = 260, ClinicServes = CivicSpecs.ClinicServes;
    /// <summary>Police, fire stations and clinics all reach this many cells from their lot.</summary>
    public const int ServiceRadius = CivicSpecs.ServiceRadius;
    /// <summary>Land value lost at a building with <see cref="Building.FireRisk"/> 1, and at a home with <see cref="Building.Health"/> 0.</summary>
    public const float FireLandValue = CivicSpecs.FireLandValue, HealthLandValue = CivicSpecs.HealthLandValue;
    /// <summary>Engines each open fire station keeps, ambulances each open clinic keeps; they wait there until sent out.</summary>
    public const int FireEngines = CivicSpecs.FireEngines, Ambulances = CivicSpecs.Ambulances;
    /// <summary>What <see cref="Building.FireRisk"/> is made of: a floor, then what each level above the first, the zone and derelict neighbours add.</summary>
    public const float FireRiskBase = CivicSpecs.FireRiskBase, FireRiskPerLevel = CivicSpecs.FireRiskPerLevel,
        FireRiskIndustry = CivicSpecs.FireRiskIndustry, FireRiskCommerce = CivicSpecs.FireRiskCommerce, FireRiskFromBlight = CivicSpecs.FireRiskFromBlight;
    /// <summary>What a fire station in reach with full cover takes off it.</summary>
    public const float FireStationRelief = CivicSpecs.FireStationRelief;
    /// <summary>Fires a building with fire risk 1 suffers per game minute.</summary>
    public const float FireEventRate = CivicSpecs.FireEventRate;
    /// <summary>An engine puts a fire out this many game minutes after arriving; a fire no engine reaches in <see cref="FireBurnMinutes"/> takes the building.</summary>
    public const int FireFightMinutes = CivicSpecs.FireFightMinutes, FireBurnMinutes = CivicSpecs.FireBurnMinutes;
    /// <summary>What <see cref="Building.Health"/> is made of: a floor, a clinic in reach with full cover and parks (up to a cap) on top.</summary>
    public const float HealthBase = CivicSpecs.HealthBase, HealthFromClinic = CivicSpecs.HealthFromClinic, HealthFromParkMax = CivicSpecs.HealthFromParkMax;
    /// <summary>What trash on the curb, no water, no sewer and industry within 3 cells (four plants or more) take off it.</summary>
    public const float HealthFromTrash = CivicSpecs.HealthFromTrash, HealthNoWater = CivicSpecs.HealthNoWater,
        HealthNoSewer = CivicSpecs.HealthNoSewer, HealthFromIndustry = CivicSpecs.HealthFromIndustry;
    /// <summary>Emergency calls a home with health 0 makes per game minute.</summary>
    public const float CallRate = CivicSpecs.CallRate;
    /// <summary>An ambulance stays this many game minutes with a patient; a call nobody reaches in <see cref="CallWaitMinutes"/> is missed.</summary>
    public const int TreatMinutes = CivicSpecs.TreatMinutes, CallWaitMinutes = CivicSpecs.CallWaitMinutes;
    /// <summary>Land value lost at a building with <see cref="Building.Crime"/> 1.</summary>
    public const float CrimeLandValue = CivicSpecs.CrimeLandValue;
    /// <summary>Patrol cars each open police station keeps on the road.</summary>
    public const int PatrolCars = CivicSpecs.PatrolCars;
    /// <summary>What <see cref="Building.Crime"/> is made of: a floor, then what poor land, joblessness, missing schools and derelict neighbours add.</summary>
    public const float CrimeBase = CivicSpecs.CrimeBase, CrimeFromLowValue = CivicSpecs.CrimeFromLowValue,
        CrimeFromUnemployment = CivicSpecs.CrimeFromUnemployment, CrimeFromUnemploymentMax = CivicSpecs.CrimeFromUnemploymentMax,
        CrimeFromNoSchool = CivicSpecs.CrimeFromNoSchool, CrimeFromBlight = CivicSpecs.CrimeFromBlight;
    /// <summary>What full police cover and a street patrolled all day take off it.</summary>
    public const float CrimePoliceRelief = CivicSpecs.CrimePoliceRelief, CrimePatrolRelief = CivicSpecs.CrimePatrolRelief;
    /// <summary>Crimes a building with crime 1 suffers per game minute; below <see cref="CrimeQuiet"/> nothing happens.</summary>
    public const float CrimeEventRate = CivicSpecs.CrimeEventRate, CrimeQuiet = CivicSpecs.CrimeQuiet;
    /// <summary>A crime nobody stops is over after this many game minutes; a patrol within <see cref="PatrolSight"/> cells ends it.</summary>
    public const int CrimeMinutes = CivicSpecs.CrimeMinutes, PatrolSight = CivicSpecs.PatrolSight;
    /// <summary>Change in a building's <see cref="Building.CrimeHeat"/> per crime that got away (up) or was caught (down), and what is left of it a day later.</summary>
    public const float CrimeHeatStep = CivicSpecs.CrimeHeatStep, CrimeHeatKeep = CivicSpecs.CrimeHeatKeep, CrimeHeatMax = CivicSpecs.CrimeHeatMax, CrimeHeatMin = CivicSpecs.CrimeHeatMin;
    /// <summary>Game minutes until a street forgets a patrol passed.</summary>
    public const int PatrolFadeMinutes = CivicSpecs.PatrolFadeMinutes;
    /// <summary>Villages get by without these services.</summary>
    public const int ServicesFromPopulation = CivicSpecs.ServicesFromPopulation;

    /// <summary>Side of the square lot, in cells.</summary>
    public static int Size(BuildingKind k) => k switch
    {
        BuildingKind.University or BuildingKind.AmusementPark => 3,
        BuildingKind.MetroStation or BuildingKind.MetroPortal or BuildingKind.SmallPark or BuildingKind.Playground or BuildingKind.Zoned => 1,
        _ => 2,
    };

    public static int UtilityCost(BuildingKind k) => k switch
    {
        BuildingKind.ElementarySchool => ElementaryCost,
        BuildingKind.HighSchool => HighSchoolCost,
        BuildingKind.University => UniversityCost,
        BuildingKind.SmallPark => SmallParkCost,
        BuildingKind.LargePark => LargeParkCost,
        BuildingKind.Playground => PlaygroundCost,
        BuildingKind.SportsPark => SportsParkCost,
        BuildingKind.AmusementPark => AmusementParkCost,
        BuildingKind.PoliceStation => PoliceCost,
        BuildingKind.FireStation => FireStationCost,
        BuildingKind.Clinic => ClinicCost,
        BuildingKind.PowerPlant => PowerPlantCost,
        BuildingKind.MetroStation => MetroNetwork.StationCost,
        BuildingKind.MetroPortal => MetroNetwork.PortalCost,
        BuildingKind.SewagePlant => SewagePlantCost,
        BuildingKind.GarbageDump => GarbageDumpCost,
        BuildingKind.BusDepot => BusDepotCost,
        _ => WaterPumpCost,
    };
    public static int UtilityUpkeep(BuildingKind k) => k switch
    {
        BuildingKind.ElementarySchool => ElementaryUpkeep,
        BuildingKind.HighSchool => HighSchoolUpkeep,
        BuildingKind.University => UniversityUpkeep,
        BuildingKind.SmallPark => SmallParkUpkeep,
        BuildingKind.LargePark => LargeParkUpkeep,
        BuildingKind.Playground => PlaygroundUpkeep,
        BuildingKind.SportsPark => SportsParkUpkeep,
        BuildingKind.AmusementPark => AmusementParkUpkeep,
        BuildingKind.PoliceStation => PoliceUpkeep,
        BuildingKind.FireStation => FireStationUpkeep,
        BuildingKind.Clinic => ClinicUpkeep,
        BuildingKind.PowerPlant => PowerPlantUpkeep,
        BuildingKind.MetroStation or BuildingKind.MetroPortal => MetroNetwork.StationUpkeep,
        BuildingKind.SewagePlant => SewagePlantUpkeep,
        BuildingKind.GarbageDump => GarbageDumpUpkeep,
        BuildingKind.BusDepot => BusDepotUpkeep,
        _ => WaterPumpUpkeep,
    };
}
