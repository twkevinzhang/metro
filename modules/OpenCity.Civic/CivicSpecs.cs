namespace OpenCity.Sim;

/// <summary>The figures public services go by.</summary>
public static class CivicSpecs
{
    public const int ElementarySeats = 600, ElementaryRadius = 12;
    public const int HighSchoolSeats = 900, HighSchoolRadius = 20;
    public const int UniversitySeats = 2_500;
    /// <summary>Cells around a university in which the firms that want graduates gain from it.</summary>
    public const int CampusRadius = 10;

    public const int SmallParkRadius = 3, LargeParkRadius = 6, PlaygroundRadius = 4, SportsParkRadius = 7, AmusementParkRadius = 10;
    public const float SmallParkBonus = 0.14f, LargeParkBonus = 0.24f, PlaygroundBonus = 0.16f, SportsParkBonus = 0.18f, AmusementParkBonus = 0.20f;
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
    /// <summary>People a park holds at once; whoever comes after that is turned away (0 = not a park).</summary>
    public static int ParkCapacity(BuildingKind k) => k switch
    {
        BuildingKind.SmallPark => 40,
        BuildingKind.Playground => 60,
        BuildingKind.LargePark => 300,
        BuildingKind.SportsPark => 400,
        BuildingKind.AmusementPark => 1_500,
        _ => 0,
    };
    /// <summary>From this day of the week on, people plan their own outings and the big parks send for no cars.</summary>
    public const int WeekendFrom = 5;
    /// <summary>Game minutes a visitor who came by car stays before driving home.</summary>
    public const int VisitMinutes = 60;
    /// <summary>Each park sends for its cars this many minutes after the one before it, so that they do not all set out at once.</summary>
    public const int VisitorCarStagger = 3;

    public static bool IsPark(BuildingKind k) => k is BuildingKind.SmallPark or BuildingKind.LargePark or BuildingKind.Playground
        or BuildingKind.SportsPark or BuildingKind.AmusementPark;
    /// <summary>Whether a new or lost building of this kind changes what the services make of the city.</summary>
    public static bool IsCivic(BuildingKind k) => k >= BuildingKind.ElementarySchool;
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
        BuildingKind.CarPark => (0.08f, 8),
        BuildingKind.ParkingGarage => (0.10f, 8),
        BuildingKind.PowerPlant => (-0.10f, 4),
        BuildingKind.SewagePlant => (-0.12f, 4),
        BuildingKind.GarbageDump => (-0.15f, 5),
        _ => (ParkBonus(k), ParkRadius(k)),
    };
    /// <summary>However many services and parks stand around a place, they lift it by this much at most: the best land still needs a short commute.</summary>
    public const float LandLiftMax = 0.6f;
    /// <summary>However many plants and dumps stand around a place, they spoil it by this much at most.</summary>
    public const float LandSpoilMax = 0.25f;

    /// <summary>Villages get by without police, fire brigade and clinics.</summary>
    public const int ServicesFromPopulation = 2_000;
    /// <summary>And without a school until this many live there.</summary>
    public const int SchoolsFromPopulation = 1_000;
    /// <summary>A service is called for once it does not get to more than this share of the people.</summary>
    public const float LeftOutTolerated = 0.1f;
    /// <summary>People one station's staff can look after.</summary>
    public const int PoliceServes = 8_000, FireStationServes = 10_000, ClinicServes = 6_000;
    /// <summary>Police, fire stations and clinics all reach this many cells from their lot.</summary>
    public const int ServiceRadius = 14;
    /// <summary>Stations that lost cars or have too few get them back this often.</summary>
    public const int RefillMinutes = 5;

    /// <summary>Land value lost at a building with <see cref="CivicState.FireRisk"/> 1, and at a home with <see cref="CivicState.Health"/> 0.</summary>
    public const float FireLandValue = 0.13f, HealthLandValue = 0.15f;
    /// <summary>Engines each open fire station keeps, ambulances each open clinic keeps; they wait there until sent out.</summary>
    public const int FireEngines = 2, Ambulances = 2;
    /// <summary>What <see cref="CivicState.FireRisk"/> is made of: a floor, then what each level above the first, the zone and derelict neighbours add.</summary>
    public const float FireRiskBase = 0.35f, FireRiskPerLevel = 0.05f, FireRiskIndustry = 0.2f, FireRiskCommerce = 0.05f, FireRiskFromBlight = 0.3f;
    /// <summary>What it is more in a building that stands derelict itself: nobody is there to notice.</summary>
    public const float FireRiskDerelict = 0.4f;
    /// <summary>What a fire station in reach with full cover takes off it.</summary>
    public const float FireStationRelief = 0.4f;
    /// <summary>Fires a building with fire risk 1 suffers per game minute.</summary>
    public const float FireEventRate = 0.00002f;
    /// <summary>An engine puts a fire out this many game minutes after arriving; a fire no engine reaches in <see cref="FireBurnMinutes"/> takes the building.</summary>
    public const int FireFightMinutes = 20, FireBurnMinutes = 120;
    /// <summary>A building that has burned this long without an engine sets one next door on fire, until so many have caught it.</summary>
    public const int FireSpreadMinutes = 60, FireSpreadMax = 4;
    /// <summary>What <see cref="CivicState.Health"/> is made of: a floor, a clinic in reach with full cover and parks (up to a cap) on top.</summary>
    public const float HealthBase = 0.6f, HealthFromClinic = 0.3f, HealthFromParkMax = 0.1f;
    /// <summary>Health lost in a town home whose people never get out to a mall or a park, and how far a day moves <see cref="CivicState.Leisure"/> towards the share who did.</summary>
    public const float HealthFromStayingIn = 0.2f, LeisureStep = 0.2f;
    /// <summary>Share of a home's workers that is off sick: so much for all the health it is short of, and no more than this.</summary>
    public const float SickPerHealth = 0.2f, SickMax = 0.1f;
    /// <summary>What trash on the curb, no water, no sewer and industry nearby (<see cref="DirtyPlants"/> plants or more) take off it.</summary>
    public const float HealthFromTrash = 0.2f, HealthNoWater = 0.1f, HealthNoSewer = 0.1f, HealthFromIndustry = 0.15f;
    /// <summary>Plants are felt this many cells away, and so many of the dirtiest kind are as bad as it gets.</summary>
    public const int DirtRadius = 3;
    public const float DirtyPlants = 4f;
    /// <summary>Emergency calls a home with health 0 makes per game minute.</summary>
    public const float CallRate = 0.00014f;
    /// <summary>An ambulance stays this many game minutes with a patient; a call nobody reaches in <see cref="CallWaitMinutes"/> is missed.</summary>
    public const int TreatMinutes = 10, CallWaitMinutes = 90;

    /// <summary>Land value lost at a building with <see cref="CivicState.Crime"/> 1.</summary>
    public const float CrimeLandValue = 0.10f;
    /// <summary>Patrol cars each open police station keeps on the road.</summary>
    public const int PatrolCars = 3;
    /// <summary>What <see cref="CivicState.Crime"/> is made of: a floor, then what poor land, joblessness, missing schools and derelict neighbours add.</summary>
    public const float CrimeBase = 0.25f, CrimeFromLowValue = 0.35f, CrimeFromUnemployment = 2f, CrimeFromUnemploymentMax = 0.2f,
        CrimeFromNoSchool = 0.15f, CrimeFromBlight = 0.3f;
    /// <summary>A derelict building is felt this many cells away, and each adds this much of the worst there is.</summary>
    public const int BlightRadius = 3;
    public const float BlightPerBuilding = 1 / 3f;
    /// <summary>What full police cover and a street patrolled all day take off it.</summary>
    public const float CrimePoliceRelief = 0.45f, CrimePatrolRelief = 0.25f;
    /// <summary>Crimes a building with crime 1 suffers per game minute; below <see cref="CrimeQuiet"/> nothing happens.</summary>
    public const float CrimeEventRate = 0.0012f, CrimeQuiet = 0.1f;
    /// <summary>Of a hundred crimes, how many are theft, and how many are that or burglary, or vandalism as well; the rest is arson.</summary>
    public const int TheftBelow = 45, BurglaryBelow = 70, VandalismBelow = 92;
    /// <summary>A crime nobody stops is over after this many game minutes; a patrol within <see cref="PatrolSight"/> cells ends it.</summary>
    public const int CrimeMinutes = 40, PatrolSight = 2;
    /// <summary>Change in a building's <see cref="CivicState.CrimeHeat"/> per crime that got away (up) or was caught (down), and what is left of it a day later.</summary>
    public const float CrimeHeatStep = 0.03f, CrimeHeatKeep = 0.7f, CrimeHeatMax = 0.3f, CrimeHeatMin = -0.15f;
    /// <summary>Share of a day's tax that a shop or firm is short of for each theft or burglary nobody stopped, and the most it can come to.</summary>
    public const float TheftLoss = 0.1f, TheftLossMax = 0.3f;
    /// <summary>What every hundred people from off the map add to <see cref="CivicState.Crime"/> and <see cref="CivicState.FireRisk"/> of the place they work or shop at, and to how often it calls an ambulance (1: as often as a home with health 0).</summary>
    public const float CrimePerHundredOutsiders = 0.1f, FirePerHundredOutsiders = 0.05f, CallsPerHundredOutsiders = 0.5f;
    /// <summary>Share of a day's tax that a shop or firm is short of for each person there no ambulance reached in time, and the most it can come to.</summary>
    public const float UnsavedLoss = 0.1f, UnsavedLossMax = 0.3f;
    /// <summary>Game minutes until a street forgets a patrol passed.</summary>
    public const int PatrolFadeMinutes = 180;
    /// <summary>Spots a patrol car thinks of before it settles for going back to the station.</summary>
    public const int PatrolTries = 16;
}
