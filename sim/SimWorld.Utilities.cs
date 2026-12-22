namespace OpenCity.Sim;

/// <summary>What the city tells the power, water and sewer grid, and what it asks of it.</summary>
public sealed partial class SimWorld
{
    private readonly PowerGrid _grid = new();
    private readonly List<UtilityState?> _utilityStates = [];

    public int PowerSpare => _grid.PowerSpare;
    public int WaterSpare => _grid.WaterSpare;
    public bool PowerReaches(int roadCell) => _grid.PowerReaches(roadCell);
    public bool WaterReaches(int roadCell) => _grid.WaterReaches(roadCell);
    public bool SewerReaches(int roadCell) => _grid.SewerReaches(roadCell);
    public int SewerSpare => _grid.SewerSpare;

    internal void RecomputeUtilities()
    {
        _utilityStates.Clear();
        foreach (var b in Buildings) _utilityStates.Add(b?.UtilityState);
        _grid.Recompute(Roads, View, _utilityStates, BuildingAt);
    }
}
