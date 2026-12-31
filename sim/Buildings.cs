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
    /// <summary>A corner shop rather than a mall.</summary>
    public bool Low;
    public int Seed;
    /// <summary>Zoned buildings: the age and the main colour they share with their block, see <see cref="Looks"/>; -1 for everything else.</summary>
    public int Look = -1;
    /// <summary>All its doors, at most one to a side, the main one first; none when it has no street.</summary>
    public Doorway[] Doors = [];
    /// <summary>The road cell at its main door, or -1: its address, wherever one is all that is asked for. Setting it leaves it no other.</summary>
    public int AccessCell { get => Doors is [var main, ..] ? main.Cell : -1; set => Doors = OpenCity.Sim.Doors.Only(Cell, Size, value); }
    /// <summary>The day it was put up, or came back into use; long ago when nobody noted it.</summary>
    public int OpenedDay = LongAgo;
    private const int LongAgo = -1000;

    /// <summary>Whether it stood here yesterday at all, so that yesterday's figures say something.</summary>
    public bool HasYesterday(int today) => today > OpenedDay;
    /// <summary>Whether it has been through a day from midnight to midnight, and can be judged by it.</summary>
    public bool HasFullDay(int today) => today > OpenedDay + 1;

    public Lot Lot => new(Id, Seed, Cell, Size, Kind, Zone, Industry, Low, AccessCell, Doors);

    public LandState LandState { get; } = new();
    public byte Level { get => LandState.Level; set => LandState.Level = value; }
    public int BadDays { get => LandState.BadDays; set => LandState.BadDays = value; }
    public int GoodDays { get => LandState.GoodDays; set => LandState.GoodDays = value; }
    public bool Abandoned { get => LandState.Abandoned; set => LandState.Abandoned = value; }
    public ExitReason Exit { get => LandState.Exit; set => LandState.Exit = value; }
    public float Attendance { get => LandState.Attendance; set => LandState.Attendance = value; }
    public float CommuteYesterday { get => LandState.CommuteYesterday; set => LandState.CommuteYesterday = value; }

    public StaffState StaffState { get; } = new();
    public int Occupants { get => StaffState.Occupants; set => StaffState.Occupants = value; }
    public int ArrivalsToday { get => StaffState.ArrivalsToday; set => StaffState.ArrivalsToday = value; }
    public int IdleToday { get => StaffState.IdleToday; set => StaffState.IdleToday = value; }
    public int DueToday { get => StaffState.DueToday; set => StaffState.DueToday = value; }
    public float CommuteSumToday { get => StaffState.CommuteSumToday; set => StaffState.CommuteSumToday = value; }
    public int CommuteCountToday { get => StaffState.CommuteCountToday; set => StaffState.CommuteCountToday = value; }
    public int[] CameBy { get => StaffState.CameBy; set => StaffState.CameBy = value; }
    public int[] CameByYesterday { get => StaffState.CameByYesterday; set => StaffState.CameByYesterday = value; }

    public UtilityState UtilityState { get; } = new();
    public bool Powered { get => UtilityState.Powered; set => UtilityState.Powered = value; }
    public bool Watered { get => UtilityState.Watered; set => UtilityState.Watered = value; }
    public bool Sewered { get => UtilityState.Sewered; set => UtilityState.Sewered = value; }

    public ServiceState ServiceState { get; } = new();
    public GarbageState GarbageState { get; } = new();
    public int Garbage { get => GarbageState.Garbage; set => GarbageState.Garbage = value; }
    public int LastCollectedDay { get => GarbageState.LastCollectedDay; set => GarbageState.LastCollectedDay = value; }
    public bool TrashPile { get => GarbageState.TrashPile; set => GarbageState.TrashPile = value; }
    public int CollectedToday { get => GarbageState.CollectedToday; set => GarbageState.CollectedToday = value; }

    public CivicState CivicState { get; } = new();
    public float Education { get => CivicState.Education; set => CivicState.Education = value; }
    public int VisitorsToday { get => CivicState.VisitorsToday; set => CivicState.VisitorsToday = value; }
    public int VisitorsYesterday { get => CivicState.VisitorsYesterday; set => CivicState.VisitorsYesterday = value; }
    /// <inheritdoc cref="CivicState.VisitorsNow"/>
    public int VisitorsNow => CivicState.VisitorsNow;
    public int TurnedAwayYesterday => CivicState.TurnedAwayYesterday;
    /// <inheritdoc cref="CivicState.Leisure"/>
    public float Leisure => CivicState.Leisure;
    public float OutShareYesterday => CivicState.OutShareYesterday;
    public float Crime { get => CivicState.Crime; set => CivicState.Crime = value; }
    public float CrimeHeat { get => CivicState.CrimeHeat; set => CivicState.CrimeHeat = value; }
    public float FireRisk { get => CivicState.FireRisk; set => CivicState.FireRisk = value; }
    public float Health { get => CivicState.Health; set => CivicState.Health = value; }

    /// <summary>Homes: see <see cref="HappinessState"/>.</summary>
    public HappinessState Happiness { get; } = new();

    public FirmState FirmState { get; } = new();
    public float FreightMean { get => FirmState.FreightMean; set => FirmState.FreightMean = value; }
    public float FreightActualToday { get => FirmState.FreightActualToday; set => FirmState.FreightActualToday = value; }
    public int FreightTripsToday { get => FirmState.FreightTripsToday; set => FirmState.FreightTripsToday = value; }
    public float FreightRatio { get => FirmState.FreightRatio; set => FirmState.FreightRatio = value; }
    /// <inheritdoc cref="FirmState.Packed"/>
    public float Packed { get => FirmState.Packed; set => FirmState.Packed = value; }
    /// <summary>Lorry loads in a logistics park's yard, waiting to go out of town.</summary>
    public int LoadsWaiting { get => FirmState.Waiting; set => FirmState.Waiting = value; }
    public int DeliveriesToday { get => FirmState.DeliveriesToday; set => FirmState.DeliveriesToday = value; }
    public float LastDeliveryRatio { get => FirmState.LastDeliveryRatio; set => FirmState.LastDeliveryRatio = value; }
    /// <inheritdoc cref="FirmState.ExportsToday"/>
    public int ExportsToday { get => FirmState.ExportsToday; set => FirmState.ExportsToday = value; }
    public int ExportsYesterday { get => FirmState.ExportsYesterday; set => FirmState.ExportsYesterday = value; }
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

    /// <summary>What the player is shown of its traffic; see <see cref="OpenCity.Sim.LastDay"/>.</summary>
    public LastDay LastDay { get; } = new();
    /// <summary>Its last bad days in a row, the oldest first; see <see cref="SimWorld.PastDaysOf"/>.</summary>
    public List<PastDay> Past { get; } = [];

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
    public int LoadPerLevel => UtilitySpecs.LoadPerLevel(Zone, Industry);
    public int UtilityLoad => UtilitySpecs.Load(Kind, Zone, Industry, Level, Abandoned);
    public bool HasUtilities => Powered && Watered;
}

public static class Specs
{
    public const long StartMoney = FinanceSpecs.StartMoney;
    public const int RoadCostPer2Lanes = 100;
    public const int RoadUpkeepPer2Lanes = 2;
    public const int BulldozeCost = 20;
    public static int InterchangeCost(InterchangeKind kind, Aloft aloft = Aloft.None) => aloft != Aloft.None ? kind == InterchangeKind.Trumpet ? 40_000 : 70_000 : kind switch { InterchangeKind.Diamond => 15_000, InterchangeKind.Roundabout => 20_000, InterchangeKind.Trumpet => 25_000, _ => 45_000 };
    public static int InterchangeUpkeep(InterchangeKind kind, Aloft aloft = Aloft.None) => aloft != Aloft.None ? kind == InterchangeKind.Trumpet ? 250 : 400 : kind switch { InterchangeKind.Diamond => 100, InterchangeKind.Roundabout => 120, InterchangeKind.Trumpet => 150, _ => 250 };
    public static int RoundaboutCost(RoundaboutSize size) => size == RoundaboutSize.Large ? 8_000 : 3_000;
    /// <summary>For all of a large one, its ring included.</summary>
    public static int RoundaboutUpkeep(RoundaboutSize size) => size == RoundaboutSize.Large ? 50 : 20;
    public const int PowerPlantCost = UtilitySpecs.PowerPlantCost;
    public const int WaterPumpCost = UtilitySpecs.WaterPumpCost;
    public const int PowerPlantUpkeep = UtilitySpecs.PowerPlantUpkeep;
    public const int WaterPumpUpkeep = UtilitySpecs.WaterPumpUpkeep;
    public const int UtilityCapacity = UtilitySpecs.PlantCapacity;
    public const int BankruptDays = FinanceSpecs.BankruptDays;
    public const int BondDays = FinanceSpecs.BondDays;
    public const float CommuteFailMinutes = Shared.CommuteFailMinutes;
    public const int SewagePlantCost = UtilitySpecs.SewagePlantCost;
    public const int SewagePlantUpkeep = UtilitySpecs.SewagePlantUpkeep;
    public const int GarbageDumpCost = 10_000;
    public const int GarbageDumpUpkeep = 150;
    public const int BusDepotCost = 8_000, BusDepotUpkeep = 100;
    public const int CoachTerminalCost = 20_000, CoachTerminalUpkeep = 200;
    public const int CarParkCost = 8_000, CarParkUpkeep = 40, CarParkSpaces = 80;
    public const int ParkingGarageCost = 30_000, ParkingGarageUpkeep = 150, ParkingGarageSpaces = 240;
    /// <summary>What a car pays each time it parks at a car park, whoever is in it and however long it stays.</summary>
    public const int ParkingFee = 3;
    /// <summary>Spaces every building has for the cars of its own staff and customers, and those a mall has besides, which its staff leave to the customers.</summary>
    public const int OwnSpaces = 20, MallCustomerSpaces = 10;
    public static bool IsCarPark(BuildingKind k) => k is BuildingKind.CarPark or BuildingKind.ParkingGarage;
    public const int DumpDailyCapacity = GarbageSpecs.DumpDailyCapacity;

    public static int Capacity(ZoneType z, int level, bool low = false) => z switch
    {
        ZoneType.Residential => HomeSpecs.Capacity(level),
        ZoneType.Commercial => ShopSpecs.Capacity(level, low),
        ZoneType.Industrial => level switch { 1 => 10, 2 => 40, _ => 120 },
        _ => 0,
    };

    public const int ElementaryCost = 8_000, ElementaryUpkeep = 120, ElementarySeats = CivicSpecs.ElementarySeats, ElementaryRadius = CivicSpecs.ElementaryRadius;
    public const int HighSchoolCost = 14_000, HighSchoolUpkeep = 200, HighSchoolSeats = CivicSpecs.HighSchoolSeats, HighSchoolRadius = CivicSpecs.HighSchoolRadius;
    public const int UniversityCost = 40_000, UniversityUpkeep = 500, UniversitySeats = CivicSpecs.UniversitySeats;
    public const int SmallParkCost = 1_500, SmallParkUpkeep = 15;
    public const int LargeParkCost = 6_000, LargeParkUpkeep = 50, LargeParkRadius = CivicSpecs.LargeParkRadius;
    public const float SmallParkBonus = CivicSpecs.SmallParkBonus, LargeParkBonus = CivicSpecs.LargeParkBonus;
    public const int PlaygroundCost = 2_500, PlaygroundUpkeep = 30;
    public const int SportsParkCost = 9_000, SportsParkUpkeep = 90;
    public const int AmusementParkCost = 30_000, AmusementParkUpkeep = 450;
    public const float PlaygroundBonus = CivicSpecs.PlaygroundBonus, SportsParkBonus = CivicSpecs.SportsParkBonus, AmusementParkBonus = CivicSpecs.AmusementParkBonus;
    /// <summary>The two landmarks a city chooses between once: what either costs, and its upkeep, which is the same in a city of any size.</summary>
    public const int SignatureCost = 500_000, SignatureUpkeep = 3_000;
    /// <summary>The same for the stage before.</summary>
    public const int MarketCost = 300_000, MarketUpkeep = 1_800;
    /// <summary>And for the stage after.</summary>
    public const int PortCost = 750_000, PortUpkeep = 4_500;
    /// <summary>The two landmarks of each stage that has any, by its place among <see cref="Milestones"/>.</summary>
    private static readonly BuildingKind[][] Landmarks = [[BuildingKind.NightMarket, BuildingKind.WholesaleMarket], [BuildingKind.CentralPark, BuildingKind.ConventionCenter], [BuildingKind.FreightStation, BuildingKind.Airport]];
    public static ReadOnlySpan<BuildingKind> LandmarksOf(int stage) => stage >= 0 && stage < Landmarks.Length ? Landmarks[stage] : [];
    /// <summary>The stage a landmark can be chosen at, -1 for any other building.</summary>
    public static int StageOf(BuildingKind k) => k switch
    {
        BuildingKind.NightMarket or BuildingKind.WholesaleMarket => 0,
        BuildingKind.CentralPark or BuildingKind.ConventionCenter => 1,
        BuildingKind.FreightStation or BuildingKind.Airport => 2,
        _ => -1,
    };
    public static bool IsSignature(BuildingKind k) => StageOf(k) >= 0;
    /// <summary>Every visitor of an amusement park pays this at the gate.</summary>
    public const int AmusementTicket = 6;
    /// <inheritdoc cref="CivicSpecs.ParkCapacity"/>
    public static int ParkCapacity(BuildingKind k) => CivicSpecs.ParkCapacity(k);

    public static bool IsPark(BuildingKind k) => CivicSpecs.IsPark(k);
    /// <summary>How many cells around its lot a park does people good and draws visitors from (0 = not a park).</summary>
    public static int ParkRadius(BuildingKind k) => CivicSpecs.ParkRadius(k);
    public const int PoliceCost = 6_000, PoliceUpkeep = 275, PoliceServes = CivicSpecs.PoliceServes;
    public const int FireStationCost = 6_000, FireStationUpkeep = 250, FireStationServes = CivicSpecs.FireStationServes;
    public const int ClinicCost = 7_500, ClinicUpkeep = 325, ClinicServes = CivicSpecs.ClinicServes;
    /// <summary>Police, fire stations and clinics all reach this many cells from their lot.</summary>
    public const int ServiceRadius = CivicSpecs.ServiceRadius;
    /// <summary>A fire no engine reaches in this many game minutes takes the building.</summary>
    public const int FireBurnMinutes = CivicSpecs.FireBurnMinutes;
    /// <summary>An ambulance stays this many game minutes with a patient; a call nobody reaches in <see cref="CallWaitMinutes"/> is missed.</summary>
    public const int TreatMinutes = CivicSpecs.TreatMinutes, CallWaitMinutes = CivicSpecs.CallWaitMinutes;
    /// <summary>Patrol cars each open police station keeps on the road.</summary>
    public const int PatrolCars = CivicSpecs.PatrolCars;
    /// <summary>A crime nobody stops is over after this many game minutes; a patrol within <see cref="CivicSpecs.PatrolSight"/> cells ends it.</summary>
    public const int CrimeMinutes = CivicSpecs.CrimeMinutes;
    /// <summary>Game minutes until a street forgets a patrol passed.</summary>
    public const int PatrolFadeMinutes = CivicSpecs.PatrolFadeMinutes;

    /// <summary>Side of the square lot, in cells.</summary>
    public static int Size(BuildingKind k) => k switch
    {
        BuildingKind.Airport => 10,
        BuildingKind.FreightStation => 6,
        BuildingKind.CentralPark => 5,
        BuildingKind.ConventionCenter or BuildingKind.NightMarket or BuildingKind.WholesaleMarket => 4,
        BuildingKind.University or BuildingKind.AmusementPark => 3,
        BuildingKind.MetroStation or BuildingKind.MetroPortal or BuildingKind.SmallPark or BuildingKind.Playground or BuildingKind.Zoned or BuildingKind.ServicePoint => 1,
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
        BuildingKind.CoachTerminal => CoachTerminalCost,
        BuildingKind.CarPark => CarParkCost,
        BuildingKind.ParkingGarage => ParkingGarageCost,
        BuildingKind.ServicePoint => ServiceSpecs.Cost,
        BuildingKind.CentralPark or BuildingKind.ConventionCenter => SignatureCost,
        BuildingKind.NightMarket or BuildingKind.WholesaleMarket => MarketCost,
        BuildingKind.FreightStation or BuildingKind.Airport => PortCost,
        _ => WaterPumpCost,
    };
    /// <summary>What it costs a day in a city that pays so many times the usual upkeep; stations, bus depots, coach terminals, car parks and landmarks cost the same in any.</summary>
    public static long UtilityUpkeep(BuildingKind k, double factor) =>
        IsSignature(k) || k is BuildingKind.MetroStation or BuildingKind.MetroPortal or BuildingKind.BusDepot or BuildingKind.CoachTerminal or BuildingKind.CarPark or BuildingKind.ParkingGarage or BuildingKind.ServicePoint ? UtilityUpkeep(k) : (long)Math.Round(UtilityUpkeep(k) * factor);

    /// <summary>What it costs a day in a city without people; see <see cref="SimWorld.UpkeepFactor"/>.</summary>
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
        BuildingKind.CoachTerminal => CoachTerminalUpkeep,
        BuildingKind.CarPark => CarParkUpkeep,
        BuildingKind.ParkingGarage => ParkingGarageUpkeep,
        BuildingKind.ServicePoint => ServiceSpecs.Upkeep,
        BuildingKind.CentralPark or BuildingKind.ConventionCenter => SignatureUpkeep,
        BuildingKind.NightMarket or BuildingKind.WholesaleMarket => MarketUpkeep,
        BuildingKind.FreightStation or BuildingKind.Airport => PortUpkeep,
        _ => WaterPumpUpkeep,
    };
}
