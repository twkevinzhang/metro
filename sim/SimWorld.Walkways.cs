namespace OpenCity.Sim;

/// <summary>What laying a walkway would do.</summary>
/// <param name="Cells">The cells that would become one.</param>
/// <param name="OnFoot">Buildings that cars would no longer get to by any door.</param>
/// <param name="Unserved">Those of them that no service point reaches.</param>
/// <param name="CutOff">Others that would still open onto a street, but one that leads nowhere for cars.</param>
public sealed record WalkwayPlan(IReadOnlyList<int> Cells, long Cost, Obstacle Why, IReadOnlyList<int> OnFoot, IReadOnlyList<int> Unserved, IReadOnlyList<int> CutOff);

/// <summary>Streets for people on foot, the footbridges over the others, and what may stand where no car gets to.</summary>
public sealed partial class SimWorld
{
    public const int FootbridgeCost = 3_000, FootbridgeUpkeep = 10;

    /// <summary>Whether a firm of this kind needs lorries at its own door.</summary>
    public static bool NeedsCars(IndustryKind kind) => kind is IndustryKind.Manufacturing or IndustryKind.Logistics or IndustryKind.Electronics;

    /// <summary>Whether a building of this kind has to open onto a street that cars drive on.</summary>
    public static bool NeedsCars(BuildingKind kind) =>
        Specs.IsCarPark(kind) || kind is BuildingKind.ConventionCenter or BuildingKind.NightMarket or BuildingKind.WholesaleMarket or BuildingKind.FreightStation or BuildingKind.Airport or BuildingKind.BusDepot or BuildingKind.CoachTerminal or BuildingKind.GarbageDump or BuildingKind.PoliceStation or BuildingKind.FireStation or BuildingKind.ServicePoint;

    /// <summary>What keeps a building of this kind from a lot by a street, for what drives there or does not.</summary>
    private Obstacle WhyNoDoors(Int2 cell, BuildingKind kind)
    {
        if (Roads.WalkwayCells == 0) return kind == BuildingKind.ServicePoint ? Obstacle.NoWalkway : Obstacle.None;
        if (NeedsCars(kind) && RoadsAround(cell, Specs.Size(kind)).All(r => Roads.Walkway[r])) return Obstacle.NeedsCars;
        return kind == BuildingKind.ServicePoint && !RoadsAround(cell, 1).Any(r => Roads.Walkway[r]) ? Obstacle.NoWalkway : Obstacle.None;
    }

    /// <summary>What keeps one cell from becoming a walkway.</summary>
    private Obstacle WhyNoWalkway(Int2 c)
    {
        if (!Grid.InBounds(c)) return Obstacle.Edge;
        var i = Grid.Index(c);
        if (Roads.Walkway[i]) return Obstacle.None;
        return Roads.Highway[i] ? Obstacle.Highway
            : OnEdge(c) || IsGate(i) ? Obstacle.Edge
            : KeptByInterchange(c) || InterchangeAt(c) is not null ? Obstacle.Interchange
            : Roads.RoundaboutAt(c) is not null ? Obstacle.Roundabout
            : Roads.RampAt(c) is not null || Roads.IsRamp(i) || Roads.IsBeside(i) || Roads.IsMerge(i) || Roads.Ramps.Any(r => r.From == i || r.To == i) ? Obstacle.Ramp
            : BuildingOn(c) is { Kind: not BuildingKind.Zoned } ? Obstacle.Building
            : Buses.Stops.ContainsKey(i) ? Obstacle.BusStop
            : Roads.BusLane[i] ? Obstacle.BusLane
            : Obstacle.None;
    }

    /// <summary>The buildings from which people walk to a place farther off than usual, because part of the way leads along walkways.</summary>
    /// <param name="doors">Where one gets into the place.</param>
    /// <param name="most">How far people usually walk there, in cells.</param>
    public IEnumerable<Building> ReachedByWalkway(IReadOnlyList<Footing> doors, int most)
    {
        if (!_onFootTo.HasWalkways) yield break;
        foreach (var b in Buildings)
            if (b is not null && b.Doors.Any(d => doors.Any(to => Grid.FromIndex(d.Cell).ManhattanTo(Grid.FromIndex(to.Cell)) > most && _onFootTo.Within(d.Foot, to, most))))
                yield return b;
    }

    /// <summary>What <see cref="PlaceWalkway"/> would do from cell to cell. Along a line it goes over open land too; over an area it only takes the streets that are there.</summary>
    public WalkwayPlan PlanWalkway(Int2 a, Int2 b)
    {
        var straight = a.X == b.X || a.Y == b.Y;
        var cells = Rect(a, b).Where(c => straight || Roads.IsRoad(c)).ToList();
        if (cells.Count == 0) return new([], 0, Obstacle.NoRoad, [], [], []);
        var why = !Grid.InBounds(a) || !Grid.InBounds(b) ? Obstacle.Edge : straight && CrossesRamp(a, b) ? Obstacle.Ramp : cells.Select(WhyNoWalkway).FirstOrDefault(o => o != Obstacle.None);
        var laid = cells.Select(Grid.Index).Where(i => !Roads.Walkway[i]).ToHashSet();
        long cost = 0;
        foreach (var i in laid) cost += RoadCost(i, 2) + (BuildingAt[i] >= 0 ? Specs.BulldozeCost : 0);
        if (why != Obstacle.None) return new([.. laid], cost, why, [], [], []);

        bool Walks(int cell) => Roads.Walkway[cell] || laid.Contains(cell);
        var onFoot = new List<int>();
        foreach (var id in laid.SelectMany(i => Enumerable.Range(0, 4).Select(d => Grid.Neighbor(i, d))).Where(n => n >= 0).Select(n => BuildingAt[n]).Where(id => id >= 0).Distinct().Order())
        {
            var b_ = Buildings[id]!;
            if (Lot(b_.Cell, b_.Size).Any(c => laid.Contains(Grid.Index(c))) || Doors.OnlyOnFoot(b_.Doors)) continue;
            // whatever stands by open land today opens onto the walkway tomorrow, but had no door before
            if (b_.Doors.Length == 0 || !RoadsAround(b_.Cell, b_.Size).All(Walks)) continue;
            if (b_.Kind == BuildingKind.Zoned ? !b_.Abandoned && NeedsCars(b_.Industry) : NeedsCars(b_.Kind)) return new([.. laid], cost, Obstacle.NeedsCars, [id], [], []);
            onFoot.Add(id);
        }
        var served = ServicePoints.Steps(_points.All.SelectMany(p => RoadsAround(Buildings[p]!.Cell, 1)).Where(Walks), Walks);
        var unserved = onFoot.Where(id => Buildings[id]!.Kind == BuildingKind.Zoned && !RoadsAround(Buildings[id]!.Cell, Buildings[id]!.Size).Any(served.ContainsKey)).ToList();
        return new([.. laid], cost, Obstacle.None, onFoot, unserved, CutOff(laid, onFoot));
    }

    /// <summary>The buildings that cars get to now and would not once these cells are closed to them.</summary>
    private List<int> CutOff(HashSet<int> laid, List<int> onFoot)
    {
        if (!laid.Any(i => Roads.IsRoad(i))) return [];
        bool[] now = Driven([]), then = Driven(laid);
        return [.. Buildings.Where(b => b is not null && Doors.ForCars(b.Doors) is { Length: > 0 } doors && doors.Any(d => now[d.Cell]) && !doors.Any(d => then[d.Cell]) && !onFoot.Contains(b.Id)).Select(b => b!.Id)];

        bool[] Driven(HashSet<int> closed)
        {
            var seen = new bool[RoadNetwork.NodeCount];
            var open = new Queue<int>();
            foreach (var gate in Gates)
                if (!seen[gate])
                {
                    seen[gate] = true;
                    open.Enqueue(gate);
                }
            while (open.TryDequeue(out var at))
                for (var d = 0; d < 4; d++)
                {
                    var link = RoadNetwork.LinkId(at, d);
                    if (!Roads.LinkExists(link) || Roads.LinkTo(link) is not (>= 0 and var to) || seen[to] || Roads.Walkway[to] || closed.Contains(to)) continue;
                    seen[to] = true;
                    open.Enqueue(to);
                }
            return seen;
        }
    }

    /// <summary>Lays a street for people on foot, or makes one of the streets that are there. Buildings stay where they are.</summary>
    public bool PlaceWalkway(Int2 a, Int2 b)
    {
        var plan = PlanWalkway(a, b);
        if (plan.Why != Obstacle.None || plan.Cells.Count == 0)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(plan.Cost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        foreach (var i in plan.Cells)
        {
            ClearFor(Grid.FromIndex(i));
            Roads.SetWalkway(i);
        }
        AfterRoadsChanged();
        Emit(SimEvent.Built);
        return true;
    }

    // ---- footbridges ----

    /// <summary>Why no footbridge can stand here; none where there is one already.</summary>
    public Obstacle WhyNoFootbridge(Int2 cell)
    {
        if (!Roads.IsRoad(cell)) return Obstacle.NoRoad;
        var i = Grid.Index(cell);
        if (Crossings.Bridge(i)) return Obstacle.None;
        if (Roads.IsCovered(i)) return Obstacle.Deck;
        if (Roads.Highway[i]) return _crossings.HasRoomForBridge(i) ? Obstacle.None : InterchangeAt(cell) is not null ? Obstacle.Interchange : Obstacle.NoWalkwayAcross;
        // everything that keeps a crosswalk away keeps a bridge away as well
        return Crossings.Midway(i) ? Obstacle.None : WhyNoCrosswalk(cell);
    }

    /// <summary>Puts up a footbridge across a street or the highway, or takes down the one that is there. A crosswalk below makes way.</summary>
    public bool ToggleFootbridge(Int2 cell)
    {
        if (WhyNoFootbridge(cell) != Obstacle.None)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        var i = Grid.Index(cell);
        if (Crossings.Bridge(i))
        {
            TakeFootbridge(i);
            return true;
        }
        if (!Budget.TrySpend(FootbridgeCost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        _crossings.PlaceBridge(i);
        CrosswalksChanged();
        Emit(SimEvent.Built);
        return true;
    }

    private void TakeFootbridge(int cell)
    {
        _crossings.TakeBridge(cell);
        CrosswalksChanged();
    }
}
