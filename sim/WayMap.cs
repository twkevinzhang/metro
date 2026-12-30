using System.Numerics;

namespace OpenCity.Sim;

/// <summary>A stretch of the ways to or from one building, in metres on the map, and how many of its people or lorries come along it that way.</summary>
/// <param name="Jam">How bad the traffic was there, 0 = free flow, 1 = standstill; 0 where nobody asked.</param>
public readonly record struct CommuteStretch(ShopMode Mode, Vector3 A, Vector3 B, int People, float Jam = 0);

/// <summary>
/// Lays the ways of many trips over each other: those who go along the same stretch the same way are counted together.
/// It changes nothing in the city. Buses have to be asked aside, so all of it belongs within <see cref="BusService.Aside"/>.
/// </summary>
internal sealed class WayMap
{
    private readonly record struct Key(ShopMode Mode, long A, long B);

    private readonly Dictionary<Key, CommuteStretch> _stretches = [];
    private readonly Dictionary<(int From, int To), int> _drivers = [];
    private readonly Dictionary<(Footing, Footing), int> _walks = [];
    private readonly Dictionary<(Footing, Footing), WalkPath?> _known = [];
    private readonly List<RideLeg> _legs = [];
    private readonly List<int> _cells = [];
    private SimWorld? _world;
    private Pathfinder _drives = null!;
    private Footpaths _paths = null!;
    private Func<int, float>? _jam;
    private int _crossings = -1;

    public IReadOnlyCollection<CommuteStretch> Stretches => _stretches.Values;

    public void Clear() => _stretches.Clear();

    /// <summary>Starts afresh.</summary>
    /// <param name="drives">The ways to drive. Whoever brings it sees to its epoch.</param>
    public void Begin(SimWorld w, Pathfinder drives)
    {
        if (_world != w)
        {
            _world = w;
            _paths = new Footpaths(w.Roads, w.Crossings, (cell, side) => StreetLife.OutFrom(w, cell, side));
            _crossings = -1;
        }
        if (_crossings != w.Crossings.Version) _known.Clear();
        _crossings = w.Crossings.Version;
        _drives = drives;
        _jam = null;
        _stretches.Clear();
        _drivers.Clear();
        _walks.Clear();
    }

    /// <summary>Trips from here on met this traffic. To be told before the speeds of <see cref="Begin"/>'s pathfinder change.</summary>
    /// <param name="jam">For a link, 0 = free flow, 1 = standstill.</param>
    public void Meet(Func<int, float> jam)
    {
        LayDrives();
        _jam = jam;
    }

    /// <summary>One more trip. Returns the way it goes, null when there is none.</summary>
    /// <param name="last">The way it went, null when that is not known.</param>
    public ShopMode? Add(SetsOut trip, ShopMode? last)
    {
        var w = _world!;
        var o = w.Weigh(trip, _drives, live: false, drove: last == ShopMode.Car || last is null && trip.RememberedDrive > 0, rode: last == ShopMode.ParkRide);
        if (WayOf(w, last, o) is not var (mode, plan)) return null;
        if (mode == ShopMode.Car)
        {
            Drive(o.From, o.To);
            if (o.HomeCar is { } kept) Walk(w, new(WalkEndKind.Door, o.Start.Cell), new(WalkEndKind.Door, o.From), trip.From, kept.Place);
            if (o.Space is { } space && space.Place != trip.To) Walk(w, new(WalkEndKind.Door, o.To), new(WalkEndKind.Door, o.End.Cell), space.Place, trip.To);
        }
        else if (mode == ShopMode.Walk) Walk(w, new(WalkEndKind.Door, o.Start.Cell), new(WalkEndKind.Door, o.End.Cell), trip.From, trip.To);
        else if (mode == ShopMode.ParkRide)
        {
            var at = o.RideLot!.Value;
            Drive(at.From, at.To);
            if (o.HomeCar is { } kept) Walk(w, new(WalkEndKind.Door, o.Start.Cell), new(WalkEndKind.Door, at.From), trip.From, kept.Place);
            Ride(w, at.To, o.End.Cell, plan, trip.Commute, at.Lot.Place, trip.To);
        }
        else Ride(w, o.Start.Cell, o.End.Cell, plan, trip.Commute, trip.From, trip.To);
        return mode;
    }

    private void Ride(SimWorld w, int start, int end, RidePlan plan, bool atRush, int from, int to)
    {
        w.Transit.Legs(start, end, plan, _legs, atRush);
        foreach (var leg in _legs)
            if (leg.Mode == ShopMode.Walk) Walk(w, leg.From, leg.To, from, to);
            else if (leg.Mode == ShopMode.Bus) RideBus(w, leg);
            else RideMetro(w, leg);
    }

    /// <summary>Somebody drives from one road cell to another.</summary>
    public void Drive(int from, int to) => _drivers[(from, to)] = _drivers.GetValueOrDefault((from, to)) + 1;

    /// <summary>To be called once every trip has been added.</summary>
    public void Finish()
    {
        LayDrives();
        foreach (var ((from, to), people) in _walks) Tread(_world!, from, to, people);
        _walks.Clear();
    }

    private void LayDrives()
    {
        foreach (var ((from, to), people) in _drivers)
        {
            _drives.Way(from, to, _cells);
            Along(_world!, ShopMode.Car, _cells, people);
        }
        _drivers.Clear();
    }

    /// <summary>The way somebody last came, or where that is gone or not known yet, the one they would take now; null when there is none.</summary>
    private static (ShopMode Mode, RidePlan Plan)? WayOf(SimWorld w, ShopMode? last, in Outlook o)
    {
        if (o.NoWayOut) return null;
        var rides = o.Rides;
        switch (last)
        {
            case ShopMode.Car when o.Drivable:
            case ShopMode.Walk when float.IsFinite(o.Walk):
                return (last.Value, default);
            case ShopMode.Bus when float.IsFinite(rides.Bus):
                return (ShopMode.Bus, rides.ByBus);
            case ShopMode.Metro when float.IsFinite(Math.Min(rides.Metro, rides.Both)):
                return (ShopMode.Metro, w.Prices.BusToMetro(rides) ? rides.ByBoth : rides.ByMetro);
            case ShopMode.ParkRide when o.RideLot is { } lot:
                return (ShopMode.ParkRide, lot.Trip.Ride);
        }
        return o.Trip.Mode == ShopMode.Car && !o.Drivable ? null : (o.Trip.Mode, o.Trip.Ride);
    }

    private void Add(Key key, Vector3 a, Vector3 b, int people, float jam = 0)
    {
        var had = _stretches.TryGetValue(key, out var s) ? s : default;
        _stretches[key] = new(key.Mode, a, b, had.People + people, Math.Max(had.Jam, jam));
    }

    private void Along(SimWorld w, ShopMode mode, List<int> cells, int people)
    {
        for (var i = 1; i < cells.Count; i++)
        {
            var (a, b) = (Math.Min(cells[i - 1], cells[i]), Math.Max(cells[i - 1], cells[i]));
            Add(new(mode, a, b), Middle(w, a), Middle(w, b), people, _jam is null ? 0 : _jam(LinkBetween(w, cells[i - 1], cells[i])));
        }
    }

    /// <summary>The road from one node to the next, the way it is driven.</summary>
    private static int LinkBetween(SimWorld w, int from, int to)
    {
        var d = 0;
        while (d < 3 && w.Roads.Neighbor(from, d) != to) d++;
        return RoadNetwork.LinkId(from, d);
    }

    internal static Vector3 Middle(SimWorld w, int node)
    {
        var c = Grid.FromIndex(node);
        return new((c.X + 0.5f) * Grid.CellMeters, w.Roads.HeightOf(node), (c.Y + 0.5f) * Grid.CellMeters);
    }

    private void RideBus(SimWorld w, RideLeg leg)
    {
        var route = w.Buses.Line(leg.Line)!.Route;
        for (var p = leg.Board; p != leg.Alight; p = (p + 1) % route.Length)
        {
            w.Transit.Buses.LegPath(route[p], route[(p + 1) % route.Length], _cells);
            Along(w, ShopMode.Bus, _cells, 1);
        }
    }

    private void RideMetro(SimWorld w, RideLeg leg)
    {
        var line = w.Metro.Line(leg.Line)!;
        for (var p = leg.Board; p != leg.Alight; p = (p + 1) % line.Route.Length)
        {
            // there and back is the same tunnel
            var hop = !line.Loop && p >= line.Stations.Count - 1 ? line.Route.Length - 1 - p : p;
            var track = line.Track[hop];
            var parts = Math.Max(1, (int)(track.Length / Grid.CellMeters));
            for (var i = 0; i < parts; i++)
            {
                var (a, b) = (track.At(i / (float)parts), track.At((i + 1) / (float)parts));
                Join(ShopMode.Metro, new(a.X, 0, a.Y), new(b.X, 0, b.Y), 1);
            }
        }
    }

    private void Walk(SimWorld w, WalkEnd from, WalkEnd to, int home, int firm)
    {
        var way = w.NearestDoors(End(w, from, home), End(w, to, firm));
        _walks[way] = _walks.GetValueOrDefault(way) + 1;
    }

    /// <summary>A place without a pavement at its door is taken for the middle of its cell.</summary>
    private static Doorsteps End(SimWorld w, WalkEnd end, int building) => end.Kind switch
    {
        WalkEndKind.Stop => new(end.At),
        WalkEndKind.Station => w.DoorsOf(end.At) is { Length: > 0 } entries ? entries : Grid.Index(w.Buildings[end.At]!.Cell),
        _ => w.DoorsOf(building) is { Length: > 0 } doors ? doors : end.At,
    };

    private void Tread(SimWorld w, Footing from, Footing to, int people)
    {
        if (!_known.TryGetValue((from, to), out var path))
        {
            var cells = Grid.FromIndex(from.Cell).ManhattanTo(Grid.FromIndex(to.Cell));
            _known[(from, to)] = path = _paths.Route(from, to, StreetLife.Farthest(cells));
        }
        if (path is null)
        {
            Tread(Middle(w, from.Cell), Middle(w, to.Cell), people);
            return;
        }
        Vector3? last = null;
        foreach (var (x, z) in path.Corners)
        {
            var next = new Vector3(x, 0, z);
            if (last is { } a) Cut(a, next, people);
            last = next;
        }
    }

    /// <summary>In parts from one edge of a cell to the next, so that those who join halfway share the rest.</summary>
    private void Cut(Vector3 a, Vector3 b, int people)
    {
        var along = b - a;
        var axis = Math.Abs(along.X) >= Math.Abs(along.Z) ? 0 : 2;
        float from = a[axis], span = along[axis];
        if (Math.Abs(span) < 0.01f) return;
        var step = Math.Sign(span);
        var at = a;
        for (var edge = step > 0 ? MathF.Floor(from / Grid.CellMeters) + 1 : MathF.Ceiling(from / Grid.CellMeters) - 1; (edge * Grid.CellMeters - from) / span < 1; edge += step)
        {
            var next = a + along * ((edge * Grid.CellMeters - from) / span);
            Tread(at, next, people);
            at = next;
        }
        Tread(at, b, people);
    }

    private void Tread(Vector3 a, Vector3 b, int people) => Join(ShopMode.Walk, a, b, people);

    /// <summary>Whoever goes between the same two places, either way round, shares the stretch.</summary>
    private void Join(ShopMode mode, Vector3 a, Vector3 b, int people)
    {
        long ka = Spot(a), kb = Spot(b);
        if (ka == kb) return;
        if (ka > kb) (a, b, ka, kb) = (b, a, kb, ka);
        Add(new(mode, ka, kb), a, b, people);
    }

    /// <summary>A place to the nearest half metre, as one number.</summary>
    private static long Spot(Vector3 p) => (long)MathF.Round(p.X * 2) << 32 | (uint)MathF.Round(p.Z * 2);
}
