namespace OpenCity.Sim;

/// <summary>The people of the city.</summary>
/// <param name="Population">Who lives here; decides whether the place is a town.</param>
/// <param name="Heads">Everybody the services have to look after, people from off the map included.</param>
/// <param name="Unschooled">Those of them who never finished elementary school, residents or not.</param>
public readonly record struct Headcount(int Population, int Heads, int Employed, int Unemployed, int Unschooled = 0)
{
    /// <summary>How many people of the usual kind it takes to keep the services as busy.</summary>
    public int Load => Heads + (CivicSpecs.UnschooledCountAs - 1) * Unschooled;
}

/// <summary>What others make of life in a building, and the services go by. <paramref name="Pollution"/> is that of the firm in it, 0..1; <paramref name="Unschooled"/>, how many people without schooling are there: residents at home, those from off the map where they work or came to shop.</summary>
public readonly record struct Conditions(float LandValue, bool TrashPile, bool Watered, bool Sewered, float Pollution, int Unschooled = 0);

/// <summary>Where a service gets to, and how far its staff stretches over the whole population, 0..1.</summary>
public readonly record struct ServiceReach(bool[] Near, float Cover)
{
    public float At(int cell) => Near[cell] ? Cover : 0;
    public float At(Int2 c) => Grid.InBounds(c) ? At(Grid.Index(c)) : 0;
}

/// <summary>The city as the services find their way about it.</summary>
internal sealed class CityMap(IBuildings buildings, int[] buildingAt, RoadNetwork roads, RoadComponents components)
{
    public IBuildings Buildings => buildings;
    public RoadNetwork Roads => roads;

    /// <summary>Every building there is, by number.</summary>
    public IEnumerable<Lot> Lots()
    {
        for (var id = 0; id < buildings.Count; id++)
            if (buildings.Exists(id)) yield return buildings.Lot(id);
    }

    public Lot? Find(int id) => buildings.Exists(id) ? buildings.Lot(id) : null;

    public Lot? On(Int2 c) => Grid.InBounds(c) ? Find(buildingAt[Grid.Index(c)]) : null;

    public int ComponentOf(int roadCell) => components.Of(roadCell);

    /// <summary>Whether one can drive between two buildings, by any of their doors.</summary>
    public bool Meet(in Lot a, in Lot b) => components.Meet(a.Doors, b.Doors);

    /// <summary>Whether a service works: it needs a road, power and water.</summary>
    public bool Open(in Lot service) => service.AccessCell >= 0 && buildings.HasUtilities(service.Id);

    /// <summary>Whether somebody is in a building that has not been given up.</summary>
    public bool Alive(int id) => !buildings.Abandoned(id) && buildings.Occupants(id) > 0;
}
