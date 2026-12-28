using System.Numerics;

namespace OpenCity.Sim;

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

    private readonly WayMap _map = new();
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
    private SimWorld? _world;
    private Pathfinder _drives = null!;
    private (int Day, int Hour, int Roads, int Stops, int Stations, int Staff) _laid;

    /// <summary>The workplace or home being watched, or <see cref="Nobody"/>.</summary>
    public int Centre { get; private set; } = Nobody;
    /// <summary>How many come which way, by <see cref="ShopMode"/>, and how many there is no way for.</summary>
    public int[] ByMode { get; } = new int[ShopModes.ToWork];
    public int Unreachable { get; private set; }
    /// <summary>A home: how many who live there look for work.</summary>
    public int Jobless { get; private set; }
    /// <summary>Whether it is a home that is watched, so that the ways lead out of it.</summary>
    public bool FromHome { get; private set; }
    /// <summary>How many are on the way right now.</summary>
    public int UnderWay => _onTheWay.Count;
    /// <summary>The trips of those on the way, by their tokens.</summary>
    public IReadOnlySet<int> OnTheWay => _onTheWay;
    public IReadOnlyCollection<CommuteStretch> Stretches => _map.Stretches;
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
        _map.Clear();
        _ends.Clear();
        Array.Clear(ByMode);
        Unreachable = Jobless = 0;
    }

    // ---- the ways ----

    private void Lay(SimWorld w)
    {
        _drives.Epoch++;
        _map.Begin(w, _drives);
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
            if (_map.Add(w.Life.TripToWork(r), w.People.WorkRide[r]) is { } mode) ByMode[(int)mode]++;
            else Unreachable++;
        }
        _map.Finish();
    }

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
            else Put(c.Token, ShopMode.Car, w.IsGate(c.From) ? CommuteMarkKind.Gate : CommuteMarkKind.Door, c.From, WayMap.Middle(w, c.From));
        }

        w.Transit.Riders(_riders);
        w.SnapshotTrains(_trains);
        _trainAt.Clear();
        foreach (var t in _trains) _trainAt[t.Id] = new(t.X, 0, t.Z);
        foreach (var r in _riders)
        {
            if (!_onTheWay.Contains(r.Token)) continue;
            if (r.Stop >= 0 && r.Mode == ShopMode.Bus) Put(r.Token, r.Mode, CommuteMarkKind.Stop, r.Stop, WayMap.Middle(w, r.Stop));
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
            // on the way to their car or, back from it, on the way home
            var by = w.People.Ride[r] is var ride and not ShopMode.ParkRide ? ride : w.People.State[r] == ResidentState.ToWork ? ShopMode.Car : ShopMode.Walk;
            Put(token, by, from >= 0 ? CommuteMarkKind.Door : CommuteMarkKind.Gate, cell, WayMap.Middle(w, cell));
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
        if (end.Kind != WalkEndKind.Station || end.At >= w.Buildings.Count || w.Buildings[end.At] is not { } b) return WayMap.Middle(w, Math.Max(0, end.Kind == WalkEndKind.Station ? 0 : end.At));
        return new((b.Cell.X + b.Size / 2f) * Grid.CellMeters, 0, (b.Cell.Y + b.Size / 2f) * Grid.CellMeters);
    }
}
