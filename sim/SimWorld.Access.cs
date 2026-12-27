namespace OpenCity.Sim;

/// <summary>Which road a lot opens onto, and which roads hang together.</summary>
public sealed partial class SimWorld
{
    private readonly RoadComponents _components;

    public int ComponentOf(int roadCell) => _components.Of(roadCell);

    internal int FindAccess(Building b) =>
        b.Kind == BuildingKind.CoachTerminal ? TerminalDoor(b.Cell, b.AccessCell)
        : Specs.IsCarPark(b.Kind) ? CarParkDoor(b.Cell, b.AccessCell)
        : AccessFor(b.Cell, b.Size);

    /// <summary>The road cell a building of this kind would open onto here, or -1.</summary>
    /// <param name="moving">The building it is, if it stands somewhere already.</param>
    public int AccessFor(Int2 cell, BuildingKind kind, int moving = -1) =>
        kind == BuildingKind.CoachTerminal ? TerminalDoor(cell, moving >= 0 ? Buildings[moving]!.AccessCell : -1)
        : Specs.IsCarPark(kind) ? CarParkDoor(cell, moving >= 0 ? Buildings[moving]!.AccessCell : -1)
        : AccessFor(cell, Specs.Size(kind));

    /// <summary>The road cell a square lot would open onto, or -1.</summary>
    public int AccessFor(Int2 cell, int size)
    {
        foreach (var road in RoadsAround(cell, size)) return road;
        return -1;
    }

    /// <summary>
    /// The road cell beside a coach terminal that has its bus stop: the one that has it now as long as there is road, else the first
    /// with a stop on it or room for one. -1 when there is none.
    /// </summary>
    private int TerminalDoor(Int2 cell, int had)
    {
        var door = -1;
        foreach (var road in RoadsAround(cell, Specs.Size(BuildingKind.CoachTerminal)))
        {
            if (IsGate(road)) continue;
            if (road == had) return road;
            if (door < 0 && (Buses.Stops.ContainsKey(road) || WhyNoBusStop(Grid.FromIndex(road)) == Obstacle.None)) door = road;
        }
        return door;
    }

    /// <summary>
    /// The road cell beside a car park where cars turn in: the one they do now as long as they can, else the first where a street runs
    /// straight past, else the first where one bends or ends. -1 when there is none.
    /// </summary>
    private int CarParkDoor(Int2 cell, int had)
    {
        var size = Specs.Size(BuildingKind.CarPark);
        var (door, end) = (-1, -1);
        foreach (var road in RoadsAround(cell, size))
        {
            if (WhyNoCarsIn(road) != Obstacle.None) continue;
            if (road == had) return road;
            if (!Roads.IsBend(road, out _, out _) && RunsPast(road))
            {
                if (door < 0) door = road;
            }
            else if (end < 0) end = road;
        }
        return door >= 0 ? door : end;

        bool RunsPast(int road)
        {
            var c = Grid.FromIndex(road);
            var beside = c.X < cell.X || c.X >= cell.X + size;
            return beside ? Roads.IsRoad(c + new Int2(0, 1)) || Roads.IsRoad(c + new Int2(0, -1)) : Roads.IsRoad(c + new Int2(1, 0)) || Roads.IsRoad(c + new Int2(-1, 0));
        }
    }

    /// <summary>What keeps cars from turning in at a car park from this road cell and coming out there again.</summary>
    private Obstacle WhyNoCarsIn(int road) => WhyNoBusStop(Grid.FromIndex(road)) switch
    {
        Obstacle.None => Roads.NeighborCount(road) switch { 0 => Obstacle.DoorAtStub, 1 when !BothWays(road) => Obstacle.DoorAtOneWayEnd, _ => Obstacle.None },
        Obstacle.Junction => Obstacle.DoorAtJunction,
        Obstacle.Roundabout => Obstacle.DoorAtRoundabout,
        Obstacle.Edge => Obstacle.DoorAtEdge,
        _ => Obstacle.DoorAtRamp,
    };

    /// <summary>Whether one can drive to the end of a street and back.</summary>
    private bool BothWays(int road)
    {
        for (var d = 0; d < 4; d++)
            if (Roads.LinkExists(RoadNetwork.LinkId(road, d)) && Roads.LinkExists(RoadNetwork.LinkId(Grid.Neighbor(road, d), (d + 2) & 3))) return true;
        return false;
    }

    /// <summary>What keeps a car park from having a gate, for a lot that has a street.</summary>
    private Obstacle WhyNoCarParkDoor(Int2 cell, int moving)
    {
        if (AccessFor(cell, BuildingKind.CarPark, moving) >= 0) return Obstacle.None;
        foreach (var road in RoadsAround(cell, Specs.Size(BuildingKind.CarPark))) return WhyNoCarsIn(road);
        return Obstacle.NoStreet;
    }

    /// <summary>What keeps a coach terminal from having its stop at the door, for a lot that has a street.</summary>
    private Obstacle WhyNoTerminalDoor(Int2 cell, int moving)
    {
        if (AccessFor(cell, BuildingKind.CoachTerminal, moving) >= 0) return Obstacle.None;
        foreach (var road in RoadsAround(cell, Specs.Size(BuildingKind.CoachTerminal)))
            if (WhyNoBusStop(Grid.FromIndex(road)) is var why and not Obstacle.None) return why;
        return Obstacle.NoStreet;
    }

    /// <summary>The road cells along the sides of a square lot that it could open onto.</summary>
    private IEnumerable<int> RoadsAround(Int2 cell, int size)
    {
        for (var dy = -1; dy <= size; dy++)
        for (var dx = -1; dx <= size; dx++)
        {
            var inside = dx >= 0 && dy >= 0 && dx < size && dy < size;
            var corner = (dx == -1 || dx == size) && (dy == -1 || dy == size);
            if (inside || corner) continue;
            var c = new Int2(cell.X + dx, cell.Y + dy);
            if (Roads.IsRoad(c) && OpensOnto(Grid.Index(c))) yield return Grid.Index(c);
        }
    }

    /// <summary>Nobody pulls out on to the highway or the ring of a roundabout.</summary>
    private bool OpensOnto(int road) => !Roads.Highway[road] && !Roads.IsRing(road);

    private int AdjacentRoad(int cell)
    {
        for (var d = 0; d < 4; d++)
        {
            var n = Grid.Neighbor(cell, d);
            if (n >= 0 && Roads.Lanes[n] > 0 && OpensOnto(n)) return n;
        }
        return -1;
    }
}
