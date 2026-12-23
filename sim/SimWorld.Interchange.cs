namespace OpenCity.Sim;

/// <summary>Interchanges: what the player puts in place of the lights where a street crosses the highway.</summary>
public sealed partial class SimWorld
{
    /// <summary>The interchange that takes up a cell, or null.</summary>
    public Interchange? InterchangeAt(Int2 cell)
    {
        foreach (var i in Roads.Interchanges)
            if (i.Covers(cell)) return i;
        return null;
    }

    /// <summary>The interchange of a kind as it would lie at a crossing: a trumpet widens away from the side its street comes from.</summary>
    public Interchange InterchangeFor(Int2 centre, InterchangeKind kind) =>
        new(centre, kind, kind == InterchangeKind.Trumpet && !Roads.IsRoad(centre + Dirs.Offsets[(int)Dir4.E]));

    /// <summary>The junctions on the highway that could be made into an interchange of a kind.</summary>
    public List<Int2> InterchangeSites(InterchangeKind kind)
    {
        var sites = new List<Int2>();
        for (var i = 0; i < Grid.CellCount; i++)
            if (Roads.Highway[i] && CanPlaceInterchange(Grid.FromIndex(i), kind)) sites.Add(Grid.FromIndex(i));
        return sites;
    }

    /// <summary>The junction on the highway whose interchange would take up a cell, or null.</summary>
    public Int2? HighwayJunctionNear(Int2 cell, InterchangeKind kind)
    {
        Int2? best = null;
        for (var i = 0; i < Grid.CellCount; i++)
            if (Roads.Highway[i] && Roads.HasLights(i) && Grid.FromIndex(i) is var c && (best is not { } b || c.ManhattanTo(cell) < b.ManhattanTo(cell)) && InterchangeFor(c, kind).Covers(cell)) best = c;
        return best;
    }

    /// <summary>
    /// Whether a street meets the highway here, with nothing in the way that does not give way: other roads, water, public buildings,
    /// the edge of the map. A trumpet is for a street that ends at the highway.
    /// </summary>
    public bool CanPlaceInterchange(Int2 centre, InterchangeKind kind)
    {
        if (!HighwayAt(centre) || !Roads.HasLights(Grid.Index(centre))) return false;
        if (kind == InterchangeKind.Trumpet && Roads.IsRoad(centre + Dirs.Offsets[(int)Dir4.E]) && Roads.IsRoad(centre + Dirs.Offsets[(int)Dir4.W])) return false;
        var it = InterchangeFor(centre, kind);
        // the highway has to go on beyond the ramps
        if (!HighwayAt(new(centre.X, it.Low.Y - 1)) || !HighwayAt(new(centre.X, it.High.Y + 1))) return false;
        foreach (var c in Box(it))
        {
            if (!Grid.InBounds(c) || Roads.IsCovered(Grid.Index(c))) return false;
            if (c.X == centre.X || c.Y == centre.Y && Roads.IsRoad(c)) continue;
            if (!CanBuildOn(c)) return false;
        }
        // no ramp from a deck comes down on the street inside it
        if (Roads.Ramps.Any(r => it.Covers(r.Start) || it.Covers(r.End))) return false;
        foreach (var (c, _) in it.Ramps())
            for (var d = 0; d < 4; d++)
                if (c + Dirs.Offsets[d] is var beside && !it.Covers(beside) && Roads.IsRoad(beside)) return false;
        return true;
    }

    /// <summary>What it costs, with the clearing of the buildings that stand there.</summary>
    public long QuoteInterchange(Int2 centre, InterchangeKind kind) =>
        Specs.InterchangeCost(kind) + Specs.BulldozeCost * Box(InterchangeFor(centre, kind)).Where(Grid.InBounds).Select(c => BuildingAt[Grid.Index(c)]).Where(id => id >= 0).Distinct().Count();

    public bool PlaceInterchange(Int2 centre, InterchangeKind kind)
    {
        if (!CanPlaceInterchange(centre, kind))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(QuoteInterchange(centre, kind)))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        var it = InterchangeFor(centre, kind);
        int east = Grid.Index(centre + Dirs.Offsets[0]), west = Grid.Index(centre + Dirs.Offsets[2]), street = Roads.Lanes[east] > 0 ? east : west;
        var (lanes, way) = (Roads.Lanes[street], Roads.OneWay[street]);
        foreach (var c in Box(it))
        {
            var i = Grid.Index(c);
            if (BuildingAt[i] >= 0) Demolish(BuildingAt[i]);
            _land.Clear(i);
        }
        // the street reaches the outermost ramps on both sides
        var meetings = it.Meetings().ToHashSet();
        for (var x = it.Street.West; x <= it.Street.East; x++)
        {
            var c = new Int2(x, centre.Y);
            var i = Grid.Index(c);
            if (Roads.Lanes[i] > 0) continue;
            it = x < centre.X ? it with { LaidWest = it.LaidWest + 1 } : it with { LaidEast = it.LaidEast + 1 };
            Roads.Set(i, lanes);
            if (!meetings.Contains(c)) Roads.SetOneWay(i, way);
        }
        Roads.AddInterchange(it);
        AfterRoadsChanged();
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>Takes an interchange away, and what was laid of the street to reach its ramps unless it leads on by now.</summary>
    private void TakeAway(Interchange it)
    {
        Roads.RemoveInterchange(Grid.Index(it.Centre));
        var (y, (west, east)) = (it.Centre.Y, it.Street);
        if (!Roads.IsRoad(new Int2(west - 1, y))) Clear(west, west + it.LaidWest - 1);
        if (!Roads.IsRoad(new Int2(east + 1, y))) Clear(east - it.LaidEast + 1, east);

        void Clear(int from, int to)
        {
            for (var x = from; x <= to; x++) Roads.Set(Grid.Index(x, y), 0);
        }
    }

    private static IEnumerable<Int2> Box(Interchange it)
    {
        Int2 lo = it.Low, hi = it.High;
        for (var y = lo.Y; y <= hi.Y; y++)
        for (var x = lo.X; x <= hi.X; x++)
            yield return new Int2(x, y);
    }

    /// <summary>Whether an interchange keeps a street from being laid on a cell: inside it only the street that is there may be widened, and none may touch its ramps.</summary>
    private bool KeptByInterchange(Int2 cell)
    {
        if (InterchangeAt(cell) is { } it) return cell.Y != it.Centre.Y || cell.X < it.Street.West || cell.X > it.Street.East;
        for (var d = 0; d < 4; d++)
            if (cell + Dirs.Offsets[d] is var beside && HighwayAt(beside) && Roads.OneWay[Grid.Index(beside)] >= 0) return true;
        return false;
    }
}
