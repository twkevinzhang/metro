namespace OpenCity.Sim;

public enum ZoneType : byte { None = 0, Residential = 1, Commercial = 2, Industrial = 3 }

public enum BuildingKind : byte { Zoned = 0, PowerPlant = 1, WaterPump = 2, MetroStation = 3, SewagePlant = 4, GarbageDump = 5,
    ElementarySchool = 6, HighSchool = 7, University = 8, SmallPark = 9, LargePark = 10,
    PoliceStation = 11, FireStation = 12, Clinic = 13,
    Playground = 14, AmusementPark = 15, SportsPark = 16, MetroPortal = 17, BusDepot = 18,
}

/// <summary>What a building still lacks to grow a level.</summary>
[Flags]
public enum UpgradeNeed { None = 0, Full = 1, Demand = 2, LandValue = 4, Power = 8, Water = 16, Sewage = 32, Trash = 64, Customers = 128,
    /// <summary>Homes: the land would be good enough if there were a corner shop nearby.</summary>
    Shop = 256,
    /// <summary>Corner shops: too few people live around.</summary>
    Homes = 512,
}

public sealed class Building
{
    public int Id;
    public Int2 Cell;
    public int Size = 1;
    public BuildingKind Kind;
    public ZoneType Zone;
    /// <summary>What kind of industry an industrial building is; None for everything else.</summary>
    public IndustryKind Industry;
    public byte Level = 1;
    public int Occupants;
    public float LandValue = 0.7f;
    /// <summary>The part of <see cref="LandValue"/> the building earns itself by its commute and services; the rest comes from its surroundings.</summary>
    public float OwnValue = 0.7f;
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
    /// <summary>Staff whose working day began today, whether or not they could set out.</summary>
    public int DueToday;
    public float CommuteSumToday;
    public int CommuteCountToday;
    public float Attendance = 1f;
    /// <summary>Industry: free-flow seconds its average lorry trip would take, and today's actual seconds and trips ended so far.</summary>
    public float FreightMean, FreightActualToday;
    public int FreightTripsToday;
    /// <summary>Industry: how much longer than on empty streets its lorries took over the last full day (1 = none went out).</summary>
    public float FreightRatio = 1f;
    /// <summary>Logistics: restocking lorries sent to malls today, and how much longer than on empty streets the last one took.</summary>
    public int DeliveriesToday;
    public float LastDeliveryRatio = 1f;
    /// <summary>Logistics: the malls it delivered to today (not saved).</summary>
    public readonly HashSet<int> ServedMalls = [];
    /// <summary>Industry: what made the last full day a bad one, or None.</summary>
    public ExitReason Exit;
    /// <summary>Homes: schooling its residents get, 0..1 (see <see cref="SimWorld.RecomputeCivic"/>).</summary>
    public float Education;
    /// <summary>Homes and industry: average commute of residents or staff over the last full day, in game minutes (0 = nobody commuted).</summary>
    public float CommuteYesterday;
    /// <summary>Homes, shops and industry: the tax paid for the last full day.</summary>
    public long TaxPaid;
    /// <summary>Parks: people who came today so far, and over the last full day.</summary>
    public int VisitorsToday, VisitorsYesterday;
    /// <summary>Metro stations: people who boarded a train here (transfers included), today so far and over the last full day.</summary>
    public int BoardedToday, BoardedYesterday;
    /// <summary>Zoned buildings: how crime-ridden the place is, 0..1 (see <see cref="SimWorld.CrimeAt"/>).</summary>
    public float Crime;
    /// <summary>Lasting mark of recent crimes here: up for each one that got away, down for each one caught.</summary>
    public float CrimeHeat;
    /// <summary>Zoned buildings: how likely a fire is here, 0..1 (see <see cref="SimWorld.FireRiskAt"/>).</summary>
    public float FireRisk;
    /// <summary>Homes: how healthy life is here, 0..1 (see <see cref="SimWorld.HealthAt"/>).</summary>
    public float Health = 1f;

    /// <summary>A home or shop built as low density: it keeps that kind even when the land is repainted around it.</summary>
    public bool Low;

    /// <summary>A large shop that lives off the customers who travel to it; low-density shops serve the homes around them instead.</summary>
    public bool IsMall => Kind == BuildingKind.Zoned && Zone == ZoneType.Commercial && !Low;
    /// <summary>A small shop that the homes around it walk to.</summary>
    public bool IsCornerShop => Kind == BuildingKind.Zoned && Zone == ZoneType.Commercial && Low;
    /// <summary>Malls: customers who came today so far, and those who set out for it today, still on their way included.</summary>
    public int CustomersToday, CustomersBound;
    /// <summary>Malls: shares on the shelves; each customer takes one.</summary>
    public int Stock;
    /// <summary>Malls: shares ordered and still on their way.</summary>
    public int OnTheWay;
    /// <summary>Malls: customers sent home empty-handed today.</summary>
    public int EmptyToday;
    /// <summary>Malls: customers sent home empty-handed yesterday.</summary>
    public int EmptyYesterday;
    /// <summary>Malls: lorries that arrived today from outside the map and from logistics parks, and the same for the last full days, newest first, three at most.</summary>
    public int OutsideLoadsToday, ParkLoadsToday;
    public int[] RecentOutsideLoads = [], RecentParkLoads = [];
    /// <summary>Malls: today's and yesterday's customers by the way they came, indexed by <see cref="ShopMode"/>.</summary>
    public int[] ArrivedBy = new int[3], ArrivedByYesterday = new int[3];
    /// <summary>Malls: customers on each of the last full days it was open, newest first, three at most.</summary>
    public int[] RecentCustomers = [];
    /// <summary>Malls: it was already open at the last midnight, so today will count as a full day.</summary>
    public bool OpenAllDay;
    /// <summary>Malls: full days it is still left in peace, and weak days in a row since.</summary>
    public int Grace = CommerceSpecs.GraceDays, WeakDays;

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
    public const float CommuteFailMinutes = 90f;
    public const int SewagePlantCost = 12_000;
    public const int SewagePlantUpkeep = 180;
    public const int GarbageDumpCost = 10_000;
    public const int GarbageDumpUpkeep = 150;
    public const int BusDepotCost = 8_000, BusDepotUpkeep = 100;
    public const int DumpDailyCapacity = 12_000;
    public const int DumpTrucks = 10;
    public const int TruckCapacity = 200;
    public const int TrashDays = 3;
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

    public const int ElementaryCost = 8_000, ElementaryUpkeep = 120, ElementarySeats = 600, ElementaryRadius = 12;
    public const int HighSchoolCost = 14_000, HighSchoolUpkeep = 200, HighSchoolSeats = 900, HighSchoolRadius = 20;
    public const int UniversityCost = 40_000, UniversityUpkeep = 500, UniversitySeats = 2_500;
    public const int SmallParkCost = 1_500, SmallParkUpkeep = 15, SmallParkRadius = 3;
    public const int LargeParkCost = 6_000, LargeParkUpkeep = 50, LargeParkRadius = 6;
    public const float SmallParkBonus = 0.14f, LargeParkBonus = 0.24f;
    public const int PlaygroundCost = 2_500, PlaygroundUpkeep = 30, PlaygroundRadius = 4;
    public const int SportsParkCost = 9_000, SportsParkUpkeep = 90, SportsParkRadius = 7;
    public const int AmusementParkCost = 30_000, AmusementParkUpkeep = 450, AmusementParkRadius = 10;
    public const float PlaygroundBonus = 0.16f, SportsParkBonus = 0.18f, AmusementParkBonus = 0.20f;
    /// <summary>Every visitor of an amusement park pays this at the gate.</summary>
    public const int AmusementTicket = 6;
    /// <summary>Minutes between visitor cars setting out for a park, 10:00 to 20:00 (0 = people only walk there).</summary>
    public static int VisitorCarMinutes(BuildingKind k) => k switch { BuildingKind.AmusementPark => 5, BuildingKind.SportsPark => 10, _ => 0 };
    /// <summary>Residents in reach who walk to the park on a day, per thousand.</summary>
    public static int WalkInPermille(BuildingKind k) => k switch
    {
        BuildingKind.Playground => 60,
        BuildingKind.SmallPark or BuildingKind.LargePark => 40,
        BuildingKind.SportsPark => 30,
        BuildingKind.AmusementPark => 20,
        _ => 0,
    };
    /// <summary>Game minutes a visitor who came by car stays before driving home.</summary>
    public const int VisitMinutes = 60;

    public static bool IsPark(BuildingKind k) => k is BuildingKind.SmallPark or BuildingKind.LargePark or BuildingKind.Playground
        or BuildingKind.SportsPark or BuildingKind.AmusementPark;
    /// <summary>How many cells around its lot a park lifts land value and draws visitors from (0 = not a park).</summary>
    public static int ParkRadius(BuildingKind k) => k switch
    {
        BuildingKind.SmallPark => SmallParkRadius,
        BuildingKind.LargePark => LargeParkRadius,
        BuildingKind.Playground => PlaygroundRadius,
        BuildingKind.SportsPark => SportsParkRadius,
        BuildingKind.AmusementPark => AmusementParkRadius,
        _ => 0,
    };
    public static float ParkBonus(BuildingKind k) => k switch
    {
        BuildingKind.SmallPark => SmallParkBonus,
        BuildingKind.LargePark => LargeParkBonus,
        BuildingKind.Playground => PlaygroundBonus,
        BuildingKind.SportsPark => SportsParkBonus,
        BuildingKind.AmusementPark => AmusementParkBonus,
        _ => 0,
    };
    /// <summary>What a placed building does to the land value next to it, and how many cells around its lot feel it, fading with distance. Nothing for the rest.</summary>
    public static (float Value, int Radius) LandEffect(BuildingKind k) => k switch
    {
        BuildingKind.ElementarySchool or BuildingKind.HighSchool => (0.12f, 8),
        BuildingKind.University => (0.16f, 10),
        BuildingKind.PoliceStation => (0.10f, 8),
        BuildingKind.FireStation => (0.10f, 8),
        BuildingKind.Clinic => (0.12f, 8),
        BuildingKind.PowerPlant => (-0.10f, 4),
        BuildingKind.SewagePlant => (-0.12f, 4),
        BuildingKind.GarbageDump => (-0.15f, 5),
        _ => (ParkBonus(k), ParkRadius(k)),
    };
    /// <summary>However many services and parks stand around a place, they lift it by this much at most: the best land still needs a short commute.</summary>
    public const float LandLiftMax = 0.6f;
    /// <summary>However many plants and dumps stand around a place, they spoil it by this much at most.</summary>
    public const float LandSpoilMax = 0.25f;
    /// <summary>Share of residents who are of each school age.</summary>
    public const float ElementaryShare = 0.10f, HighSchoolShare = 0.07f, UniversityShare = 0.05f;
    /// <summary>How much each stage adds to a home's education (sums to 1).</summary>
    public const float ElementaryWeight = 0.4f, HighSchoolWeight = 0.35f, UniversityWeight = 0.25f;
    public const float EducationLandValue = 0.1f;

    /// <summary>Tax of a building on land worth $, $$ and $$$: its level says how many people it holds, its land what each of them is worth.</summary>
    public static readonly float[] LandTax = [0.7f, 1f, 1.3f];
    /// <summary>The class of a land value, 1 to 3: the number of $ on the card.</summary>
    public static int LandTier(float value) => value < 0.45f ? 1 : value < 0.72f ? 2 : 3;
    /// <summary>Fully schooled residents pay this much more tax; workplaces gain <see cref="EducationJobTax"/> from the city average.</summary>
    public const float EducationHomeTax = 0.3f, EducationJobTax = 0.2f;

    public const int PoliceCost = 12_000, PoliceUpkeep = 220, PoliceServes = 8_000;
    public const int FireStationCost = 12_000, FireStationUpkeep = 200, FireStationServes = 10_000;
    public const int ClinicCost = 15_000, ClinicUpkeep = 260, ClinicServes = 6_000;
    /// <summary>Police, fire stations and clinics all reach this many cells from their lot.</summary>
    public const int ServiceRadius = 14;
    /// <summary>Land value lost at a building with <see cref="Building.FireRisk"/> 1, and at a home with <see cref="Building.Health"/> 0.</summary>
    public const float FireLandValue = 0.13f, HealthLandValue = 0.15f;
    /// <summary>Engines each open fire station keeps, ambulances each open clinic keeps; they wait there until sent out.</summary>
    public const int FireEngines = 2, Ambulances = 2;
    /// <summary>What <see cref="Building.FireRisk"/> is made of: a floor, then what each level above the first, the zone and derelict neighbours add.</summary>
    public const float FireRiskBase = 0.35f, FireRiskPerLevel = 0.05f, FireRiskIndustry = 0.2f, FireRiskCommerce = 0.05f, FireRiskFromBlight = 0.15f;
    /// <summary>What a fire station in reach with full cover takes off it.</summary>
    public const float FireStationRelief = 0.4f;
    /// <summary>Fires a building with fire risk 1 suffers per game minute.</summary>
    public const float FireEventRate = 0.00002f;
    /// <summary>An engine puts a fire out this many game minutes after arriving; a fire no engine reaches in <see cref="FireBurnMinutes"/> takes the building.</summary>
    public const int FireFightMinutes = 20, FireBurnMinutes = 120;
    /// <summary>What <see cref="Building.Health"/> is made of: a floor, a clinic in reach with full cover and parks (up to a cap) on top.</summary>
    public const float HealthBase = 0.6f, HealthFromClinic = 0.3f, HealthFromParkMax = 0.1f;
    /// <summary>What trash on the curb, no water, no sewer and industry within 3 cells (four plants or more) take off it.</summary>
    public const float HealthFromTrash = 0.2f, HealthNoWater = 0.1f, HealthNoSewer = 0.1f, HealthFromIndustry = 0.15f;
    /// <summary>Emergency calls a home with health 0 makes per game minute.</summary>
    public const float CallRate = 0.00014f;
    /// <summary>An ambulance stays this many game minutes with a patient; a call nobody reaches in <see cref="CallWaitMinutes"/> is missed.</summary>
    public const int TreatMinutes = 10, CallWaitMinutes = 90;
    /// <summary>Land value lost at a building with <see cref="Building.Crime"/> 1.</summary>
    public const float CrimeLandValue = 0.10f;
    /// <summary>Patrol cars each open police station keeps on the road.</summary>
    public const int PatrolCars = 3;
    /// <summary>What <see cref="Building.Crime"/> is made of: a floor, then what poor land, joblessness, missing schools and derelict neighbours add.</summary>
    public const float CrimeBase = 0.25f, CrimeFromLowValue = 0.35f, CrimeFromUnemployment = 2f, CrimeFromUnemploymentMax = 0.2f,
        CrimeFromNoSchool = 0.15f, CrimeFromBlight = 0.15f;
    /// <summary>What full police cover and a street patrolled all day take off it.</summary>
    public const float CrimePoliceRelief = 0.45f, CrimePatrolRelief = 0.25f;
    /// <summary>Crimes a building with crime 1 suffers per game minute; below <see cref="CrimeQuiet"/> nothing happens.</summary>
    public const float CrimeEventRate = 0.0012f, CrimeQuiet = 0.1f;
    /// <summary>A crime nobody stops is over after this many game minutes; a patrol within <see cref="PatrolSight"/> cells ends it.</summary>
    public const int CrimeMinutes = 40, PatrolSight = 2;
    /// <summary>Change in a building's <see cref="Building.CrimeHeat"/> per crime that got away (up) or was caught (down), and what is left of it a day later.</summary>
    public const float CrimeHeatStep = 0.03f, CrimeHeatKeep = 0.7f, CrimeHeatMax = 0.3f, CrimeHeatMin = -0.15f;
    /// <summary>Game minutes until a street forgets a patrol passed.</summary>
    public const int PatrolFadeMinutes = 180;
    /// <summary>Villages get by without these services.</summary>
    public const int ServicesFromPopulation = 2_000;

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
