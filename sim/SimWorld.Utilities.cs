namespace OpenCity.Sim;

/// <summary>Power, water and sewers: they follow the roads from each plant, and what lies nearest is served first.</summary>
public sealed partial class SimWorld
{
    private readonly bool[] _powerReach = new bool[Grid.CellCount];
    private readonly bool[] _waterReach = new bool[Grid.CellCount];
    private readonly bool[] _sewerReach = new bool[Grid.CellCount];
    private int _powerSpare, _waterSpare, _sewerSpare;

    public int PowerSpare => _powerSpare;
    public int WaterSpare => _waterSpare;
    public bool PowerReaches(int roadCell) => _powerReach[roadCell];
    public bool WaterReaches(int roadCell) => _waterReach[roadCell];
    public bool SewerReaches(int roadCell) => _sewerReach[roadCell];
    public int SewerSpare => _sewerSpare;

    internal void RecomputeUtilities()
    {
        Array.Clear(_powerReach);
        Array.Clear(_waterReach);
        Array.Clear(_sewerReach);
        foreach (var b in Buildings)
        {
            if (b is null) continue;
            b.Powered = b.Kind == BuildingKind.PowerPlant;
            b.Watered = b.Kind == BuildingKind.WaterPump;
            b.Sewered = b.Kind == BuildingKind.SewagePlant;
        }
        _powerSpare = Supply(BuildingKind.PowerPlant, _powerReach, static b => b.Powered = true);
        _waterSpare = Supply(BuildingKind.WaterPump, _waterReach, static b => b.Watered = true);
        _sewerSpare = Supply(BuildingKind.SewagePlant, _sewerReach, static b => b.Sewered = true);
    }

    /// <summary>BFS along roads from each plant; nearer buildings get served first until capacity runs out.</summary>
    private int Supply(BuildingKind kind, bool[] reach, Action<Building> mark)
    {
        var capacity = 0;
        var queue = new Queue<int>();
        foreach (var b in Buildings)
        {
            if (b is null || b.Kind != kind) continue;
            capacity += Specs.UtilityCapacity;
            for (var dy = -1; dy <= b.Size; dy++)
            for (var dx = -1; dx <= b.Size; dx++)
            {
                var c = new Int2(b.Cell.X + dx, b.Cell.Y + dy);
                if (!Roads.IsRoad(c)) continue;
                var i = Grid.Index(c);
                if (reach[i]) continue;
                reach[i] = true;
                queue.Enqueue(i);
            }
        }
        if (capacity == 0) return 0;
        var served = new HashSet<int>();
        while (queue.Count > 0)
        {
            var u = queue.Dequeue();
            for (var d = 0; d < 4; d++)
            {
                var n = Grid.Neighbor(u, d);
                if (n < 0) continue;
                if (Roads.Lanes[n] > 0)
                {
                    if (!reach[n]) { reach[n] = true; queue.Enqueue(n); }
                    continue;
                }
                var id = BuildingAt[n];
                if (id < 0 || !served.Add(id)) continue;
                var b = Buildings[id]!;
                var load = b.UtilityLoad;
                if (load == 0 || load > capacity) continue;
                capacity -= load;
                mark(b);
            }
        }
        return capacity;
    }
}
