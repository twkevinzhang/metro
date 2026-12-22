namespace OpenCity.Sim;

/// <summary>What the modules get to see of the city's buildings. Nothing is copied: every answer is that of this very moment.</summary>
internal sealed class BuildingView(List<Building?> buildings) : IBuildings
{
    public int Count => buildings.Count;
    public bool Exists(int id) => id >= 0 && id < buildings.Count && buildings[id] is not null;
    public Lot Lot(int id) => buildings[id]!.Lot;
    public byte Level(int id) => buildings[id]!.Level;
    public int Occupants(int id) => buildings[id]!.Occupants;
    public int Capacity(int id) => buildings[id]!.Capacity;
    public bool Abandoned(int id) => buildings[id]!.Abandoned;
    public bool HasUtilities(int id) => buildings[id]!.HasUtilities;
}
