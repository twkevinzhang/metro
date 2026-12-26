using System.Numerics;

namespace OpenCity.Sim;

/// <summary>A stretch of the ways to or from one building, in metres on the map, and how many of its people come along it that way.</summary>
public readonly record struct CommuteStretch(ShopMode Mode, Vector3 A, Vector3 B, int People);

public enum CommuteMarkKind : byte { Walker, Car, Bus, Train, Stop, Station, Door, Gate }

/// <summary>Where people of one building are who are on their way to work or home from it.</summary>
public readonly record struct CommuteMark(ShopMode Mode, CommuteMarkKind Kind, Vector3 At, int People);

/// <summary>
/// How the staff of one workplace come in, or how those who live in one home get to work, and where those are who are on the way. It watches the city and changes nothing in it,
/// not even when a way is first asked for: it finds all its ways by itself. Nothing of it is saved.
/// </summary>
public sealed class CommuteWatch
{
    public const int Nobody = -1;

    private readonly record struct Key(ShopMode Mode, long A, long B);

    private readonly Dictionary<Key, CommuteStretch> _stretches = [];
    private readonly Dictionary<(int From, int To), int> _drivers = [];
    private readonly Dictionary<(Footing, Footing), int> _walks = [];
    private readonly Dictionary<(Footing, Footing), WalkPath?> _known = [];
    private readonly HashSet<int> _ends = [], _onTheWay = [];
    private readonly List<CommuteMark> _marks = [];
    private readonly Dictionary<(CommuteMarkKind, int), int> _markAt = [];
    private readonly Dictionary<int, VehicleView> _cars = [];
    private readonly List<OnFoot> _onFoot = [];
    private readonly List<RiderAt> _riders = [];
    private readonly List<CarRider> _inCars = [];
    private readonly List<MetroTrainView> _trains = [];
    private readonly Dictionary<int, Vector3> _trainAt = [];
    private readonly HashSet<int> _placed = [];
    private readonly List<RideLeg> _legs = [];
    private readonly List<int> _cells = [];
    private SimWorld? _world;
    private Pathfinder _drives = null!;
    private Footpaths _paths = null!;
    private int _crossings;
    private (int Day, int Hour, int Roads, int Stops, int Stations, int Staff) _laid;

    /// <summary>The workplace or home being watched, or <see cref="Nobody"/>.</summary>
    public int Centre { get; private set; } = Nobody;
    /// <summary>How many come which way, by <see cref="ShopMode"/>, and how many there is no way for.</summary>
    public int[] ByMode { get; } = new int[4];
    public int Unreachable { get; private set; }
    /// <summary>A home: how many who live there look for work.</summary>
    public int Jobless { get; private set; }
    /// <summary>Whether it is a home that is watched, so that the ways lead out of it.</summary>
    public bool FromHome { get; private set; }
    /// <summary>How many are on the way right now.</summary>
    public int UnderWay => _onTheWay.Count;
    /// <summary>The trips of those on the way, by their tokens.</summary>
    public IReadOnlySet<int> OnTheWay => _onTheWay;
    public IReadOnlyCollection<CommuteStretch> Stretches => _stretches.Values;
    /// <summary>The buildings at the other end: where the staff live, or where those who live here work.</summary>
    public IReadOnlySet<int> Ends => _ends;
    /// <summary>Everybody on the way, each at one mark. None while time leaps, for then nobody is anywhere.</summary>
    public IReadOnlyList<CommuteMark> Marks => _marks;
    /// <summary>Bumped whenever the ways are laid anew.</summary>
    public int Version { get; private set; }

    /// <summary>Whether a building has people whose ways to work can be watched.</summary>
    public static bool HasCommuters(Building? b) =>
        b is { Kind: BuildingKind.Zoned, Abandoned: false, Occupants: > 0 };

    /// <summary>Whether somebody's way to work starts or ends at the building being watched.</summary>
    private bool Counts(SimWorld w, int r, int building) =>
        w.People.Alive[r] && (FromHome ? w.People.Home[r] == building && w.People.Worker[r] : w.People.Job[r] == building);

    /// <summary>Watches a building, or nothing when it has no people. To be called under the lock of the city.</summary>
    public void Follow(SimWorld w, int building)
    {
        if (building < 0 || building >= w.Buildings.Count || !HasCommuters(w.Buildings[building]))
        {
            if (Centre != Nobody) Version++;
            Centre = Nobody;
            _world = null;
            Forget();
            _onTheWay.Clear();
            _marks.Clear();
            return;
        }
        if (_world != w)
        {
            _world = w;
            Centre = Nobody;
            _drives = new Pathfinder(w.Roads, w.Traffic.LinkSpeed) { OneCostPerEpoch = true };
            _paths = new Footpaths(w.Roads, w.Crossings, (cell, side) => StreetLife.OutFrom(w, cell, side));
            _crossings = -1;
        }
        _onTheWay.Clear();
        FromHome = w.Buildings[building]!.Zone == ZoneType.Residential;
        // who they are, where they live and where they work
        var staff = new HashCode();
        for (var r = 0; r < w.People.Capacity; r++)
        {
            if (!Counts(w, r, building)) continue;
            staff.Add(w.People.Token(r));
            staff.Add(w.People.Home[r]);
            staff.Add(w.People.Job[r]);
            if (w.People.State[r] is ResidentState.ToWork or ResidentState.ToHome) _onTheWay.Add(w.People.Token(r));
        }
        var now = (w.Clock.Day, (int)w.Clock.HourOfDay, w.Crossings.Version, w.Buses.StopsVersion, w.Metro.StopsVersion, staff.ToHashCode());
        if (Centre != building || _laid != now)
        {
            (Centre, _laid) = (building, now);
            Forget();
            w.Transit.Buses.Aside(() => Lay(w));
            Version++;
        }
    }

    private void Forget()
    {
        _stretches.Clear();
        _ends.Clear();
        Array.Clear(ByMode);
        Unreachable = Jobless = 0;
    }

    // ---- the ways ----

    private void Lay(SimWorld w)
    {
        var crossings = w.Crossings.Version;
        if (_crossings != crossings) _known.Clear();
        _crossings = crossings;
        _drives.Epoch++;
        _drivers.Clear();
        _walks.Clear();
        for (var r = 0; r < w.People.Capacity; r++)
        {
            if (!Counts(w, r, Centre)) continue;
            var (home, job) = (w.People.Home[r], w.People.Job[r]);
            if (job == Residents.None)
            {
                Jobless++;
                continue;
            }
            if ((FromHome ? job : home) is >= 0 and var end) _ends.Add(end);
            var o = w.Weigh(w.Life.TripToWork(r), _drives);
            if (WayOf(w.People.WorkRide[r], o) is not var (mode, plan))
            {
                Unreachable++;
                continue;
            }
            ByMode[(int)mode]++;
            if (mode == ShopMode.Car) _drivers[(o.From, o.To)] = _drivers.GetValueOrDefault((o.From, o.To)) + 1;
            else if (mode == ShopMode.Walk) Walk(w, new(WalkEndKind.Door, o.Start), new(WalkEndKind.Door, o.End), home, job);
            else
            {
                w.Transit.Legs(o.Start, o.End, plan, _legs);
                foreach (var leg in _legs)
                    if (leg.Mode == ShopMode.Walk) Walk(w, leg.From, leg.To, home, job);
                    else if (leg.Mode == ShopMode.Bus) RideBus(w, leg);
                    else RideMetro(w, leg);
            }
        }
        foreach (var ((from, to), people) in _drivers)
        {
            _drives.Way(from, to, _cells);
            Along(w, ShopMode.Car, _cells, people);
        }
        foreach (var ((from, to), people) in _walks) Tread(w, from, to, people);
    }

    /// <summary>The way somebody last came, or where that is gone or not known yet, the one they would take now; null when there is none.</summary>
    private static (ShopMode Mode, RidePlan Plan)? WayOf(ShopMode? last, in Outlook o)
    {
        if (o.Start == -1 || o.End == -1) return null;
        var rides = o.Rides;
        switch (last)
        {
            case ShopMode.Car when o.Drivable:
            case ShopMode.Walk when float.IsFinite(o.Walk):
                return (last.Value, default);
            case ShopMode.Bus when float.IsFinite(rides.Bus):
                return (ShopMode.Bus, rides.ByBus);
            case ShopMode.Metro when float.IsFinite(Math.Min(rides.Metro, rides.Both)):
                return (ShopMode.Metro, rides.Metro <= rides.Both ? rides.ByMetro : rides.ByBoth);
        }
        return o.Trip.Mode == ShopMode.Car && !o.Drivable ? null : (o.Trip.Mode, o.Trip.Ride);
    }

    private void Add(Key key, Vector3 a, Vector3 b, int people)
    {
        var had = _stretches.TryGetValue(key, out var s) ? s.People : 0;
        _stretches[key] = new(key.Mode, a, b, had + people);
    }

    private void Along(SimWorld w, ShopMode mode, List<int> cells, int people)
    {
        for (var i = 1; i < cells.Count; i++)
        {
            var (a, b) = (Math.Min(cells[i - 1], cells[i]), Math.Max(cells[i - 1], cells[i]));
            Add(new(mode, a, b), Middle(w, a), Middle(w, b), people);
        }
    }

    private static Vector3 Middle(SimWorld w, int node)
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
        var way = (End(w, from, home), End(w, to, firm));
        _walks[way] = _walks.GetValueOrDefault(way) + 1;
    }

    /// <summary>A place without a pavement at its door is taken for the middle of its cell.</summary>
    private static Footing End(SimWorld w, WalkEnd end, int building) => end.Kind switch
    {
        WalkEndKind.Stop => new(end.At),
        WalkEndKind.Station => StreetLife.DoorOf(w, end.At) ?? new(Grid.Index(w.Buildings[end.At]!.Cell)),
        _ => StreetLife.DoorOf(w, building) ?? new(end.At),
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

    // ---- those on the way ----

    /// <summary>Finds where everybody is who is on the way. To be called after <see cref="Follow"/>, under the lock of the city.</summary>
    /// <param name="cars">Everything on the roads, as the city last told.</param>
    /// <param name="life">Knows where on the pavement people walk.</param>
    public void Locate(SimWorld w, IReadOnlyList<VehicleView> cars, StreetLife? life)
    {
        _marks.Clear();
        _markAt.Clear();
        if (Centre == Nobody || w.Leaping || _onTheWay.Count == 0) return;
        _placed.Clear();

        var now = w.Clock.PhysicsSeconds;
        w.OnFoot(_onFoot);
        foreach (var f in _onFoot)
        {
            if (!_onTheWay.Contains(f.Token)) continue;
            var at = life?.Where(f.Token) is var (x, z)
                ? new Vector3(x, 0, z)
                // an end off the map is no place: the station of the line that leads there is
                : Vector3.Lerp(PlaceOf(w, f.From.At >= 0 ? f.From : f.To), PlaceOf(w, f.To.At >= 0 ? f.To : f.From), f.Due > f.Left ? (float)Math.Clamp((now - f.Left) / (f.Due - f.Left), 0, 1) : 1);
            Put(f.Token, ShopMode.Walk, CommuteMarkKind.Walker, f.Token, at);
        }

        w.InCars(_inCars);
        _cars.Clear();
        foreach (var v in cars)
            if (TripOwner.Of(v.Tag) is { Purpose: TripPurpose.Party } party) _cars[party.Id] = v;
        foreach (var c in _inCars)
        {
            if (!_onTheWay.Contains(c.Token)) continue;
            if (c.Party >= 0 && _cars.TryGetValue(c.Party, out var v)) Put(c.Token, ShopMode.Car, CommuteMarkKind.Car, c.Party, new(v.X, v.Y, v.Z));
            else Put(c.Token, ShopMode.Car, w.IsGate(c.From) ? CommuteMarkKind.Gate : CommuteMarkKind.Door, c.From, Middle(w, c.From));
        }

        w.Transit.Riders(_riders);
        w.SnapshotTrains(_trains);
        _trainAt.Clear();
        foreach (var t in _trains) _trainAt[t.Id] = new(t.X, 0, t.Z);
        foreach (var r in _riders)
        {
            if (!_onTheWay.Contains(r.Token)) continue;
            if (r.Stop >= 0 && r.Mode == ShopMode.Bus) Put(r.Token, r.Mode, CommuteMarkKind.Stop, r.Stop, Middle(w, r.Stop));
            else if (r.Stop >= 0) Put(r.Token, r.Mode, CommuteMarkKind.Station, r.Stop, PlaceOf(w, new(WalkEndKind.Station, r.Stop)));
            else if (r.Mode == ShopMode.Bus && w.WhereIsBus(r.Vehicle) is { } bus) Put(r.Token, r.Mode, CommuteMarkKind.Bus, r.Vehicle, bus);
            else if (r.Mode == ShopMode.Metro && _trainAt.TryGetValue(r.Vehicle, out var train)) Put(r.Token, r.Mode, CommuteMarkKind.Train, r.Vehicle, train);
        }

        // whoever is between two of these: where they set out
        foreach (var token in _onTheWay)
        {
            if (_placed.Contains(token) || !w.People.TryResolve(token, out var r)) continue;
            var from = w.People.State[r] == ResidentState.ToWork ? w.People.Home[r] : w.People.Job[r];
            var cell = from >= 0 ? w.Buildings[from]!.AccessCell : w.Gates.Count > 0 ? w.Gates[0] : -1;
            if (cell < 0) cell = Grid.Index(w.Buildings[Centre]!.Cell);
            Put(token, w.People.Ride[r], from >= 0 ? CommuteMarkKind.Door : CommuteMarkKind.Gate, cell, Middle(w, cell));
        }
    }

    private void Put(int token, ShopMode mode, CommuteMarkKind kind, int place, Vector3 at)
    {
        if (!_placed.Add(token)) return;
        if (_markAt.TryGetValue((kind, place), out var i))
        {
            _marks[i] = _marks[i] with { People = _marks[i].People + 1 };
            return;
        }
        _markAt[(kind, place)] = _marks.Count;
        _marks.Add(new(mode, kind, at, 1));
    }

    private static Vector3 PlaceOf(SimWorld w, WalkEnd end)
    {
        if (end.Kind != WalkEndKind.Station || end.At >= w.Buildings.Count || w.Buildings[end.At] is not { } b) return Middle(w, Math.Max(0, end.Kind == WalkEndKind.Station ? 0 : end.At));
        return new((b.Cell.X + b.Size / 2f) * Grid.CellMeters, 0, (b.Cell.Y + b.Size / 2f) * Grid.CellMeters);
    }
}
