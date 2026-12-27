namespace OpenCity.Sim;

/// <summary>What the plants give and cost, and what buildings take.</summary>
public static class UtilitySpecs
{
    public const int PowerPlantCost = 20_000, PowerPlantUpkeep = 300;
    public const int WaterPumpCost = 15_000, WaterPumpUpkeep = 200;
    public const int SewagePlantCost = 12_000, SewagePlantUpkeep = 180;
    /// <summary>Units one plant of any of the three kinds supplies.</summary>
    public const int PlantCapacity = 400;

    /// <summary>Power, water and sewer units per building level.</summary>
    public static int LoadPerLevel(IndustryKind k) => k switch { IndustryKind.Logistics => 1, IndustryKind.Electronics => 4, _ => 2 };
    /// <summary>The same for any zoned building: homes and shops take one unit.</summary>
    public static int LoadPerLevel(ZoneType zone, IndustryKind industry) => industry != IndustryKind.None || zone == ZoneType.Industrial ? LoadPerLevel(industry) : 1;
    /// <summary>
    /// What is built by hand and stands still without power or water. The two plants that make those must not wait for each
    /// other, or a city that lost both would never get them back; buses and parked cars need neither.
    /// </summary>
    public static bool StopsWithout(BuildingKind kind) => kind is not (BuildingKind.Zoned or BuildingKind.PowerPlant or BuildingKind.WaterPump
        or BuildingKind.MetroPortal or BuildingKind.BusDepot or BuildingKind.CoachTerminal or BuildingKind.CarPark or BuildingKind.ParkingGarage);

    /// <summary>What a building takes of each supply: nothing when nobody is in it. Services and plants are not counted: a road that is supplied is enough for them.</summary>
    public static int Load(BuildingKind kind, ZoneType zone, IndustryKind industry, int level, bool abandoned) =>
        kind == BuildingKind.Zoned && !abandoned ? level * LoadPerLevel(zone, industry) : 0;
}
