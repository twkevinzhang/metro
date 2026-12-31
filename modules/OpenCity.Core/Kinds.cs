namespace OpenCity.Sim;

public enum ZoneType : byte { None = 0, Residential = 1, Commercial = 2, Industrial = 3 }

public enum BuildingKind : byte { Zoned = 0, PowerPlant = 1, WaterPump = 2, MetroStation = 3, SewagePlant = 4, GarbageDump = 5,
    ElementarySchool = 6, HighSchool = 7, University = 8, SmallPark = 9, LargePark = 10,
    PoliceStation = 11, FireStation = 12, Clinic = 13,
    Playground = 14, AmusementPark = 15, SportsPark = 16, MetroPortal = 17, BusDepot = 18, CoachTerminal = 19,
    CarPark = 20, ParkingGarage = 21, ServicePoint = 22,
    /// <summary>The two of which a city gets one, for good.</summary>
    CentralPark = 23, ConventionCenter = 24,
    /// <summary>The same for the stage before.</summary>
    NightMarket = 25, WholesaleMarket = 26,
    /// <summary>And for the stage after.</summary>
    FreightStation = 27, Airport = 28,
}

/// <summary>What an industrial cell is set aside for. The player pays to prepare the land; firms of that kind move in when the market wants to.</summary>
public enum IndustryKind : byte { None = 0, Manufacturing = 1, Logistics = 2, Electronics = 3, Headquarters = 4 }

/// <summary>How far somebody has got at school; each stage builds on the one before.</summary>
public enum Schooling : byte { None = 0, Elementary = 1, HighSchool = 2, University = 3 }

/// <summary>Why no firm will move onto a prepared cell.</summary>
public enum IndustryBlock : byte { None, NotIndustry, Education, Road, Customers, ShopNearby,
    /// <summary>Lorries do not get there: there is nothing but a walkway beside it.</summary>
    OnWalkway,
}

/// <summary>Why whoever is in a building would rather move, see <see cref="MoveOut"/>. Customers: what closed a mall.</summary>
public enum ExitReason : byte
{
    None, Attendance, Freight, Utilities,
    /// <summary>No longer given, now that taxes cannot be set; it stays so that saves keep their numbers.</summary>
    Tax,
    Customers,
    /// <summary>Homes: those who live there travel too long to work.</summary>
    Commute,
}

/// <summary>How somebody travels; a bus combined with the metro counts as metro.</summary>
public enum ShopMode : byte
{
    Car, Bus, Metro, Walk,
    /// <summary>To work only: by car as far as a car park, and on from there by bus or metro.</summary>
    ParkRide,
}

public static class ShopModes
{
    /// <summary>How many ways there are to get to work. Shoppers know all but the last.</summary>
    public const int ToWork = 5;
}

/// <summary>What a building still lacks to grow a level.</summary>
[Flags]
public enum UpgradeNeed { None = 0, Full = 1, Demand = 2, Power = 8, Water = 16, Sewage = 32, Trash = 64, Customers = 128,
    /// <summary>Homes: for the third level, a corner shop nearby.</summary>
    Shop = 256,
    /// <summary>Corner shops: too few people live around.</summary>
    Homes = 512,
    /// <summary>For the third level: too few people come to work and to shop around.</summary>
    Bustle = 1024,
}
