namespace OpenCity.Sim;

/// <summary>The second highway: one straight line in from the edge of the map, and the only way out besides the first.</summary>
public sealed partial class SimWorld
{
    /// <summary>How long it is at least, in cells.</summary>
    public const int OwnHighwayLength = 20;
    public const long OwnHighwayUpkeep = 6_000;

    /// <summary>Where it leaves the map, or -1.</summary>
    public int OwnHighwayEnd { get => Traffic.OwnHighwayEnd; private set => Traffic.OwnHighwayEnd = value; }
    public bool HasOwnHighway => OwnHighwayEnd >= 0;

    /// <summary>The way in from a cell on the edge; none from the corners, where there are two.</summary>
    public static Dir4? WayIn(Int2 edge)
    {
        const int last = Grid.Size - 1;
        return (edge.X, edge.Y) switch
        {
            (0 or last, 0 or last) => null,
            (0, _) => Dir4.E,
            (last, _) => Dir4.W,
            (_, 0) => Dir4.S,
            (_, last) => Dir4.N,
            _ => null,
        };
    }

    /// <summary>What keeps a highway from running from a cell on the edge to another, money aside.</summary>
    public Obstacle WhyNoHighway(Int2 edge, Int2 end)
    {
        if (!Grid.InBounds(edge) || !Grid.InBounds(end)) return Obstacle.Edge;
        if (WayIn(edge) is not { } way) return Obstacle.FromEdge;
        Int2 on = Dirs.Offsets[(int)way], side = new(on.Y, on.X), other = new(-on.Y, -on.X);
        var length = (end.X - edge.X) * on.X + (end.Y - edge.Y) * on.Y;
        if (length < 0 || edge.X + on.X * length != end.X || edge.Y + on.Y * length != end.Y || OnEdge(end)) return Obstacle.FromEdge;
        bool Runs(Int2 c) => Roads.IsRoad(c) && Roads.IsRoad(c + on);
        foreach (var c in Rect(edge, end))
        {
            var i = Grid.Index(c);
            if (HighwayAt(c) || HighwayAt(c + side) || HighwayAt(c + other) || HighwayAt(c + on)) return Obstacle.Highway;
            if (InterchangeAt(c) is not null) return Obstacle.Interchange;
            if (Roads.RoundaboutAt(c) is not null) return Obstacle.Roundabout;
            if (Roads.RampAt(c) is not null || Roads.IsBeside(i)) return Obstacle.Ramp;
            if (Roads.IsCovered(i)) return Obstacle.Deck;
            if (BuildingOn(c) is { Kind: not BuildingKind.Zoned }) return Obstacle.Building;
            if (Roads.Walkway[i]) return Obstacle.Walkway;
            if (Buses.Stops.ContainsKey(i)) return Obstacle.BusStop;
            // streets cross it; one that runs along it would lose the houses their way out
            if (c != end && (Runs(c) || Runs(c + side) || Runs(c + other))) return Obstacle.AlongStreet;
        }
        return length + 1 < OwnHighwayLength ? Obstacle.TooShort : Obstacle.None;
    }

    public HashSet<int> DisplacedByHighway(Int2 edge, Int2 end) => ZonedOn(Rect(edge, end));

    /// <summary>The same for any length, and what is torn down for it on top.</summary>
    public long QuoteHighway(Int2 edge, Int2 end) => LastStageCost + DisplacedByHighway(edge, end).Count * (long)Specs.BulldozeCost;

    /// <summary>The streets that will cross it, with lights.</summary>
    public List<Int2> CrossedByHighway(Int2 edge, Int2 end) => [.. Rect(edge, end).Where(Roads.IsRoad)];

    /// <summary>Whether a street goes on where it ends.</summary>
    public bool HighwayLeadsOn(Int2 edge, Int2 end) =>
        WayIn(edge) is { } way && (Roads.IsRoad(end) || Enumerable.Range(0, 4).Any(d => d != (int)way.Opposite() && Roads.IsRoad(end + Dirs.Offsets[d])));

    public bool PlaceHighway(Int2 edge, Int2 end)
    {
        if (!MayChooseLast || WhyNoHighway(edge, end) != Obstacle.None)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(QuoteHighway(edge, end)))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        foreach (var c in Rect(edge, end))
        {
            var i = Grid.Index(c);
            if (BuildingAt[i] >= 0) Demolish(BuildingAt[i]);
            _land.Clear(i);
            // a street that crosses it may be one-way or have a bus lane: the highway is and has neither
            Roads.Set(i, 0);
            Roads.Set(i, HighwayLanes);
            Roads.Highway[i] = true;
        }
        OwnHighwayEnd = Grid.Index(edge);
        AfterRoadsChanged();
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>For tests: a street that leads outside, as if it were a highway.</summary>
    internal void OpenEdgeForTests(Int2 from, Int2 edge, byte lanes)
    {
        foreach (var c in Rect(from, edge)) Roads.Set(Grid.Index(c), lanes);
        OwnHighwayEnd = Grid.Index(edge);
        AfterRoadsChanged();
    }
}
