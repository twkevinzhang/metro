namespace OpenCity.Sim;

public struct VehicleView
{
    public float X, Z;
    public byte Dir;
    public byte Kind;
    public int Seed;
    /// <summary>Stays the same from one snapshot to the next; unique among vehicles of a kind.</summary>
    public int Id;
    /// <summary>How jammed its road is, 0..1.</summary>
    public float Jam;
    /// <summary>Metres of straight road from here to the next stop line, for closing up a standing queue.</summary>
    public float Run;
    public float Speed;
    /// <summary>Direction of travel in radians (0 = +X, π/2 = +Z); follows the curve through a bend.</summary>
    public float Heading;
    /// <summary>Owner id from the traffic model; for buses the world replaces it with the line colour.</summary>
    public int Tag;
}

/// <summary>
/// Every vehicle is an individual on a lane queue. Lanes keep order (no overtaking within a lane);
/// cars keep a 7.5 m gap, stop at red lights and do not enter a full link ("don't block the box").
/// </summary>
public sealed class Traffic
{
    public const float Gap = 7.5f;
    public const float StopLine = 16f;
    public const float Accel = 2.5f;
    public const float GridlockSeconds = 180f;
    public const float GreenMax = 15f;
    public const float GreenMin = 5f;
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
    private float[] _pos = [], _speed = [], _wait = [];
    private double[] _start = [];
    private byte[] _kind = [];
    private long[] _moved = [];
    private bool[] _alive = [];
    private readonly Stack<int> _free = new();
    private long _tickNo;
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
        var space = FreeSpace(next, kind == SimWorld.KindBus, out var lane);
        if (space < Gap) return false;
        var v = Alloc();
        _link[v] = next; _lane[v] = lane; _pos[v] = 0; _speed[v] = 0; _wait[v] = 0;
        _dest[v] = dest; _owner[v] = owner; _origin[v] = origin; _kind[v] = kind; _start[v] = start;
        _seed[v] = seed != 0 ? seed : ++_seedCounter; _moved[v] = _tickNo;
        Enqueue(next, lane, v);
        return true;
    }

    public void Step(double now, float dt)
    {
        _tickNo++;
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
            if (_linkSpeedEma[link] <= 0 || _linkActive[link]) continue;
            var lim = _roads.SpeedLimit(link);
            _linkSpeedEma[link] += (lim - _linkSpeedEma[link]) * 0.5f;
        }
        Paths.Epoch++;
    }

    /// <summary>Call after roads change: vehicles on vanished links fail their trip.</summary>
    public void OnRoadsChanged()
    {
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
                    if (target.Count > 0) _pos[v] = Math.Min(_pos[v], _pos[target[^1]] - Gap);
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
            for (var i = 0; i < q.Count; i++)
            {
                var v = q[i];
                if (_moved[v] == _tickNo) { frontPos = _pos[v]; continue; }
                _moved[v] = _tickNo;
                float limit;
                var nextLink = -1;
                var nextLane = 0;
                var arriving = to == _dest[v];
                if (i == 0)
                {
                    if (arriving) limit = RoadNetwork.LinkLength;
                    else
                    {
                        nextLink = PathsFor(_kind[v]).NextLink(to, _dest[v]);
                        if (nextLink < 0)
                        {
                            Finish(v, failed: true, now - _start[v]);
                            q.RemoveAt(i--);
                            continue;
                        }
                        var beforeLine = _pos[v] <= StopLine + 0.01f;
                        if (signal && beforeLine && !IsGreen(to, dir))
                        {
                            limit = StopLine;
                            if (((Dir4)dir).IsHorizontal()) _waitH[to]++; else _waitV[to]++;
                        }
                        else
                        {
                            var space = FreeSpace(nextLink, _kind[v] == SimWorld.KindBus, out nextLane);
                            limit = space >= Gap
                                ? RoadNetwork.LinkLength + (space - Gap)
                                : beforeLine && signal ? StopLine : RoadNetwork.LinkLength;
                            if (space < Gap) nextLink = -2;
                        }
                    }
                }
                else limit = frontPos - Gap;

                var desired = Math.Min(_speed[v] + Accel * dt, vmax);
                var move = Math.Clamp(limit - _pos[v], 0, desired * dt);
                _speed[v] = move / dt;
                _pos[v] += move;
                _wait[v] = move < 0.05f ? _wait[v] + dt : 0;

                if (arriving && i == 0 && _pos[v] >= RoadNetwork.LinkLength - 0.01f)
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
                    var nq = _queues[nextLink * lanes + nextLane];
                    var room = nq is { Count: > 0 } ? _pos[nq[^1]] - Gap : float.PositiveInfinity;
                    _pos[v] = Math.Min(_pos[v] - RoadNetwork.LinkLength, room);
                    _link[v] = nextLink;
                    _lane[v] = nextLane;
                    Enqueue(nextLink, nextLane, v);
                    frontPos = float.PositiveInfinity;
                    continue;
                }
                frontPos = _pos[v];
            }
        }
    }

    /// <summary>Largest free distance at the start of a link across its lanes.</summary>
    private float FreeSpace(int link, bool bus, out int bestLane)
    {
        var lanes = _roads.LanesForward(link);
        int lo = 0, hi = lanes;
        if (_roads.BusLaneActive(link))
        {
            // the kerb lane is the bus lane: buses keep to it, everyone else keeps out
            if (bus) lo = lanes - 1;
            else hi = lanes - 1;
        }
        bestLane = lo;
        var best = -1f;
        for (var l = lo; l < hi; l++)
        {
            var q = _queues[link * RoadNetwork.MaxLanes + l];
            var space = q is null || q.Count == 0 ? RoadNetwork.LinkLength * 2 : _pos[q[^1]];
            if (space > best) { best = space; bestLane = l; }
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
        Array.Resize(ref _pos, newCap); Array.Resize(ref _speed, newCap); Array.Resize(ref _wait, newCap);
        Array.Resize(ref _start, newCap); Array.Resize(ref _kind, newCap); Array.Resize(ref _moved, newCap);
        Array.Resize(ref _alive, newCap);
        for (var i = newCap - 1; i >= old; i--) _free.Push(i);
        _cap = newCap;
    }

    /// <summary>Drop every vehicle and pending trip without callbacks (used on load).</summary>
    public void Clear()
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
            var oneWay = _roads.OneWay[RoadNetwork.LinkFrom(link)] == d || _roads.OneWay[Math.Max(0, RoadNetwork.LinkTo(link))] == d;
            var jam = Congestion(link);
            var run = StraightRun(link);
            for (var l = 0; l < lanes && l < RoadNetwork.MaxLanes; l++)
            {
                var q = _queues[link * RoadNetwork.MaxLanes + l];
                if (q is null) continue;
                var lateral = oneWay ? (l - (lanes - 1) / 2f) * 3.5f : 1.75f + l * 3.5f;
                foreach (var v in q)
                {
                    Place(link, Math.Min(_pos[v], RoadNetwork.LinkLength), lateral, out var x, out var z, out var heading);
                    output.Add(new VehicleView { X = x, Z = z, Dir = (byte)d, Heading = heading, Kind = _kind[v], Seed = _seed[v], Id = _seed[v], Jam = jam, Run = Math.Max(0, run - _pos[v]), Speed = _speed[v], Tag = _owner[v] });
                }
            }
        }
    }

    /// <summary>Metres from the start of a link, straight on, to the first stop line, bend, change of width or end of road; looks a few links ahead.</summary>
    private float StraightRun(int link)
    {
        var d = RoadNetwork.LinkDir(link);
        var lanes = _roads.LanesForward(link);
        for (var n = 0; ; n++)
        {
            var to = RoadNetwork.LinkTo(link);
            if (_roads.IsIntersection(to)) return n * RoadNetwork.LinkLength + StopLine;
            var on = RoadNetwork.LinkId(to, d);
            if (n == 3 || !_roads.LinkExists(on) || _roads.LanesForward(on) != lanes) return (n + 0.5f) * RoadNetwork.LinkLength;
            link = on;
        }
    }

    /// <summary>A standing vehicle in the kerb lane of a link (used for buses waiting at a stop).</summary>
    public VehicleView ViewAt(int link, float pos, byte kind, int tag, int seed)
    {
        var from = Grid.FromIndex(RoadNetwork.LinkFrom(link));
        var d = RoadNetwork.LinkDir(link);
        var off = Dirs.Offsets[d];
        var lanes = _roads.LanesForward(link);
        var oneWay = _roads.OneWay[RoadNetwork.LinkFrom(link)] == d || _roads.OneWay[Math.Max(0, RoadNetwork.LinkTo(link))] == d;
        var l = lanes - 1;
        var lateral = oneWay ? (l - (lanes - 1) / 2f) * 3.5f : 1.75f + l * 3.5f;
        Place(link, pos, lateral, out var x, out var z, out var heading);
        return new VehicleView { X = x, Z = z, Dir = (byte)d, Heading = heading, Kind = kind, Seed = seed, Id = seed, Speed = 0, Tag = tag };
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
