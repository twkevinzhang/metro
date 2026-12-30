namespace OpenCity.Sim;

/// <summary>
/// While time leaps nobody is drawn or steered. A journey goes from link to link: each takes as long as it would on an
/// empty road, junctions let only so many through, and a full link lets nobody in, so that rush hours still jam.
/// </summary>
public sealed partial class Traffic
{
    /// <summary>Seconds of green each car takes to get over the stop line, per lane; and round a corner. Measured on the solid vehicles at one crossing.</summary>
    private const double Headway = 1.15, TurnHeadway = 2.25;
    /// <summary>
    /// How many times as long a car takes to clear a junction with a street of six lanes, straight on and round a corner, under fixed
    /// lights: the way across is longer, and whoever is still on it when the light changes holds up the others. Measured where such a
    /// street crosses one of two or four lanes and a fifth or two of the cars turn.
    /// </summary>
    private const double WideStraight = 1.3, WideTurn = 2;
    /// <summary>Seconds each car takes on to the ring of a large roundabout, by however many lanes its street has: the ring has no more room for that.</summary>
    private const double RingHeadway = 1.6;
    /// <summary>Seconds over which it is counted how many come across a street.</summary>
    private const double CountSeconds = 30;
    /// <summary>Share of the green a street loses to those who come across, however many they are, and how many a second take half of that. Fitted, like <see cref="GreenShared"/>, to the driven cars at crossings of two to six lanes.</summary>
    private const double LostToCrossing = 0.8, HalfLostAt = 0.08;
    /// <summary>After this long without getting on, an estimated trip on the road counts as failed: an estimate cannot tell how a deadlock would end. Whoever has not pulled out yet waits on, as those who are driven do, and looks again this often.</summary>
    private const double GridlockSeconds = 180;
    /// <summary>Seconds a lane needs for each car that starts out on it.</summary>
    private const double SetOff = 1.1;
    /// <summary>What a red light costs on average where nobody queues.</summary>
    private const double RedLight = 2.5;
    /// <summary>Share of the time a street has green when it is crossed all the time: less than half, since the junction must clear at every change.</summary>
    private const double GreenShared = 0.3;
    /// <summary>How much of a link's speed is taken from the last one to leave it.</summary>
    private const float SpeedWeight = 0.2f;
    /// <summary>Cars that stand one behind the other on a lane of one link.</summary>
    private const int CarsPerLink = 4;
    /// <summary>Cars fewer that a lane takes for the stop line at its end, and when they come out of a junction, which they have to leave clear.</summary>
    private const int LostAtLine = 1, LostToJunction = 2;

    private sealed class Trip
    {
        /// <summary>The stretch of road it is on, link by link up to the next junction, and how many of them it drives. Kept here, since the roads may change under it.</summary>
        public int[] Road = [];
        public int Links;
        /// <summary>The last link of that stretch, -1 before it sets off; and the cell where it leaves it.</summary>
        public int Link, Cell;
        public int Dest, Owner, Seed, Index;
        public LotEnds Ends;
        public byte Kind;
        public double Start, Entered, Drives, BlockedSince = -1;
        /// <summary>Its turn at the junction has come, rather than it having just driven up.</summary>
        public bool HasTurn;
        /// <summary>Stands in the queue before the junction, its turn yet to come.</summary>
        public bool InLine;
        /// <summary>Stands at the end of its link and cannot leave it, with everyone in its lane behind it.</summary>
        public bool Holds;
        /// <summary>Counts its events: an older one no longer holds.</summary>
        public int Stamp;
    }

    private readonly PriorityQueue<(Trip trip, int stamp), double> _moves = new();
    private readonly List<Trip> _trips = [];
    private readonly int[] _load = new int[LinkSlots];
    private readonly double[] _nextOut = new double[LinkSlots], _lastOut = new double[LinkSlots], _nextIn = new double[LinkSlots];
    /// <summary>Per link: who queues before the junction. Only the first has a time to go, and looks again when that comes: what others do meanwhile puts off everybody behind it as well.</summary>
    private readonly Queue<Trip>?[] _line = new Queue<Trip>?[LinkSlots];
    private readonly Queue<(Trip trip, int stamp)>?[] _waiting = new Queue<(Trip, int)>?[LinkSlots];
    private readonly Queue<(Trip trip, int stamp)>?[] _behind = new Queue<(Trip, int)>?[LinkSlots];
    /// <summary>Per link: lanes whose first car cannot leave.</summary>
    private readonly int[] _held = new int[LinkSlots];
    /// <summary>Per junction, for either of its streets: when somebody last drove over it.</summary>
    private readonly double[] _crossed = new double[RoadNetwork.NodeCount * 2];
    /// <summary>Likewise: how many a second drove over it by then, those longer ago counting less and less.</summary>
    private readonly double[] _crossing = new double[RoadNetwork.NodeCount * 2];
    /// <summary>Per link: the road its traffic runs along up to the next junction, itself included.</summary>
    private readonly int[][] _stretch = new int[LinkSlots][];
    private int _stretchVersion = -1;
    /// <summary>Per road cell: how many are still to set off from there.</summary>
    private readonly int[] _setsOff = new int[RoadNetwork.NodeCount];
    private double _now;

    public bool Leaping { get; private set; }

    /// <summary>Takes every vehicle off the road; its journey goes on from where it was.</summary>
    public void BeginLeap(double now)
    {
        if (Leaping) return;
        Leaping = true;
        _now = now;
        Paths.OneCostPerEpoch = EmergencyPaths.OneCostPerEpoch = _policePaths.OneCostPerEpoch = true;
        SpeedsChanged();
        FindStretches();
        Array.Clear(_load);
        Array.Clear(_nextOut);
        Array.Clear(_nextIn);
        Array.Clear(_held);
        Array.Fill(_crossed, double.NegativeInfinity);
        Array.Clear(_crossing);
        foreach (var c in _streets.Cars)
        {
            // a bus at its stop sets off from there when the time comes
            if (c.Standing) continue;
            var link = SolidTraffic.LinkOf(c);
            Enter(Add(-1, RoadNetwork.LinkFrom(link), c.Dest, c.Owner, c.Kind, c.Started, c.Seed, c.Ends), link, now, c.Along % RoadNetwork.LinkLength);
        }
        foreach (var c in _streets.Parked) Plan(Add(-1, c.Origin, c.Dest, c.Owner, c.Kind, c.Started, c.Seed, c.Ends), now);
        _streets.Remove(_ => true);
    }

    /// <summary>Puts everyone who is under way back on the road where they have got to.</summary>
    public void EndLeap()
    {
        if (!Leaping) return;
        Leaping = false;
        Paths.OneCostPerEpoch = EmergencyPaths.OneCostPerEpoch = _policePaths.OneCostPerEpoch = false;
        var standing = new int[LinkSlots];
        // who came first stands at the front, the others further and further back
        var trips = _trips.OrderBy(t => t.Entered).ThenBy(t => t.Index).Select(t => (trip: t, at: t.Link < 0 ? t.Cell : QueuesAt(t))).ToArray();
        ForgetTrips();
        foreach (var (t, at) in trips) Spawn(at, t.Dest, t.Owner, t.Kind, t.Start, t.Seed, t.Ends);

        int QueuesAt(Trip t)
        {
            var back = standing[t.Link]++ / (CarsPerLink * Math.Max(1, LanesOpen(t.Link)));
            return _now - t.Entered >= t.Drives ? RoadNetwork.LinkFrom(t.Road[Math.Max(0, t.Links - 1 - back)]) : Whereabouts(t);
        }
    }

    /// <summary>The cell it has last driven through, by the time gone since it came on to its stretch.</summary>
    private int Whereabouts(Trip t)
    {
        if (t.Link < 0) return t.Cell;
        var left = _now - t.Entered;
        var i = 0;
        while (i < t.Links - 1 && (left -= RoadNetwork.LinkLength / _roads.SpeedLimit(t.Road[i])) > 0) i++;
        return RoadNetwork.LinkFrom(t.Road[i]);
    }

    private Trip Add(int link, int cell, int dest, int owner, byte kind, double start, int seed, in LotEnds ends)
    {
        var t = new Trip { Link = link, Cell = cell, Dest = dest, Owner = owner, Kind = kind, Start = start, Seed = seed, Entered = _now, Index = _trips.Count, Ends = ends };
        _trips.Add(t);
        if (link < 0) _setsOff[cell]++;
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
            Done(t, TripOutcome.Arrived, at);
            return;
        }
        // whoever stands further back rolls up a little whenever one gets away in front
        if (t.BlockedSince >= 0 && t.Link >= 0 && !t.Holds) t.BlockedSince = Math.Max(t.BlockedSince, _lastOut[t.Link]);
        var paths = PathsFor(t.Kind);
        var next = t.Link >= 0 && t.Cell == _roads.LinkTo(t.Link) ? paths.NextAfter(t.Link, t.Dest) : paths.NextLink(t.Cell, t.Dest);
        if (next < 0 || (t.Link >= 0 && t.BlockedSince >= 0 && at >= t.BlockedSince + GridlockSeconds))
        {
            Done(t, next < 0 ? TripOutcome.NoRoute : TripOutcome.GaveUp, at);
            return;
        }
        var junction = t.Link >= 0 && _roads.IsIntersection(t.Cell);
        var axis = junction && ((Dir4)_roads.Way(t.Link)).IsHorizontal() ? 0 : 1;
        if (t.Link < 0 && !t.HasTurn)
        {
            t.HasTurn = true;
            var turn = Math.Max(at, _nextIn[next]);
            _nextIn[next] = turn + SetOff / Math.Max(1, LanesOpen(next));
            if (turn > at)
            {
                Plan(t, turn);
                return;
            }
        }
        if (junction && !t.HasTurn)
        {
            // buses on a lane of their own pass the queue
            var own = OwnLane(t.Link, t.Kind);
            if (!own && !t.InLine)
            {
                t.InLine = true;
                var line = _line[t.Link] ??= new();
                line.Enqueue(t);
                if (line.Peek() != t) return;
            }
            var turn = own ? at : Math.Max(at, _nextOut[t.Link]);
            // fixed lights: the queue moves only while the street has green, and a bus lane waits for it too
            if (AtFixedLights(t.Cell)) turn = _streets.NextGreen(t.Cell, _roads.Way(t.Link), turn);
            if (turn > at)
            {
                Plan(t, turn);
                return;
            }
            t.HasTurn = true;
            if (!own)
            {
                _nextOut[t.Link] = at + Wide(t, next) * Clears(t.Link, next) / Math.Min(Green(t.Cell, axis, at), LetThrough(t, at));
                if (TurnsLast(t, next)) _nextOut[t.Link] = Math.Max(_nextOut[t.Link], at + (_streets.NextGreen(t.Cell, _roads.Way(t.Link) + 1, at) - at) / LanesOpen(t.Link));
                LeaveLine(t, at);
            }
        }
        if (t.Link >= 0 && !t.Holds && !OwnLane(t.Link, t.Kind) && _held[t.Link] >= LanesOpen(t.Link))
        {
            Wait(t, _behind[t.Link] ??= new(), at);
            return;
        }
        if (!OwnLane(next, t.Kind) && _load[_stretch[next][^1]] >= Fits(next, junction) * LanesOpen(next))
        {
            if (t.Link >= 0 && !t.Holds && !OwnLane(t.Link, t.Kind))
            {
                t.Holds = true;
                _held[t.Link]++;
            }
            Wait(t, _waiting[_stretch[next][^1]] ??= new(), at);
            return;
        }
        if (junction)
        {
            var street = t.Cell * 2 + axis;
            (_crossing[street], _crossed[street]) = (Crossing(street, at) + 1 / CountSeconds, at);
            if (Oncoming(t.Link, next) is >= 0 and var held) _nextOut[held] = Math.Max(at, _nextOut[held]) + Wide(t, next) * TurnHeadway / Green(t.Cell, axis, at);
        }
        Leave(t, at);
        Enter(t, next, at, 0);
    }

    /// <summary>On to a stretch of road, <paramref name="along"/> metres down its first link, as far as the next junction or the end of the journey.</summary>
    private void Enter(Trip t, int link, double at, float along)
    {
        if (t.Link < 0) _setsOff[t.Cell]--;
        t.Entered = at;
        t.HasTurn = t.Holds = false;
        t.BlockedSince = -1;
        t.Road = _stretch[link];
        t.Link = t.Road[^1];
        t.Links = 0;
        _load[t.Link]++;
        double takes = -along / _roads.SpeedLimit(link);
        do
        {
            takes += RoadNetwork.LinkLength / _roads.SpeedLimit(t.Road[t.Links]);
            t.Cell = _roads.LinkTo(t.Road[t.Links++]);
            if (_streets.Crosswalks.Any && t.Cell < Grid.CellCount) takes += _streets.Crosswalks.Wait(t.Cell, at);
        } while (t.Cell != t.Dest && t.Links < t.Road.Length);
        // under fixed lights the wait is reckoned at the junction itself
        if (t.Cell != t.Dest && _roads.HasLights(t.Cell) && !FixedSignals) takes += RedLight;
        if (t.Cell != t.Dest && _roads.ComesToRoundabout(t.Road[t.Links - 1])) takes += Pathfinder.RoundaboutWaitSeconds;
        t.Drives = Math.Max(0.1, takes);
        Plan(t, at + Math.Max(0, takes));
    }

    /// <summary>The share of the time that people on foot leave to the cars, on the busiest crosswalk a trip has passed on its stretch.</summary>
    private double LetThrough(Trip t, double at)
    {
        var open = 1.0;
        if (_streets.Crosswalks.Any)
            for (var i = 0; i < t.Links - 1; i++)
                if (_roads.LinkTo(t.Road[i]) is < Grid.CellCount and var cell) open = Math.Min(open, _streets.Crosswalks.Open(cell, at));
        return open;
    }

    private void FindStretches()
    {
        if (_stretchVersion == _roads.Version) return;
        _stretchVersion = _roads.Version;
        var road = new List<int>();
        for (var link = 0; link < LinkSlots; link++)
        {
            if (!_roads.LinkExists(link)) continue;
            road.Clear();
            road.Add(link);
            while (road.Count < Grid.Size && !_roads.IsIntersection(_roads.LinkTo(road[^1])) && _roads.Onward(road[^1]) is >= 0 and var on) road.Add(on);
            _stretch[link] = road.ToArray();
        }
    }

    /// <summary>Until whichever comes first: it is let on, or the end of its patience; off the road, until it looks again.</summary>
    private void Wait(Trip t, Queue<(Trip, int)> queue, double at)
    {
        if (t.BlockedSince < 0) t.BlockedSince = at;
        Plan(t, (t.Link < 0 ? at : t.BlockedSince) + GridlockSeconds);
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
        _stretch[link].Length * CarsPerLink - (_roads.IsIntersection(_roads.LinkTo(_stretch[link][^1])) ? LostAtLine : 0) - (outOfJunction ? LostToJunction : 0);

    private bool OwnLane(int link, byte kind) => kind == VehicleKinds.Bus && _roads.BusLaneActive(link);

    /// <summary>The next in the queue is up as soon as this one is out of its way.</summary>
    private void LeaveLine(Trip t, double at)
    {
        if (!t.InLine) return;
        t.InLine = false;
        var line = _line[t.Link]!;
        if (line.Peek() != t) return;
        while (line.Count > 0 && !line.Peek().InLine) line.Dequeue();
        if (line.Count > 0) Plan(line.Peek(), Math.Max(at, _nextOut[t.Link]));
    }

    /// <summary>Share of the time a street has green: the light gives it to whoever comes, so a few who cross now and then cost it little. Fixed lights are reckoned with where the queue moves.</summary>
    private double Green(int cell, int axis, double at)
    {
        // whatever the lights do elsewhere, a small roundabout is shared like a junction, and who comes to a large one waits for those on its ring
        var gives = _roads.IsSmallRoundabout(cell) || _roads.IsRingJoint(cell) && axis != (_roads.OneWay[cell] & 1);
        if (!gives && (FixedSignals || !_roads.HasLights(cell))) return 1;
        var across = Crossing(cell * 2 + 1 - axis, at);
        return Math.Max(GreenShared, 1 - LostToCrossing * across / (across + HalfLostAt));
    }

    /// <summary>How many a second have lately driven over a junction along one of its streets.</summary>
    private double Crossing(int street, double at) => _crossing[street] == 0 ? 0 : _crossing[street] * Math.Exp((_crossed[street] - at) / CountSeconds);

    /// <summary>Seconds of green a car takes from the queue behind it: straight on they leave by every lane, round a corner only by the one next to it.</summary>
    private double Clears(int link, int next) => _roads.IsRingJoint(_roads.LinkTo(link)) && _roads.ComesToRoundabout(link) ? RingHeadway : ((_roads.Way(link) ^ _roads.Way(next)) & 1) == 0 ? Headway / LanesOpen(link) : (_roads.IsMerge(_roads.LinkTo(link)) ? Headway : TurnHeadway) / (_roads.AllTurn(link) ? LanesOpen(link) : 1);

    /// <summary>How many times as long as elsewhere a car takes to clear the junction it stands at.</summary>
    private double Wide(Trip t, int next) => !AtFixedLights(t.Cell) || _roads.Lanes[t.Cell] < 6 ? 1 : ((_roads.Way(t.Link) ^ _roads.Way(next)) & 1) == 0 ? WideStraight : WideTurn;

    /// <summary>Whether it turns left while somebody queues on the other side: a fixed light lets it over only as it changes, and until then nobody else has its lane.</summary>
    private bool TurnsLast(Trip t, int next) => AtFixedLights(t.Cell) && Oncoming(t.Link, next) is >= 0 and var facing && _line[facing] is { Count: > 0 };

    private bool AtFixedLights(int cell) => FixedSignals && _roads.HasLights(cell);

    /// <summary>The road whose traffic has to wait while one turns left across it, -1 if nobody has to.</summary>
    private int Oncoming(int link, int next)
    {
        var dir = _roads.Way(link);
        if (((_roads.Way(next) - dir) & 3) != 3 || _roads.Neighbor(_roads.LinkTo(link), dir) is not (>= 0 and var beyond)) return -1;
        var facing = RoadNetwork.LinkId(beyond, (dir + 2) & 3);
        return _roads.LinkExists(facing) ? facing : -1;
    }

    private int LanesOpen(int link) => _roads.LanesForward(link) - (_roads.BusLaneActive(link) ? 1 : 0);

    /// <summary>Off its link: what the drive was like is remembered, and whoever waits to come in there may.</summary>
    private void Leave(Trip t, double at)
    {
        if (t.Link < 0) return;
        LeaveLine(t, at);
        _load[t.Link]--;
        _lastOut[t.Link] = at;
        // the whole stretch counts as slowed down alike
        var slowed = (float)Math.Min(1, t.Drives / Math.Max(0.1, at - t.Entered));
        for (var i = 0; i < t.Links; i++)
        {
            var known = LinkSpeed(t.Road[i]);
            _linkSpeedEma[t.Road[i]] = known + (_roads.SpeedLimit(t.Road[i]) * slowed - known) * SpeedWeight;
        }
        LetOn(_waiting[t.Link], at);
        if (!t.Holds) return;
        t.Holds = false;
        _held[t.Link]--;
        LetOn(_behind[t.Link], at + Headway);
    }

    private void Done(Trip t, TripOutcome outcome, double at)
    {
        Leave(t, at);
        Drop(t);
        Report(t.Owner, outcome, (float)(at - t.Start), t.Dest);
    }

    private void Drop(Trip t)
    {
        if (t.Link < 0) _setsOff[t.Cell]--;
        t.Stamp++;
        _trips[t.Index] = _trips[^1];
        _trips[t.Index].Index = t.Index;
        _trips.RemoveAt(_trips.Count - 1);
    }

    private void ForgetTrips()
    {
        _trips.Clear();
        Array.Clear(_setsOff);
        _moves.Clear();
        foreach (var q in _line) q?.Clear();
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
