namespace OpenCity.Sim;

/// <summary>
/// While time leaps nobody is drawn or steered. A journey goes from link to link: each takes as long as it would on an
/// empty road, junctions let only so many through, and a full link lets nobody in, so that rush hours still jam.
/// </summary>
public sealed partial class Traffic
{
    /// <summary>Seconds of green each car takes to get over the stop line, per lane.</summary>
    private const double Headway = 2.2;
    /// <summary>Seconds a lane needs for each car that starts out on it.</summary>
    private const double SetOff = 1.1;
    /// <summary>What a red light costs on average where nobody queues.</summary>
    private const double RedLight = 2.5;
    /// <summary>Share of the time a street has green when nobody crosses it, and when somebody does.</summary>
    private const double GreenAlone = 0.78, GreenShared = 0.5;
    /// <summary>How much of a link's speed is taken from the last one to leave it.</summary>
    private const float SpeedWeight = 0.2f;

    private sealed class Trip
    {
        /// <summary>The stretch of road it is on: the first link it drove there and the one before the next junction, -1 before it sets off. Cell: where it leaves that stretch.</summary>
        public int First, Link, Cell;
        public int Dest, Owner, Seed, Index;
        public byte Kind;
        public double Start, Entered, Drives, BlockedSince = -1;
        /// <summary>Its turn at the junction has come, rather than it having just driven up.</summary>
        public bool HasTurn;
        /// <summary>Stands at the end of its link and cannot leave it, with everyone in its lane behind it.</summary>
        public bool Holds;
        /// <summary>Counts its events: an older one no longer holds.</summary>
        public int Stamp;
    }

    private readonly PriorityQueue<(Trip trip, int stamp), double> _moves = new();
    private readonly List<Trip> _trips = [];
    private readonly int[] _load = new int[LinkSlots];
    private readonly double[] _nextOut = new double[LinkSlots], _lastOut = new double[LinkSlots], _nextIn = new double[LinkSlots];
    private readonly Queue<(Trip trip, int stamp)>?[] _waiting = new Queue<(Trip, int)>?[LinkSlots];
    private readonly Queue<(Trip trip, int stamp)>?[] _behind = new Queue<(Trip, int)>?[LinkSlots];
    /// <summary>Per link: lanes whose first car cannot leave.</summary>
    private readonly int[] _held = new int[LinkSlots];
    /// <summary>Per junction, for either of its streets: when somebody last drove over it.</summary>
    private readonly double[] _crossed = new double[Grid.CellCount * 2];
    /// <summary>Per link: the one its traffic runs on to before the next junction, and how many links that is, itself included.</summary>
    private readonly int[] _stretchEnd = new int[LinkSlots], _stretchLinks = new int[LinkSlots];
    private int _stretchVersion = -1;
    /// <summary>New routes are looked up at every other refresh: that is most of the work of a leap.</summary>
    private bool _leapRefreshes;
    private double _now;

    public bool Leaping { get; private set; }

    /// <summary>Takes every vehicle off the road; its journey goes on from where it was.</summary>
    public void BeginLeap(double now)
    {
        if (Leaping) return;
        Leaping = true;
        _now = now;
        Paths.OneCostPerEpoch = true;
        Paths.Epoch++;
        FindStretches();
        Array.Clear(_load);
        Array.Clear(_nextOut);
        Array.Clear(_nextIn);
        Array.Clear(_held);
        Array.Fill(_crossed, double.NegativeInfinity);
        for (var v = 0; v < _cap; v++)
        {
            if (!_alive[v]) continue;
            var trip = Add(-1, RoadNetwork.LinkFrom(_link[v]), _dest[v], _owner[v], _kind[v], _start[v], _seed[v]);
            Enter(trip, _link[v], now, _pos[v]);
        }
        foreach (var p in _pending) Plan(Add(-1, p.origin, p.dest, p.owner, p.kind, p.start, p.seed), now);
        TakeOff();
    }

    /// <summary>Puts everyone who is under way back on the road where they have got to.</summary>
    public void EndLeap()
    {
        if (!Leaping) return;
        Leaping = false;
        Paths.OneCostPerEpoch = false;
        var standing = new int[LinkSlots];
        // who came first stands at the front, the others further and further back
        var trips = _trips.OrderBy(t => t.Entered).ThenBy(t => t.Index).Select(t => (trip: t, at: t.Link < 0 ? t.Cell : QueuesAt(t))).ToArray();
        ForgetTrips();
        foreach (var (t, at) in trips) Spawn(at, t.Dest, t.Owner, t.Kind, t.Start, t.Seed);

        int QueuesAt(Trip t)
        {
            var links = 1;
            for (var link = t.First; RoadNetwork.LinkTo(link) != t.Cell; link = Onward(link)) links++;
            var back = standing[t.Link]++ / (4 * LanesOpen(t.Link));
            var furthest = t.First;
            for (var n = links - 1 - back; n > 0; n--) furthest = Onward(furthest);
            return _now - t.Entered >= t.Drives ? RoadNetwork.LinkFrom(furthest) : Whereabouts(t);
        }
    }

    /// <summary>The cell it has last driven through, by the time gone since it came on to its stretch.</summary>
    private int Whereabouts(Trip t)
    {
        if (t.Link < 0) return t.Cell;
        var left = _now - t.Entered;
        var link = t.First;
        while (RoadNetwork.LinkTo(link) != t.Cell && (left -= RoadNetwork.LinkLength / _roads.SpeedLimit(link)) > 0) link = Onward(link);
        return RoadNetwork.LinkFrom(link);
    }

    private Trip Add(int link, int cell, int dest, int owner, byte kind, double start, int seed)
    {
        var t = new Trip { Link = link, Cell = cell, Dest = dest, Owner = owner, Kind = kind, Start = start, Seed = seed, Entered = _now, Index = _trips.Count };
        _trips.Add(t);
        return t;
    }

    private void Plan(Trip t, double at) => _moves.Enqueue((t, ++t.Stamp), at);

    private void StepLeap()
    {
        while (_moves.TryPeek(out var move, out var at) && at <= _now)
        {
            _moves.Dequeue();
            if (move.stamp == move.trip.Stamp) Move(move.trip, at);
        }
    }

    /// <summary>A trip has come to the end of its link, or is about to set off.</summary>
    private void Move(Trip t, double at)
    {
        if (t.Cell == t.Dest)
        {
            Done(t, false, at);
            return;
        }
        // whoever stands further back rolls up a little whenever one gets away in front
        if (t.BlockedSince >= 0 && t.Link >= 0 && !t.Holds) t.BlockedSince = Math.Max(t.BlockedSince, _lastOut[t.Link]);
        var next = PathsFor(t.Kind).NextLink(t.Cell, t.Dest);
        if (next < 0 || (t.BlockedSince >= 0 && at >= t.BlockedSince + GridlockSeconds))
        {
            Done(t, true, at);
            return;
        }
        var junction = t.Link >= 0 && _roads.IsIntersection(t.Cell);
        var axis = junction && ((Dir4)RoadNetwork.LinkDir(t.Link)).IsHorizontal() ? 0 : 1;
        if (t.Link < 0 && !t.HasTurn)
        {
            t.HasTurn = true;
            var turn = Math.Max(at, _nextIn[next]);
            if (turn < at + GridlockSeconds) _nextIn[next] = turn + SetOff / Math.Max(1, LanesOpen(next));
            else (turn, t.BlockedSince) = (at + GridlockSeconds, at);
            if (turn > at)
            {
                Plan(t, turn);
                return;
            }
        }
        // buses on a lane of their own pass the queue
        if (junction && !t.HasTurn && !OwnLane(t.Link, t.Kind))
        {
            var shared = at - _crossed[t.Cell * 2 + 1 - axis] < GreenMax;
            var turn = Math.Max(at, _nextOut[t.Link]);
            _nextOut[t.Link] = turn + Headway / ((shared ? GreenShared : GreenAlone) * LanesOpen(t.Link));
            t.HasTurn = true;
            if (turn > at)
            {
                Plan(t, turn);
                return;
            }
        }
        if (t.Link >= 0 && !t.Holds && !OwnLane(t.Link, t.Kind) && _held[t.Link] >= LanesOpen(t.Link))
        {
            Wait(t, _behind[t.Link] ??= new(), at);
            return;
        }
        if (!OwnLane(next, t.Kind) && _load[_stretchEnd[next]] >= Fits(next, junction) * LanesOpen(next))
        {
            if (t.Link >= 0 && !t.Holds && !OwnLane(t.Link, t.Kind))
            {
                t.Holds = true;
                _held[t.Link]++;
            }
            Wait(t, _waiting[_stretchEnd[next]] ??= new(), at);
            return;
        }
        if (junction) _crossed[t.Cell * 2 + axis] = at;
        Leave(t, at);
        Enter(t, next, at, 0);
    }

    /// <summary>On to a stretch of road, <paramref name="along"/> metres down its first link, as far as the next junction or the end of the journey.</summary>
    private void Enter(Trip t, int link, double at, float along)
    {
        t.First = link;
        t.Entered = at;
        t.HasTurn = t.Holds = false;
        t.BlockedSince = -1;
        var end = _stretchEnd[link];
        t.Link = end;
        _load[end]++;
        double takes = -along / _roads.SpeedLimit(link);
        while (true)
        {
            takes += RoadNetwork.LinkLength / _roads.SpeedLimit(link);
            t.Cell = RoadNetwork.LinkTo(link);
            if (t.Cell == t.Dest || link == end) break;
            link = Onward(link);
        }
        if (t.Cell != t.Dest && _roads.IsIntersection(t.Cell)) takes += RedLight;
        t.Drives = Math.Max(0.1, takes);
        Plan(t, at + Math.Max(0, takes));
    }

    private void FindStretches()
    {
        if (_stretchVersion == _roads.Version) return;
        _stretchVersion = _roads.Version;
        for (var link = 0; link < LinkSlots; link++)
        {
            if (!_roads.LinkExists(link)) continue;
            int end = link, n = 1;
            while (n < Grid.Size && !_roads.IsIntersection(RoadNetwork.LinkTo(end)) && Onward(end) is >= 0 and var on) (end, n) = (on, n + 1);
            (_stretchEnd[link], _stretchLinks[link]) = (end, n);
        }
    }

    /// <summary>Until whichever comes first: it is let on, or the end of its patience.</summary>
    private void Wait(Trip t, Queue<(Trip, int)> queue, double at)
    {
        if (t.BlockedSince < 0) t.BlockedSince = at;
        Plan(t, t.BlockedSince + GridlockSeconds);
        queue.Enqueue((t, t.Stamp));
    }

    private void LetOn(Queue<(Trip trip, int stamp)>? queue, double at)
    {
        while (queue is not null && queue.TryDequeue(out var first))
        {
            if (first.stamp != first.trip.Stamp) continue;
            Plan(first.trip, at);
            return;
        }
    }

    /// <summary>Cars a lane takes: fewer before a stop line, and out of a junction only as many as leave it clear.</summary>
    private int Fits(int link, bool outOfJunction) =>
        _stretchLinks[link] * 4 - (_roads.IsIntersection(RoadNetwork.LinkTo(_stretchEnd[link])) ? 1 : 0) - (outOfJunction ? 2 : 0);

    private bool OwnLane(int link, byte kind) => kind == SimWorld.KindBus && _roads.BusLaneActive(link);

    private int LanesOpen(int link) => _roads.LanesForward(link) - (_roads.BusLaneActive(link) ? 1 : 0);

    /// <summary>Off its link: what the drive was like is remembered, and whoever waits to come in there may.</summary>
    private void Leave(Trip t, double at)
    {
        if (t.Link < 0) return;
        _load[t.Link]--;
        _lastOut[t.Link] = at;
        // the whole stretch counts as slowed down alike
        var slowed = (float)Math.Min(1, t.Drives / Math.Max(0.1, at - t.Entered));
        for (var link = t.First; ; link = Onward(link))
        {
            var known = LinkSpeed(link);
            _linkSpeedEma[link] = known + (_roads.SpeedLimit(link) * slowed - known) * SpeedWeight;
            if (RoadNetwork.LinkTo(link) == t.Cell) break;
        }
        LetOn(_waiting[t.Link], at);
        if (!t.Holds) return;
        t.Holds = false;
        _held[t.Link]--;
        LetOn(_behind[t.Link], at + Headway);
    }

    private void Done(Trip t, bool failed, double at)
    {
        Leave(t, at);
        Drop(t);
        OnArrive?.Invoke(t.Owner, failed, (float)(at - t.Start));
    }

    private void Drop(Trip t)
    {
        t.Stamp++;
        _trips[t.Index] = _trips[^1];
        _trips[t.Index].Index = t.Index;
        _trips.RemoveAt(_trips.Count - 1);
    }

    private void ForgetTrips()
    {
        _trips.Clear();
        _moves.Clear();
        foreach (var q in _waiting) q?.Clear();
        foreach (var q in _behind) q?.Clear();
    }

    private void ForgetTrips(Predicate<int> match)
    {
        for (var i = _trips.Count - 1; i >= 0; i--)
        {
            var t = _trips[i];
            if (!match(t.Owner)) continue;
            Leave(t, _now);
            Drop(t);
        }
    }
}
