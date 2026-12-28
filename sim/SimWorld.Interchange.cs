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
    /// runs east–west if it lies <paramref name="across"/>. A trumpet widens away from the side its street comes from. Where an
    /// elevated road crosses, a trumpet lies along the road that runs on, and a cloverleaf along the one on the ground, or along the
    /// other if across.
    /// </summary>
    public Interchange InterchangeFor(Int2 centre, InterchangeKind kind, bool across = false)
    {
        if (kind is InterchangeKind.Trumpet or InterchangeKind.Cloverleaf && PassesOver(centre) is { } way)
        {
            var deck = kind == InterchangeKind.Trumpet ? !RunsOn(Grid.Index(centre)) : across;
            var up = new Interchange(centre, kind, Across: deck == way.IsHorizontal(), Aloft: deck ? Aloft.Long : Aloft.Short);
            return kind == InterchangeKind.Trumpet && !Leads(up, 1) ? up with { Turned = true } : up;
        }
        var it = new Interchange(centre, kind, Across: across);
        return kind == InterchangeKind.Trumpet && !Roads.IsRoad(it.OnBelow(1)) ? it with { Turned = true } : it;
    }

    /// <summary>The way an elevated road runs that passes over a street straight across, neither of them turning or meeting another there; else null.</summary>
    private Dir4? PassesOver(Int2 c)
    {
        if (!Roads.IsRoad(c) || !IsDeck(c) || InterchangeAt(c) is not null) return null;
        var i = Grid.Index(c);
        return Runs(RoadNetwork.Deck(i)) is { } over && Runs(i) is { } under && over != under ? over : null;

        Dir4? Runs(int node)
        {
            bool Next(int d) => Roads.IsRoad(Roads.Neighbor(node, d));
            bool level = Next(0) || Next(2), upright = Next(1) || Next(3);
            return level == upright ? null : level ? Dir4.E : Dir4.S;
        }
    }

    /// <summary>Whether a road goes on to both sides of a cell.</summary>
    private bool RunsOn(int node) => Roads.NeighborCount(node) >= 2;

    /// <summary>Whether the street of an interchange is there so many cells from the crossing, on its own level.</summary>
    private bool Leads(Interchange it, int k) => Grid.InBounds(it.OnBelow(k)) && Roads.Lanes[it.BelowNode(it.OnBelow(k))] > 0;

    /// <summary>Whether a cell belongs to the one of the two roads of an interchange that is on the ground, or to the elevated one.</summary>
    private static bool OnRoad(Interchange it, Int2 c, bool raised) =>
        it.IsAbove(c) && it.Aloft == Aloft.Long == raised && (!raised || it.Aloft != Aloft.None)
        || it.IsBelow(c) && it.Aloft == Aloft.Short == raised && it.Out(c) is var k && k >= it.Street.West && k <= it.Street.East;

    /// <summary>The junctions that could be made into an interchange of a kind, and where elevated roads cross others.</summary>
    public List<Int2> InterchangeSites(InterchangeKind kind, bool across = false)
    {
        var sites = new List<Int2>();
        for (var i = 0; i < Grid.CellCount; i++)
            if ((Roads.HasLights(i) || Roads.IsCovered(i) && PassesOver(Grid.FromIndex(i)) is not null) && CanPlaceInterchange(Grid.FromIndex(i), kind, across)) sites.Add(Grid.FromIndex(i));
        return sites;
    }

    /// <summary>The junction with lights, or the place below an elevated road, whose interchange would take up a cell, the nearest if there are several; or null.</summary>
    public Int2? JunctionNear(Int2 cell, InterchangeKind kind, bool across = false)
    {
        Int2? best = null;
        for (var i = 0; i < Grid.CellCount; i++)
            if (Grid.FromIndex(i) is var c && (Roads.HasLights(i) || Roads.IsCovered(i) && (PassesOver(c) is not null || c == cell && Roads.IsRoad(c))) && InterchangeAt(c) is null && (best is not { } b || c.ManhattanTo(cell) < b.ManhattanTo(cell)) && InterchangeFor(c, kind, across).Covers(cell)) best = c;
        return best;
    }

    public bool CanPlaceInterchange(Int2 centre, InterchangeKind kind, bool across = false) => WhyNoInterchange(centre, kind, across) == Obstacle.None;

    /// <summary>The streets inside it that go with the buildings: all but the two roads that cross, and inside the ring of a roundabout the street as well.</summary>
    private IEnumerable<int> StreetsUnder(Interchange it) =>
        it.Aloft != Aloft.None ? Box(it).Where(c => Grid.InBounds(c) && Roads.IsRoad(c) && !OnRoad(it, c, false)).Select(Grid.Index)
        : Box(it).Where(c => Grid.InBounds(c) && Roads.IsRoad(c) && !it.IsAbove(c) && (!it.IsBelow(c) || Math.Abs(it.Out(c)) <= it.Hollow)).Select(Grid.Index);

    /// <summary>What it costs, with the clearing of the buildings and the streets that lie there.</summary>
    public long QuoteInterchange(Int2 centre, InterchangeKind kind, bool across = false)
    {
        var it = InterchangeFor(centre, kind, across);
        var buildings = Box(it).Where(Grid.InBounds).Select(c => BuildingAt[Grid.Index(c)]).Where(id => id >= 0).Distinct().Count();
        return Specs.InterchangeCost(kind, it.Aloft) + Specs.BulldozeCost * (long)(buildings + StreetsUnder(it).Count()) + CarryingOn(it);
    }

    /// <summary>What it costs to carry the shorter of the two roads on to the outermost ramps, where one of them is elevated.</summary>
    private long CarryingOn(Interchange it) =>
        it.Aloft == Aloft.None ? 0
        : Enumerable.Range(it.Street.West, it.Street.East - it.Street.West + 1).Count(x => !Leads(it, x)) * (long)RoadCost(Roads.Lanes[it.BelowNode(it.Centre)]) * (it.Aloft == Aloft.Short ? DeckCostFactor : 1);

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
        var street = it.BelowNode(it.OnBelow(Leads(it, 1) ? 1 : -1));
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
        // the lights where the ramps meet it are new ones, though a junction with priority may have stood there
        foreach (var c in meetings)
            for (var axis = 0; axis < 2; axis++)
                if (it.BelowNode(c) is < Grid.CellCount and var i) Roads.SetArterial(i, axis, false);
        for (var x = it.Street.West; x <= it.Street.East; x++)
        {
            var c = it.OnBelow(x);
            var i = it.BelowNode(c);
            // the ring of a roundabout is laid with it, and nothing inside the ring
            if (Roads.Lanes[i] > 0 || it.Hollow > 0) continue;
            it = x < 0 ? it with { LaidWest = it.LaidWest + 1 } : it with { LaidEast = it.LaidEast + 1 };
            Roads.Set(i, lanes);
            if (!meetings.Contains(c)) Roads.SetOneWay(i, way);
        }
        Roads.AddInterchange(it);
        DropLoose();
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
        if (!Leads(it, west - 1)) Clear(west, west + it.LaidWest - 1);
        if (!Leads(it, east + 1)) Clear(east - it.LaidEast + 1, east);

        void Clear(int from, int to)
        {
            for (var x = from; x <= to; x++) Roads.Set(it.BelowNode(it.OnBelow(x)), 0);
        }
    }

    private static IEnumerable<Int2> Box(Interchange it)
    {
        Int2 lo = it.Low, hi = it.High;
        for (var y = lo.Y; y <= hi.Y; y++)
        for (var x = lo.X; x <= hi.X; x++)
            yield return new Int2(x, y);
    }

    /// <summary>Whether an interchange keeps a street, or an elevated road, from being laid on a cell: inside it only the two roads that are there may be widened.</summary>
    private bool KeptByInterchange(Int2 cell, bool raised = false) =>
        InterchangeAt(cell) is { } it && (raised || it.Aloft != Aloft.None ? !OnRoad(it, cell, raised) : !(it.IsAbove(cell) && Roads.IsRoad(cell)) && !(it.Hollow == 0 && it.IsBelow(cell) && it.Out(cell) >= it.Street.West && it.Out(cell) <= it.Street.East));

    /// <summary>Whether a cell belongs to an interchange with an elevated road, whose roads are neither turned nor stopped on.</summary>
    private bool InElevated(Int2 cell) => InterchangeAt(cell) is { Aloft: not Aloft.None };
}
