namespace OpenCity.Sim;

public struct VehicleView
{
    public float X, Z;
    public byte Dir;
    public byte Kind;
    public int Seed;
    public float Speed;
    /// <summary>Direction of travel in radians (0 = +X, π/2 = +Z); follows the curve through a bend.</summary>
    public float Heading;
    /// <summary>Owner id from the traffic model; for buses the world replaces it with the line colour.</summary>
    public int Tag;
}

/// <summary>
/// Every vehicle is an individual on a lane queue. Lanes keep order (no overtaking within a lane);
/// vehicles keep clear of the body ahead, stop at red lights and do not enter a full link ("don't block the box").
/// </summary>
public sealed partial class Traffic
{
    /// <summary>Clear road between two bodies standing in a queue.</summary>
    public const float Clearance = 1f;
    /// <summary>Most a lane may be better than one's own before it is worth changing over.</summary>
    private const float ChangeFor = 3f;
    private const float LaneWidth = 3.5f;
    /// <summary>Size of the drawn body in metres; its middle is the position of the vehicle.</summary>
    public static float LengthOf(byte kind) => kind switch { SimWorld.KindBus => 11f, SimWorld.KindTruck or SimWorld.KindGarbage or SimWorld.KindFireEngine => 6.6f, SimWorld.KindAmbulance => 5.4f, _ => 4.4f };
    public static float WidthOf(byte kind) => kind switch { SimWorld.KindBus or SimWorld.KindTruck or SimWorld.KindGarbage or SimWorld.KindFireEngine => 2.5f, _ => 1.8f };
    /// <summary>Distance a vehicle keeps from the one ahead, middle to middle.</summary>
    public static float Gap(byte behind, byte ahead) => (LengthOf(behind) + LengthOf(ahead)) / 2 + Clearance;
    /// <summary>Where a vehicle waits at a red light, so that every nose ends at the same line.</summary>
    private static float StopAt(byte kind) => StopLine + (LengthOf(SimWorld.KindCar) - LengthOf(kind)) / 2;
    public const float StopLine = 16f;
    public const float Accel = 9f;
    /// <summary>
    /// A vehicle that has not moved for this long gives up and its trip counts as failed. Vehicles no longer pass through
    /// each other, so rings of full roads do form; left for longer than this, they outlast the rush and stay all night.
    /// </summary>
    public const float GridlockSeconds = 90f;
    public const float GreenMax = 20f;
    public const float GreenMin = 5f;
    /// <summary>Seconds after a change of lights in which the junction empties before the other street sets off.</summary>
    public const float AllRed = 0.5f;
    private const int LinkSlots = Grid.CellCount * 4;

    public delegate void ArriveHandler(int owner, bool failed, float travelPhysicsSeconds);

    private readonly RoadNetwork _roads;
    private readonly List<int>?[] _queues = new List<int>?[LinkSlots * RoadNetwork.MaxLanes];
    private readonly bool[] _linkActive = new bool[LinkSlots];
    private readonly List<int> _activeLinks = [];
    private readonly float[] _linkSpeedEma = new float[LinkSlots];
    private readonly byte[] _phase = new byte[Grid.CellCount];
    private readonly float[] _phaseTime = new float[Grid.CellCount];
    private readonly int[] _waitH = new int[Grid.CellCount];
    private readonly int[] _waitV = new int[Grid.CellCount];
    private readonly List<int> _intersections = [];
    private int _intersectionVersion = -1;
    private readonly List<(int origin, int dest, int owner, byte kind, double start, int seed, double since)> _pending = [];

    // vehicle SoA
    private int _cap;
    private int[] _link = [], _lane = [], _dest = [], _owner = [], _origin = [], _seed = [];
    private float[] _pos = [], _speed = [], _wait = [], _shift = [];
    private double[] _start = [];
    private byte[] _kind = [];
    private long[] _moved = [];
    private bool[] _alive = [];
    private readonly Stack<int> _free = new();
    /// <summary>Per lane: the last tick somebody beside it waited to be let in at its end.</summary>
    private readonly long[] _letIn = new long[LinkSlots * RoadNetwork.MaxLanes];
    /// <summary>Per vehicle inside a junction: the lane it is bound for, fixed on entering; -1 elsewhere.</summary>
    private int[] _exit = [];
    /// <summary>Per lane: metres at its start spoken for by vehicles still crossing the junction before it.</summary>
    private readonly float[] _booked = new float[LinkSlots * RoadNetwork.MaxLanes];
    private readonly List<int> _bookings = [];
    private long _tickNo = 10;
    private int _seedCounter;

    public Traffic(RoadNetwork roads)
    {
        _roads = roads;
        Paths = new Pathfinder(roads, LinkSpeed);
        BusPaths = new Pathfinder(roads, link => roads.SpeedLimit(link) * (roads.BusLaneActive(link) ? 1.3f : 1f));
        Grow(1024);
    }

    public Pathfinder Paths { get; }
    /// <summary>
    /// Buses keep a fixed route: shortest by speed limit, preferring bus lanes, whatever the congestion.
    /// Following the cars' fastest path would pull them off their bus lanes into the side streets at rush hour.
    /// </summary>
    public Pathfinder BusPaths { get; }

    private Pathfinder PathsFor(byte kind) => kind == SimWorld.KindBus ? BusPaths : Paths;
    public ArriveHandler? OnArrive { get; set; }
    /// <summary>Cells where an arriving vehicle drives on off the map, and who is told: cell, lane, kind, seed.</summary>
    public readonly bool[] Exits = new bool[Grid.CellCount];
    public Action<int, int, byte, int>? OnExit { get; set; }
    public int Count { get; private set; }
    public int PendingCount => _pending.Count;

    public float LinkSpeed(int link)
    {
        var e = _linkSpeedEma[link];
        return e > 0 ? e : _roads.SpeedLimit(link);
    }

    /// <summary>0 = free flow, 1 = standstill.</summary>
    public float Congestion(int link)
    {
        if (!_roads.LinkExists(link)) return 0;
        return Math.Clamp(1 - LinkSpeed(link) / _roads.SpeedLimit(link), 0, 1);
    }

    public int VehiclesOnLink(int link)
    {
        var n = 0;
        for (var l = 0; l < RoadNetwork.MaxLanes; l++) n += _queues[link * RoadNetwork.MaxLanes + l]?.Count ?? 0;
        return n;
    }

    /// <summary>Puts a vehicle on the road as soon as there is room. Its trip is timed from <paramref name="start"/>, which may lie in the past; <paramref name="seed"/> keeps the looks of a car already seen.</summary>
    public void Spawn(int originCell, int destCell, int owner, byte kind, double start, int seed = 0)
    {
        if (originCell == destCell)
        {
            OnArrive?.Invoke(owner, false, 0);
            return;
        }
        if (Leaping)
        {
            Plan(Add(-1, originCell, destCell, owner, kind, start, seed), _now);
            return;
        }
        if (!TryPlace(originCell, destCell, owner, kind, start, seed))
            _pending.Add((originCell, destCell, owner, kind, start, seed, -1));
    }

    private bool TryPlace(int origin, int dest, int owner, byte kind, double start, int seed)
    {
        var next = PathsFor(kind).NextLink(origin, dest);
        if (next < 0)
        {
            OnArrive?.Invoke(owner, true, 0);
            return true;
        }
        // a trip that starts at a junction starts beyond it, not in the middle of the crossing traffic
        var at = _roads.IsIntersection(origin) ? RoadNetwork.LinkLength - StopAt(kind) : 0;
        if (Widest(next, kind, out var lane) < at) return false;
        var behind = Before(next);
        if (behind >= 0 && !Clear(behind, lane, kind, at)) return false;
        var v = Alloc();
        _link[v] = next; _lane[v] = lane; _pos[v] = at; _speed[v] = 0; _wait[v] = 0; _shift[v] = 0; _exit[v] = -1;
        _dest[v] = dest; _owner[v] = owner; _origin[v] = origin; _kind[v] = kind; _start[v] = start;
        _seed[v] = seed != 0 ? seed : ++_seedCounter; _moved[v] = _tickNo;
        Enqueue(next, lane, v);
        return true;
    }

    public void Step(double now, float dt)
    {
        _now = now;
        if (Leaping)
        {
            StepLeap();
            return;
        }
        _tickNo++;
        CountBookings();
        RetryPending(now);
        UpdateSignals(dt);

        var count = _activeLinks.Count;
        for (var i = 0; i < count; i++) MoveLink(_activeLinks[i], now, dt);

        for (var i = _activeLinks.Count - 1; i >= 0; i--)
        {
            var link = _activeLinks[i];
            float sum = 0; var n = 0;
            for (var l = 0; l < RoadNetwork.MaxLanes; l++)
            {
                var q = _queues[link * RoadNetwork.MaxLanes + l];
                if (q is null) continue;
                foreach (var v in q) { sum += _speed[v]; n++; }
            }
            if (n == 0)
            {
                _linkActive[link] = false;
                _activeLinks[i] = _activeLinks[^1];
                _activeLinks.RemoveAt(_activeLinks.Count - 1);
                continue;
            }
            var cur = LinkSpeed(link);
            _linkSpeedEma[link] = cur * 0.97f + sum / n * 0.03f;
        }
    }

    /// <summary>Let idle links recover toward free-flow speed and bump the routing epoch.</summary>
    public void RefreshCongestion()
    {
        for (var link = 0; link < LinkSlots; link++)
        {
            if (_linkSpeedEma[link] <= 0 || _linkActive[link] || (Leaping && _load[link] > 0)) continue;
            var lim = _roads.SpeedLimit(link);
            _linkSpeedEma[link] += (lim - _linkSpeedEma[link]) * 0.5f;
        }
        if (!Leaping || (_leapRefreshes = !_leapRefreshes)) Paths.Epoch++;
    }

    /// <summary>Call after roads change: vehicles on vanished links fail their trip.</summary>
    public void OnRoadsChanged()
    {
        EndLeap();
        for (var i = _activeLinks.Count - 1; i >= 0; i--)
        {
            var link = _activeLinks[i];
            if (_roads.LinkExists(link)) continue;
            for (var l = 0; l < RoadNetwork.MaxLanes; l++)
            {
                var q = _queues[link * RoadNetwork.MaxLanes + l];
                if (q is null) continue;
                foreach (var v in q) Finish(v, failed: true, 0);
                q.Clear();
            }
        }
        // lanes may have shrunk: move vehicles from lanes beyond the new count into the last lane
        foreach (var link in _activeLinks)
        {
            if (!_roads.LinkExists(link)) continue;
            var lanes = _roads.LanesForward(link);
            for (var l = lanes; l < RoadNetwork.MaxLanes; l++)
            {
                var q = _queues[link * RoadNetwork.MaxLanes + l];
                if (q is null || q.Count == 0) continue;
                var target = _queues[link * RoadNetwork.MaxLanes + lanes - 1] ??= [];
                foreach (var v in q) { _lane[v] = lanes - 1; target.Add(v); }
                q.Clear();
                var ordered = target.OrderByDescending(v => _pos[v]).ToList();
                target.Clear();
                // keep the gap after merging: anyone too close to the car ahead drops back
                foreach (var v in ordered)
                {
                    if (target.Count > 0) _pos[v] = Math.Min(_pos[v], _pos[target[^1]] - Gap(_kind[v], _kind[target[^1]]));
                    target.Add(v);
                }
            }
        }
    }

    private void RetryPending(double now)
    {
        if (_pending.Count == 0) return;
        var keep = 0;
        for (var i = 0; i < _pending.Count; i++)
        {
            var p = _pending[i];
            // time lost before this trip reached the road is no sign of a jam here
            if (p.since < 0) p.since = now;
            if (now - p.since > GridlockSeconds)
            {
                OnArrive?.Invoke(p.owner, true, (float)(now - p.start));
                continue;
            }
            if (!TryPlace(p.origin, p.dest, p.owner, p.kind, p.start, p.seed)) _pending[keep++] = p;
        }
        _pending.RemoveRange(keep, _pending.Count - keep);
    }

    private void CountBookings()
    {
        foreach (var slot in _bookings) _booked[slot] = 0;
        _bookings.Clear();
        foreach (var link in _activeLinks)
            for (var l = 0; l < RoadNetwork.MaxLanes; l++)
                if (_queues[link * RoadNetwork.MaxLanes + l] is { Count: > 0 } q && _exit[q[0]] >= 0) Book(_exit[q[0]], _kind[q[0]], 1);
    }

    private void Book(int slot, byte kind, int sign)
    {
        _booked[slot] = Math.Max(0, _booked[slot] + sign * (LengthOf(kind) + Clearance));
        if (sign > 0) _bookings.Add(slot);
    }

    private void UpdateSignals(float dt)
    {
        if (_intersectionVersion != _roads.Version)
        {
            _intersectionVersion = _roads.Version;
            _intersections.Clear();
            for (var c = 0; c < Grid.CellCount; c++)
                if (_roads.Lanes[c] > 0 && _roads.IsIntersection(c)) _intersections.Add(c);
        }
        foreach (var c in _intersections)
        {
            _phaseTime[c] += dt;
            int green = _phase[c] == 0 ? _waitH[c] : _waitV[c];
            int red = _phase[c] == 0 ? _waitV[c] : _waitH[c];
            if (_phaseTime[c] >= GreenMax || (_phaseTime[c] >= GreenMin && green == 0 && red > 0))
            {
                _phase[c] ^= 1;
                _phaseTime[c] = 0;
            }
            _waitH[c] = 0;
            _waitV[c] = 0;
        }
    }

    public bool IsGreen(int cell, int dir) => _phase[cell] == 0 ? ((Dir4)dir).IsHorizontal() : !((Dir4)dir).IsHorizontal();

    private void MoveLink(int link, double now, float dt)
    {
        var lanes = RoadNetwork.MaxLanes;
        var to = RoadNetwork.LinkTo(link);
        var dir = RoadNetwork.LinkDir(link);
        var vmax = _roads.SpeedLimit(link);
        var signal = _roads.IsIntersection(to);
        for (var l = 0; l < lanes; l++)
        {
            var q = _queues[link * lanes + l];
            if (q is null || q.Count == 0) continue;
            float frontPos = float.PositiveInfinity;
            byte frontKind = 0;
            for (var i = 0; i < q.Count; i++)
            {
                var v = q[i];
                if (_moved[v] == _tickNo) { (frontPos, frontKind) = (_pos[v], _kind[v]); continue; }
                _moved[v] = _tickNo;
                float limit;
                var rolling = false;
                var nextLink = -1;
                var nextLane = 0;
                var arriving = to == _dest[v];
                if (i == 0)
                {
                    if (arriving)
                    {
                        // journeys end at the kerb: short of a junction, or behind whoever stands in the way
                        var on = Onward(link);
                        limit = signal && !Exits[to] ? StopAt(_kind[v]) : RoadNetwork.LinkLength;
                        if (on >= 0 && l < _roads.LanesForward(on)) limit = Math.Min(limit, RoadNetwork.LinkLength + Room(on, l, _kind[v]));
                        limit = Math.Max(limit, _pos[v]);
                    }
                    else
                    {
                        // inside a junction the way out is settled
                        var booked = _exit[v];
                        if (booked >= 0 && (booked % lanes >= _roads.LanesForward(booked / lanes) || !_roads.LinkExists(booked / lanes))) booked = _exit[v] = -1;
                        nextLink = booked >= 0 ? booked / lanes : PathsFor(_kind[v]).NextLink(to, _dest[v]);
                        if (nextLink < 0)
                        {
                            Finish(v, failed: true, now - _start[v]);
                            q.RemoveAt(i--);
                            continue;
                        }
                        var stop = StopAt(_kind[v]);
                        var beforeLine = _pos[v] <= stop + 0.01f;
                        if (signal && beforeLine && (!IsGreen(to, dir) || _phaseTime[to] < AllRed))
                        {
                            limit = stop;
                            if (((Dir4)dir).IsHorizontal()) _waitH[to]++; else _waitV[to]++;
                        }
                        else
                        {
                            if (booked >= 0) Book(booked, _kind[v], -1);
                            nextLane = Math.Max(0, booked) % lanes;
                            var room = booked >= 0 ? Room(nextLink, nextLane, _kind[v]) : nextLink == Onward(link) ? Continue(link, l, nextLink, _kind[v], out nextLane) : Widest(nextLink, _kind[v], out nextLane);
                            limit = RoadNetwork.LinkLength + room;
                            // only drive into a junction that can be left again
                            if (beforeLine && signal && room < RoadNetwork.LinkLength - stop)
                            {
                                limit = stop;
                                nextLink = -2;
                            }
                            else
                            {
                                if (signal)
                                {
                                    _exit[v] = nextLink * lanes + nextLane;
                                    Book(_exit[v], _kind[v], 1);
                                }
                                if (room < 0) nextLink = -2;
                            }
                            // let in whoever waits beside the lane, unless already passing
                            if (nextLink >= 0) limit = LetIn(link * lanes + l, v, limit);
                        }
                    }
                }
                else
                {
                    limit = LetIn(link * lanes + l, v, frontPos - Gap(_kind[v], frontKind));
                    // one at a time past the stop line
                    if (signal && _pos[v] <= StopAt(_kind[v]) + 0.01f && limit > StopAt(_kind[v]))
                    {
                        limit = StopAt(_kind[v]);
                        rolling = IsGreen(to, dir);
                    }
                }

                var desired = Math.Min(_speed[v] + Accel * dt, vmax);
                var move = Math.Clamp(limit - _pos[v], 0, desired * dt);
                // a car rolling up to the line while the one ahead clears the junction does not brake to a halt
                _speed[v] = rolling && move < desired * dt ? Math.Max(move / dt, _speed[v] * 0.85f) : move / dt;
                _pos[v] += move;
                // a change of lane is driven, not jumped
                _shift[v] = _shift[v] > 0 ? Math.Max(0, _shift[v] - move * 0.7f) : Math.Min(0, _shift[v] + move * 0.7f);
                _wait[v] = move < 0.05f ? _wait[v] + dt : 0;

                if (arriving && i == 0 && _pos[v] >= limit - 0.01f && _pos[v] >= RoadNetwork.LinkLength / 3)
                {
                    if (Exits[to]) OnExit?.Invoke(to, l, _kind[v], _seed[v]);
                    Finish(v, failed: false, now - _start[v]);
                    q.RemoveAt(i--);
                    frontPos = float.PositiveInfinity;
                    continue;
                }
                if (_wait[v] > GridlockSeconds)
                {
                    Finish(v, failed: true, now - _start[v]);
                    q.RemoveAt(i--);
                    continue;
                }
                if (i == 0 && nextLink >= 0 && _pos[v] >= RoadNetwork.LinkLength)
                {
                    q.RemoveAt(i--);
                    _pos[v] = Math.Min(_pos[v] - RoadNetwork.LinkLength, Room(nextLink, nextLane, _kind[v]));
                    _shift[v] = nextLink == Onward(link) ? _shift[v] + Lateral(link, l) - Lateral(nextLink, nextLane) : 0;
                    if (_exit[v] >= 0) Book(_exit[v], _kind[v], -1);
                    _exit[v] = -1;
                    _link[v] = nextLink;
                    _lane[v] = nextLane;
                    Enqueue(nextLink, nextLane, v);
                    frontPos = float.PositiveInfinity;
                    continue;
                }
                (frontPos, frontKind) = (_pos[v], _kind[v]);
            }
        }
    }

    /// <summary>How far down a lane a vehicle coming onto it may drive; negative when the last one there still stands in the way.</summary>
    public float Room(int link, int lane, byte kind)
    {
        var q = _queues[link * RoadNetwork.MaxLanes + lane];
        return q is null || q.Count == 0 ? RoadNetwork.LinkLength * 2 - _booked[link * RoadNetwork.MaxLanes + lane] : _pos[q[^1]] - Gap(kind, _kind[q[^1]]) - _booked[link * RoadNetwork.MaxLanes + lane];
    }

    /// <summary>The link a vehicle runs on to without turning off at a junction: straight on, or round the bend. -1 when the road ends.</summary>
    private int Onward(int link)
    {
        int to = RoadNetwork.LinkTo(link), d = RoadNetwork.LinkDir(link);
        if (_roads.IsBend(to, out var a, out var b)) d = a == ((d + 2) & 3) ? b : a;
        var on = RoadNetwork.LinkId(to, d);
        return _roads.LinkExists(on) ? on : -1;
    }

    /// <summary>The link whose traffic runs on into this one.</summary>
    private int Before(int link)
    {
        int cell = RoadNetwork.LinkFrom(link), d = RoadNetwork.LinkDir(link);
        var side = _roads.IsBend(cell, out var a, out var b) ? a == d ? b : a : (d + 2) & 3;
        var from = Grid.Neighbor(cell, side);
        if (from < 0) return -1;
        var before = RoadNetwork.LinkId(from, (side + 2) & 3);
        return _roads.LinkExists(before) ? before : -1;
    }

    /// <summary>Whether a vehicle can come into a lane <paramref name="at"/> metres past the end of a link; if not, the first one there is asked to hold back.</summary>
    private bool Clear(int link, int lane, byte kind, float at)
    {
        var slot = link * RoadNetwork.MaxLanes + lane;
        if (_queues[slot] is not { Count: > 0 } q || _pos[q[0]] <= RoadNetwork.LinkLength + at - Gap(_kind[q[0]], kind) + 0.02f) return true;
        _letIn[slot] = _tickNo;
        return false;
    }

    /// <summary>A vehicle leaves a gap at the end of its lane for whoever asked to come in there, unless it is already passing.</summary>
    private float LetIn(int slot, int v, float limit)
    {
        if (_letIn[slot] < _tickNo - 1) return limit;
        var hold = RoadNetwork.LinkLength - LengthOf(_kind[v]) / 2 - LengthOf(SimWorld.KindTruck) / 2 - Clearance;
        return _pos[v] <= hold + 0.01f ? Math.Min(limit, hold) : limit;
    }

    /// <summary>Room ahead for a vehicle that runs on without turning off: it keeps its lane unless that ends or another is much freer.</summary>
    private float Continue(int link, int lane, int next, byte kind, out int nextLane)
    {
        var (lo, hi) = LanesFor(next, kind);
        var own = lane < _roads.LanesForward(next) ? Room(next, lane, kind) : float.PositiveInfinity;
        var keeps = lane >= lo && lane < hi;
        nextLane = lane;
        if (keeps && own < 0) return own;
        var best = Widest(next, kind, out var other);
        if (other == lane || (keeps && best < own + ChangeFor)) return own;
        if (!Clear(link, other, kind, 0)) return keeps ? own : -0.01f;
        nextLane = other;
        return Math.Min(own, best);
    }

    /// <summary>The lanes a kind of vehicle may use on a link: first, and one past the last.</summary>
    private (int lo, int hi) LanesFor(int link, byte kind)
    {
        var lanes = _roads.LanesForward(link);
        // the kerb lane is the bus lane: buses keep to it, everyone else keeps out
        if (!_roads.BusLaneActive(link)) return (0, lanes);
        return kind == SimWorld.KindBus ? (lanes - 1, lanes) : (0, lanes - 1);
    }

    /// <summary>The freest lane of a link, and the room on it.</summary>
    private float Widest(int link, byte kind, out int bestLane)
    {
        var (lo, hi) = LanesFor(link, kind);
        bestLane = lo;
        var best = float.NegativeInfinity;
        for (var l = lo; l < hi; l++)
        {
            var room = Room(link, l, kind);
            if (room > best) { best = room; bestLane = l; }
        }
        return best;
    }

    private void Enqueue(int link, int lane, int v)
    {
        var q = _queues[link * RoadNetwork.MaxLanes + lane] ??= new List<int>(4);
        q.Add(v);
        if (!_linkActive[link])
        {
            _linkActive[link] = true;
            _activeLinks.Add(link);
        }
    }

    private void Finish(int v, bool failed, double travel)
    {
        _alive[v] = false;
        _free.Push(v);
        Count--;
        OnArrive?.Invoke(_owner[v], failed, (float)travel);
    }

    private int Alloc()
    {
        if (_free.Count == 0) Grow(_cap * 2);
        var v = _free.Pop();
        _alive[v] = true;
        Count++;
        return v;
    }

    private void Grow(int newCap)
    {
        var old = _cap;
        Array.Resize(ref _link, newCap); Array.Resize(ref _lane, newCap); Array.Resize(ref _dest, newCap);
        Array.Resize(ref _owner, newCap); Array.Resize(ref _origin, newCap); Array.Resize(ref _seed, newCap);
        Array.Resize(ref _pos, newCap); Array.Resize(ref _speed, newCap); Array.Resize(ref _wait, newCap); Array.Resize(ref _shift, newCap); Array.Resize(ref _exit, newCap);
        Array.Resize(ref _start, newCap); Array.Resize(ref _kind, newCap); Array.Resize(ref _moved, newCap);
        Array.Resize(ref _alive, newCap);
        for (var i = newCap - 1; i >= old; i--) _free.Push(i);
        _cap = newCap;
    }

    /// <summary>Drop every vehicle and pending trip without callbacks (used on load).</summary>
    public void Clear()
    {
        TakeOff();
        ForgetTrips();
    }

    private void TakeOff()
    {
        foreach (var link in _activeLinks)
        {
            _linkActive[link] = false;
            for (var l = 0; l < RoadNetwork.MaxLanes; l++) _queues[link * RoadNetwork.MaxLanes + l]?.Clear();
        }
        _activeLinks.Clear();
        _pending.Clear();
        _free.Clear();
        Array.Clear(_alive);
        for (var i = _cap - 1; i >= 0; i--) _free.Push(i);
        Count = 0;
    }

    /// <summary>Remove every vehicle and pending trip whose owner matches, without callbacks.</summary>
    public void RemoveOwners(Predicate<int> match)
    {
        foreach (var link in _activeLinks)
        for (var l = 0; l < RoadNetwork.MaxLanes; l++)
        {
            var q = _queues[link * RoadNetwork.MaxLanes + l];
            if (q is null) continue;
            for (var i = q.Count - 1; i >= 0; i--)
            {
                var v = q[i];
                if (!match(_owner[v])) continue;
                q.RemoveAt(i);
                _alive[v] = false;
                _free.Push(v);
                Count--;
            }
        }
        _pending.RemoveAll(p => match(p.owner));
        ForgetTrips(match);
    }

    /// <summary>Gives every vehicle bound for one of the cells a new destination, chosen from where it is and who owns it; -1 leaves it as it is.</summary>
    public void Redirect(int[] dests, Func<int, int, int> pick)
    {
        for (var v = 0; v < _cap; v++)
            if (_alive[v] && Array.IndexOf(dests, _dest[v]) >= 0 && pick(RoadNetwork.LinkTo(_link[v]), _owner[v]) is >= 0 and var to) _dest[v] = to;
        for (var i = 0; i < _pending.Count; i++)
            if (Array.IndexOf(dests, _pending[i].dest) >= 0 && pick(_pending[i].origin, _pending[i].owner) is >= 0 and var to) _pending[i] = _pending[i] with { dest = to };
    }

    /// <summary>Owner and current cell of every vehicle of one kind that is on a road.</summary>
    public void Locate(byte kind, List<(int owner, int cell)> output)
    {
        output.Clear();
        foreach (var t in _trips)
            if (t.Kind == kind && t.Link >= 0) output.Add((t.Owner, Whereabouts(t)));
        for (var v = 0; v < _cap; v++)
        {
            if (!_alive[v] || _kind[v] != kind) continue;
            var link = _link[v];
            output.Add((_owner[v], _pos[v] > RoadNetwork.LinkLength / 2 ? RoadNetwork.LinkTo(link) : RoadNetwork.LinkFrom(link)));
        }
    }

    public void Snapshot(List<VehicleView> output)
    {
        output.Clear();
        foreach (var link in _activeLinks)
        {
            var from = Grid.FromIndex(RoadNetwork.LinkFrom(link));
            var d = RoadNetwork.LinkDir(link);
            var off = Dirs.Offsets[d];
            var lanes = _roads.LanesForward(link);
            for (var l = 0; l < lanes && l < RoadNetwork.MaxLanes; l++)
            {
                var q = _queues[link * RoadNetwork.MaxLanes + l];
                if (q is null) continue;
                var lateral = Lateral(link, l);
                foreach (var v in q)
                {
                    Place(link, Math.Min(_pos[v], RoadNetwork.LinkLength), lateral + _shift[v], out var x, out var z, out var heading);
                    output.Add(new VehicleView { X = x, Z = z, Dir = (byte)d, Heading = heading, Kind = _kind[v], Seed = _seed[v], Speed = _speed[v], Tag = _owner[v] });
                }
            }
        }
    }

    /// <summary>Metres a lane's middle lies to the right of the centre line.</summary>
    private float Lateral(int link, int lane)
    {
        var d = RoadNetwork.LinkDir(link);
        var oneWay = _roads.OneWay[RoadNetwork.LinkFrom(link)] == d || _roads.OneWay[Math.Max(0, RoadNetwork.LinkTo(link))] == d;
        return oneWay ? (lane - (_roads.LanesForward(link) - 1) / 2f) * LaneWidth : LaneWidth / 2 + lane * LaneWidth;
    }

    /// <summary>A standing vehicle in the kerb lane of a link (used for buses waiting at a stop).</summary>
    public VehicleView ViewAt(int link, float pos, byte kind, int tag, int seed)
    {
        var from = Grid.FromIndex(RoadNetwork.LinkFrom(link));
        var d = RoadNetwork.LinkDir(link);
        var off = Dirs.Offsets[d];
        Place(link, pos, Lateral(link, _roads.LanesForward(link) - 1), out var x, out var z, out var heading);
        return new VehicleView { X = x, Z = z, Dir = (byte)d, Heading = heading, Kind = kind, Seed = seed, Speed = 0, Tag = tag };
    }

    /// <summary>
    /// World position of a point on a link, <paramref name="lateral"/> metres right of the centre line.
    /// Links run cell centre to cell centre; where either end is a bend, that half follows a quarter-circle
    /// around the cell's inner corner instead of turning on the spot.
    /// </summary>
    private void Place(int link, float pos, float lateral, out float x, out float z, out float heading)
    {
        const float half = RoadNetwork.LinkLength / 2;
        int fromCell = RoadNetwork.LinkFrom(link), d = RoadNetwork.LinkDir(link);
        var from = Grid.FromIndex(fromCell);
        var off = Dirs.Offsets[d];
        float cx = (from.X + 0.5f) * Grid.CellMeters, cz = (from.Y + 0.5f) * Grid.CellMeters;

        // (bend cell centre, direction driven into it, direction driven out of it, progress 0..1 through the bend)
        int inDir = -1, outDir = -1;
        float bx = 0, bz = 0, t = 0;
        if (pos > half && _roads.IsBend(RoadNetwork.LinkTo(link), out var a, out var b) && (a == ((d + 2) & 3) || b == ((d + 2) & 3)))
        {
            inDir = d;
            outDir = a == ((d + 2) & 3) ? b : a;
            bx = cx + off.X * RoadNetwork.LinkLength;
            bz = cz + off.Y * RoadNetwork.LinkLength;
            t = (pos - half) / half * 0.5f;
        }
        else if (pos <= half && _roads.IsBend(fromCell, out a, out b) && (a == d || b == d))
        {
            outDir = d;
            inDir = ((a == d ? b : a) + 2) & 3;
            bx = cx;
            bz = cz;
            t = 0.5f + pos / half * 0.5f;
        }
        if (inDir < 0)
        {
            x = cx + off.X * pos - off.Y * lateral;
            z = cz + off.Y * pos + off.X * lateral;
            heading = d * MathF.PI / 2;
            return;
        }
        Int2 i = Dirs.Offsets[inDir], o = Dirs.Offsets[outDir];
        var right = outDir == ((inDir + 1) & 3);
        var radius = half + (right ? -lateral : lateral);
        var theta = t * MathF.PI / 2;
        float sin = MathF.Sin(theta), cos = MathF.Cos(theta);
        // centre of the arc: the cell corner between the side driven in through and the side driven out through
        float kx = bx + (o.X - i.X) * half, kz = bz + (o.Y - i.Y) * half;
        x = kx + (-o.X * cos + i.X * sin) * radius;
        z = kz + (-o.Y * cos + i.Y * sin) * radius;
        heading = MathF.Atan2(o.Y * sin + i.Y * cos, o.X * sin + i.X * cos);
    }

    /// <summary>Origin and destination cells of every vehicle currently on links leaving or entering a cell.</summary>
    public void FlowsThrough(int cell, List<(int origin, int dest)> output)
    {
        output.Clear();
        for (var d = 0; d < 4; d++)
        {
            var link = RoadNetwork.LinkId(cell, d);
            for (var l = 0; l < RoadNetwork.MaxLanes; l++)
            {
                var q = _queues[link * RoadNetwork.MaxLanes + l];
                if (q is null) continue;
                foreach (var v in q) output.Add((_origin[v], _dest[v]));
            }
            var n = Grid.Neighbor(cell, d);
            if (n < 0) continue;
            var inLink = RoadNetwork.LinkId(n, (d + 2) & 3);
            for (var l = 0; l < RoadNetwork.MaxLanes; l++)
            {
                var q = _queues[inLink * RoadNetwork.MaxLanes + l];
                if (q is null) continue;
                foreach (var v in q) output.Add((_origin[v], _dest[v]));
            }
        }
    }
}
