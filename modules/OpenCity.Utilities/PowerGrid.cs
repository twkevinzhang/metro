namespace OpenCity.Sim;

/// <summary>Power, water and sewers: they follow the roads from each plant, over ramps and decks as well, and what lies nearest is served first.</summary>
public sealed class PowerGrid
{
    private readonly bool[] _powerReach = new bool[RoadNetwork.NodeCount];
    private readonly bool[] _waterReach = new bool[RoadNetwork.NodeCount];
    private readonly bool[] _sewerReach = new bool[RoadNetwork.NodeCount];

    /// <summary>What the plants could still supply. Below zero when more was connected than there was.</summary>
    public int PowerSpare { get; private set; }
    public int WaterSpare { get; private set; }
    public int SewerSpare { get; private set; }
    public bool PowerReaches(int roadCell) => _powerReach[roadCell];
    public bool WaterReaches(int roadCell) => _waterReach[roadCell];
    public bool SewerReaches(int roadCell) => _sewerReach[roadCell];

    /// <summary>Works out afresh who is supplied.</summary>
    /// <param name="states">What each building is supplied with, by its number; null where there is no building. The answers go in here.</param>
    /// <param name="buildingAt">Number of the building on each cell, or -1.</param>
    public void Recompute(RoadNetwork roads, IBuildings buildings, IReadOnlyList<UtilityState?> states, int[] buildingAt)
    {
        Array.Clear(_powerReach);
        Array.Clear(_waterReach);
        Array.Clear(_sewerReach);
        for (var id = 0; id < states.Count; id++)
        {
            if (states[id] is not { } s) continue;
            var kind = buildings.Lot(id).Kind;
            s.Powered = kind == BuildingKind.PowerPlant;
            s.Watered = kind is BuildingKind.WaterPump or BuildingKind.ServicePoint; // which takes none
            s.Sewered = kind == BuildingKind.SewagePlant;
        }
        PowerSpare = Supply(BuildingKind.PowerPlant, _powerReach, static s => s.Powered = true);
        WaterSpare = Supply(BuildingKind.WaterPump, _waterReach, static s => s.Watered = true);
        SewerSpare = Supply(BuildingKind.SewagePlant, _sewerReach, static s => s.Sewered = true);

        // BFS along roads from each plant; nearer buildings get served first until capacity runs out
        int Supply(BuildingKind kind, bool[] reach, Action<UtilityState> mark)
        {
            var capacity = 0;
            var queue = new Queue<int>();
            for (var id = 0; id < states.Count; id++)
            {
                if (states[id] is null || buildings.Lot(id) is var lot && lot.Kind != kind) continue;
                // power and water have been handed out by now
                if (UtilitySpecs.StopsWithout(kind) && states[id] is not { Powered: true, Watered: true }) continue;
                capacity += UtilitySpecs.PlantCapacity;
                for (var dy = -1; dy <= lot.Size; dy++)
                for (var dx = -1; dx <= lot.Size; dx++)
                {
                    var c = new Int2(lot.Cell.X + dx, lot.Cell.Y + dy);
                    if (!roads.IsRoad(c)) continue;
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
                    var n = roads.Neighbor(u, d);
                    // beside a ramp no road joins, but who lives there is served
                    if (n < 0 && !RoadNetwork.IsDeck(u) && Grid.Neighbor(u, d) is >= 0 and var lotAt && roads.Lanes[lotAt] == 0) n = lotAt;
                    if (n < 0) continue;
                    if (roads.Lanes[n] > 0)
                    {
                        if (!reach[n]) { reach[n] = true; queue.Enqueue(n); }
                        continue;
                    }
                    // nothing opens onto a deck
                    if (RoadNetwork.IsDeck(n)) continue;
                    var id = buildingAt[n];
                    if (id < 0 || !served.Add(id)) continue;
                    var lot = buildings.Lot(id);
                    if (lot.Kind != BuildingKind.Zoned)
                    {
                        mark(states[id]!);
                        continue;
                    }
                    var load = UtilitySpecs.Load(lot.Kind, lot.Zone, lot.Industry, buildings.Level(id), buildings.Abandoned(id));
                    if (load == 0 || load > capacity) continue;
                    capacity -= load;
                    mark(states[id]!);
                }
            }
            // a park may lie away from every road: it hangs on the one nearest to it
            for (var id = 0; id < states.Count; id++)
                if (states[id] is { } s && !served.Contains(id) && buildings.Lot(id) is var lot && UtilitySpecs.StopsWithout(lot.Kind) && NearestRoadIn(reach, lot)) mark(s);
            return capacity;
        }

        bool NearestRoadIn(bool[] reach, in Lot lot)
        {
            for (var far = 1; far < Grid.Size; far++)
            {
                var any = false;
                for (var y = -far; y < lot.Size + far; y++)
                for (var x = -far; x < lot.Size + far; x += y == -far || y == lot.Size + far - 1 ? 1 : lot.Size + 2 * far - 1)
                {
                    var c = new Int2(lot.Cell.X + x, lot.Cell.Y + y);
                    if (!roads.IsRoad(c)) continue;
                    if (reach[Grid.Index(c)]) return true;
                    any = true;
                }
                if (any) return false;
            }
            return false;
        }
    }

    /// <summary>Whether a new building with these doors would get power and water, be it by different ones; it can do without a sewer.</summary>
    public bool CanServe(Doorway[] doors, int load) =>
        Array.Exists(doors, d => _powerReach[d.Cell]) && Array.Exists(doors, d => _waterReach[d.Cell]) && PowerSpare >= load && WaterSpare >= load;

    /// <summary>Supplies a new building. Power and water it gets in any case: whoever builds asks <see cref="CanServe"/> first.</summary>
    /// <param name="doors">Where it opens onto a road.</param>
    public void Connect(UtilityState building, Doorway[] doors, int load)
    {
        PowerSpare -= load;
        WaterSpare -= load;
        building.Powered = building.Watered = true;
        if (Array.Exists(doors, d => _sewerReach[d.Cell]) && SewerSpare >= load)
        {
            SewerSpare -= load;
            building.Sewered = true;
        }
    }

    /// <summary>Sets aside what a building takes more of from now on.</summary>
    public void Reserve(int extra)
    {
        PowerSpare -= extra;
        WaterSpare -= extra;
        SewerSpare -= extra;
    }

    /// <summary>Which supplies keep a building from taking this much more.</summary>
    public UpgradeNeed Lacks(UtilityState building, int extra)
    {
        var need = UpgradeNeed.None;
        if (!building.Powered || PowerSpare < extra) need |= UpgradeNeed.Power;
        if (!building.Watered || WaterSpare < extra) need |= UpgradeNeed.Water;
        if (!building.Sewered || SewerSpare < extra) need |= UpgradeNeed.Sewage;
        return need;
    }
}
