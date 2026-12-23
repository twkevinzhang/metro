namespace OpenCity.Sim;

/// <summary>Interchanges: what the player puts in place of the lights where two roads cross.</summary>
public sealed partial class SimWorld
{
    /// <summary>The interchange that takes up a cell, or null.</summary>
    public Interchange? InterchangeAt(Int2 cell)
    {
        foreach (var i in Roads.Interchanges)
            if (i.Covers(cell)) return i;
        return null;
    }

    /// <summary>
    /// The interchange of a kind as it would lie at a crossing, the road that runs north–south lifted over the other, or the one that
    /// runs east–west if it lies <paramref name="across"/>. A trumpet widens away from the side its street comes from.
    /// </summary>
    public Interchange InterchangeFor(Int2 centre, InterchangeKind kind, bool across = false)
    {
        var it = new Interchange(centre, kind, Across: across);
        return kind == InterchangeKind.Trumpet && !Roads.IsRoad(it.OnBelow(1)) ? it with { Turned = true } : it;
    }

    /// <summary>The junctions that could be made into an interchange of a kind.</summary>
    public List<Int2> InterchangeSites(InterchangeKind kind, bool across = false)
    {
        var sites = new List<Int2>();
        for (var i = 0; i < Grid.CellCount; i++)
            if (Roads.HasLights(i) && CanPlaceInterchange(Grid.FromIndex(i), kind, across)) sites.Add(Grid.FromIndex(i));
        return sites;
    }

    /// <summary>The junction with lights whose interchange would take up a cell, the nearest if there are several; or null.</summary>
    public Int2? JunctionNear(Int2 cell, InterchangeKind kind, bool across = false)
    {
        Int2? best = null;
        for (var i = 0; i < Grid.CellCount; i++)
            if (Roads.HasLights(i) && Grid.FromIndex(i) is var c && InterchangeAt(c) is null && (best is not { } b || c.ManhattanTo(cell) < b.ManhattanTo(cell)) && InterchangeFor(c, kind, across).Covers(cell)) best = c;
        return best;
    }

    public bool CanPlaceInterchange(Int2 centre, InterchangeKind kind, bool across = false) => WhyNoInterchange(centre, kind, across) == Obstacle.None;

    /// <summary>The streets inside it that go with the buildings: all but the two roads that cross, and inside the ring of a roundabout the street as well.</summary>
    private IEnumerable<int> StreetsUnder(Interchange it) =>
        Box(it).Where(c => Grid.InBounds(c) && Roads.IsRoad(c) && !it.IsAbove(c) && (!it.IsBelow(c) || Math.Abs(it.Out(c)) <= it.Hollow)).Select(Grid.Index);

    /// <summary>What it costs, with the clearing of the buildings and the streets that lie there.</summary>
    public long QuoteInterchange(Int2 centre, InterchangeKind kind, bool across = false)
    {
        var it = InterchangeFor(centre, kind, across);
        var buildings = Box(it).Where(Grid.InBounds).Select(c => BuildingAt[Grid.Index(c)]).Where(id => id >= 0).Distinct().Count();
        return Specs.InterchangeCost(kind) + Specs.BulldozeCost * (long)(buildings + StreetsUnder(it).Count());
    }

    public bool PlaceInterchange(Int2 centre, InterchangeKind kind, bool across = false)
    {
        if (!CanPlaceInterchange(centre, kind, across))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(QuoteInterchange(centre, kind, across)))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        var it = InterchangeFor(centre, kind, across);
        var street = Grid.Index(Roads.IsRoad(it.OnBelow(1)) ? it.OnBelow(1) : it.OnBelow(-1));
        var (lanes, way) = (Roads.Lanes[street], Roads.OneWay[street]);
        foreach (var i in StreetsUnder(it).ToList())
        {
            if (Buses.Stops.ContainsKey(i)) Transit.Buses.RemoveStop(i, Clock.PhysicsSeconds);
            Roads.Set(i, 0);
        }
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
            var c = it.OnBelow(x);
            var i = Grid.Index(c);
            // the ring of a roundabout is laid with it, and nothing inside the ring
            if (Roads.Lanes[i] > 0 || it.Hollow > 0) continue;
            it = x < 0 ? it with { LaidWest = it.LaidWest + 1 } : it with { LaidEast = it.LaidEast + 1 };
            Roads.Set(i, lanes);
            if (!meetings.Contains(c)) Roads.SetOneWay(i, way);
        }
        Roads.AddInterchange(it);
        DropLooseRamps();
        CityVersion++;
        AfterRoadsChanged();
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>Takes an interchange away, and what was laid of the street to reach its ramps unless it leads on by now.</summary>
    private void TakeAway(Interchange it)
    {
        var (west, east) = it.Street;
        if (it.Hollow > 0)
        {
            // the street was cut for the ring: it crosses again, as wide as it comes in
            var from = Roads.IsRoad(it.OnBelow(east + 1)) ? it.OnBelow(east + 1) : it.OnBelow(west - 1);
            var (lanes, way) = (Roads.Lanes[Grid.Index(from)], Roads.OneWay[Grid.Index(from)]);
            Roads.RemoveInterchange(Grid.Index(it.Centre));
            if (lanes == 0) return;
            for (var x = Roads.IsRoad(it.OnBelow(west - 1)) ? west : 1; x <= (Roads.IsRoad(it.OnBelow(east + 1)) ? east : -1); x++)
                if (x != 0 && Grid.Index(it.OnBelow(x)) is var i)
                {
                    Roads.Set(i, lanes);
                    Roads.SetOneWay(i, way);
                }
            return;
        }
        Roads.RemoveInterchange(Grid.Index(it.Centre));
        if (!Roads.IsRoad(it.OnBelow(west - 1))) Clear(west, west + it.LaidWest - 1);
        if (!Roads.IsRoad(it.OnBelow(east + 1))) Clear(east - it.LaidEast + 1, east);

        void Clear(int from, int to)
        {
            for (var x = from; x <= to; x++) Roads.Set(Grid.Index(it.OnBelow(x)), 0);
        }
    }

    private static IEnumerable<Int2> Box(Interchange it)
    {
        Int2 lo = it.Low, hi = it.High;
        for (var y = lo.Y; y <= hi.Y; y++)
        for (var x = lo.X; x <= hi.X; x++)
            yield return new Int2(x, y);
    }

    /// <summary>Whether an interchange keeps a street from being laid on a cell: inside it only the two roads that are there may be widened.</summary>
    private bool KeptByInterchange(Int2 cell) =>
        InterchangeAt(cell) is { } it && !(it.IsAbove(cell) && Roads.IsRoad(cell)) && !(it.Hollow == 0 && it.IsBelow(cell) && it.Out(cell) >= it.Street.West && it.Out(cell) <= it.Street.East);
}
