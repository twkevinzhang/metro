namespace OpenCity.Sim;

/// <summary>Which road a lot opens onto, and which roads hang together.</summary>
public sealed partial class SimWorld
{
    private readonly RoadComponents _components;

    public int ComponentOf(int roadCell) => _components.Of(roadCell);

    /// <summary>Gives a building the doors that the streets around it allow. Those it has stay the same ones when nothing has changed.</summary>
    internal void OpenDoors(Building b)
    {
        var doors = DoorsAt(b.Cell, b.Kind, b.AccessCell);
        if (!doors.AsSpan().SequenceEqual(b.Doors)) b.Doors = doors;
    }

    /// <summary>
    /// The doors a building of this kind has here: one on each side with a street, where there are several cells of it the best for cars
    /// and nearest to the middle. The main one, which is first, is on the side of <see cref="AccessFor(Int2, BuildingKind, int)"/>.
    /// </summary>
    /// <param name="had">The road cell at the main door it has now, which a car park and a coach terminal keep as long as it serves.</param>
    public Doorway[] DoorsAt(Int2 cell, BuildingKind kind, int had = -1)
    {
        var size = Specs.Size(kind);
        bool park = Specs.IsCarPark(kind), terminal = kind == BuildingKind.CoachTerminal;
        var main = terminal ? TerminalDoor(cell, had) : park ? CarParkDoor(cell, had) : -1;
        if ((park || terminal) && main < 0) return [];
        Span<(Doorway Door, int Score)> best = stackalloc (Doorway, int)[4];
        var n = 0;
        foreach (var road in RoadsAround(cell, size))
        {
            var side = Doors.SideOf(cell, size, road);
            var c = Grid.FromIndex(road);
            // told from the streets alone, so that a saved city has the same ones
            var onFoot = Roads.Walkway[road];
            var cars = road == main || !onFoot && (terminal ? WhyNoBusStop(c) : WhyNoCarsIn(road)) == Obstacle.None;
            if (park && !cars) continue;
            // how far from the middle of that side, in halves of a cell
            var off = Math.Abs(((side & 1) == 0 ? 2 * (c.Y - cell.Y) : 2 * (c.X - cell.X)) - size + 1);
            var score = road == main ? -1 : onFoot ? 300 + off : (cars ? RunsPast(cell, size, road) ? 0 : 1 : 2) * 100 + off;
            var at = 0;
            while (at < n && best[at].Door.Side != side) at++;
            if (at == n) n++;
            else if (best[at].Score <= score) continue;
            best[at] = (new(road, side, cars, onFoot), score);
        }
        var doors = new Doorway[n];
        for (var i = 0; i < n; i++) doors[i] = best[i].Door;
        for (var i = 1; i < n; i++)
            if (doors[i].Cell == main) (doors[0], doors[i]) = (doors[i], doors[0]);
        // the tracks leave the map behind a freight station
        if (kind == BuildingKind.FreightStation && Array.FindIndex(doors, d => !d.OnFoot && FacesInward(cell, size, d.Cell)) is > 0 and var front) (doors[0], doors[front]) = (doors[front], doors[0]);
        return doors;
    }

    /// <summary>Whether a street beside a lot at the edge of the map is on the side away from that edge.</summary>
    private static bool FacesInward(Int2 cell, int size, int road)
    {
        var c = Grid.FromIndex(road);
        return cell.X == 0 && c.X == size || cell.Y == 0 && c.Y == size
            || cell.X + size == Grid.Size && c.X == cell.X - 1 || cell.Y + size == Grid.Size && c.Y == cell.Y - 1;
    }

    /// <summary>Whether a street runs straight past a lot here, rather than to end or bend.</summary>
    private bool RunsPast(Int2 cell, int size, int road)
    {
        if (Roads.IsBend(road, out _, out _)) return false;
        var c = Grid.FromIndex(road);
        var beside = c.X < cell.X || c.X >= cell.X + size;
        return beside ? Roads.IsRoad(c + new Int2(0, 1)) || Roads.IsRoad(c + new Int2(0, -1)) : Roads.IsRoad(c + new Int2(1, 0)) || Roads.IsRoad(c + new Int2(-1, 0));
    }

    /// <summary>Whether a coach terminal can have its stop on this road cell.</summary>
    private bool TakesStop(int road) => !IsGate(road) && (Buses.Stops.ContainsKey(road) || WhyNoBusStop(Grid.FromIndex(road)) == Obstacle.None);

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
            if (door < 0 && TakesStop(road)) door = road;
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
            if (RunsPast(cell, size, road))
            {
                if (door < 0) door = road;
            }
            else if (end < 0) end = road;
        }
        return door >= 0 ? door : end;
    }

    /// <summary>What keeps cars from turning in at a car park from this road cell and coming out there again.</summary>
    private Obstacle WhyNoCarsIn(int road) => WhyNoBusStop(Grid.FromIndex(road)) switch
    {
        Obstacle.None => Roads.NeighborCount(road) switch { 0 => Obstacle.DoorAtStub, 1 when !BothWays(road) => Obstacle.DoorAtOneWayEnd, _ => Obstacle.None },
        Obstacle.Junction => Obstacle.DoorAtJunction,
        Obstacle.Roundabout => Obstacle.DoorAtRoundabout,
        Obstacle.Edge => Obstacle.DoorAtEdge,
        Obstacle.Walkway => Obstacle.DoorAtWalkway,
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

    /// <summary>The road cells along the sides of a square lot that it could open onto, those that cars drive on first.</summary>
    private IEnumerable<int> RoadsAround(Int2 cell, int size)
    {
        if (Roads.WalkwayCells == 0) return AllAround(cell, size);
        var all = AllAround(cell, size).ToList();
        return all.Where(r => !Roads.Walkway[r]).Concat(all.Where(r => Roads.Walkway[r]));
    }

    private IEnumerable<int> AllAround(Int2 cell, int size)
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

    /// <summary>The streets that a building on this one cell would open onto.</summary>
    private Doorway[] StreetsBeside(int cell)
    {
        var doors = new List<Doorway>(4);
        for (var d = 0; d < 4; d++)
            if (Grid.Neighbor(cell, d) is >= 0 and var n && Roads.Lanes[n] > 0 && OpensOnto(n)) doors.Add(new(n, (d + 2) & 3, !Roads.Walkway[n], Roads.Walkway[n]));
        return [.. doors];
    }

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
