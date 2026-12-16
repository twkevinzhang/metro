namespace OpenCity.Sim;

/// <summary>
/// Ways in and out of the map: the two ends of the highway, and every two-way road the player takes to the edge.
/// Cars drive up to a gate off the map; a gate of the player's own lets only so many in, and the rest wait outside.
/// </summary>
public sealed partial class SimWorld
{
    public const int GateCarsPerLaneMinute = 2;
    /// <summary>Physics seconds a car is seen on the road beyond the edge, driving up to the gate or away from it.</summary>
    public const float ApproachSeconds = 40f;
    private const float ApproachSpeed = RoadNetwork.HighwaySpeed;
    /// <summary>Gates whose trip takes at most this much longer than the quickest share the traffic with it.</summary>
    private const float GateTie = 1.2f;
    public const int OutsidersAlways = 200;
    public const float OutsiderShare = 0.5f;
    private const int GateTicks = SimClock.TicksPerGameMinute / GateCarsPerLaneMinute;

    private readonly record struct Incoming(int Dest, int Owner, byte Kind, int Seed, double ReadyAt, double Start);
    private readonly record struct Outgoing(int Gate, int Lane, byte Kind, int Seed, double At);

    private readonly List<int> _gates = [];
    private readonly HashSet<int> _outsideComps = [];
    private readonly Dictionary<int, Queue<Incoming>> _incoming = [];
    private readonly Queue<Outgoing> _outgoing = new();
    private int _incomingSeed;

    /// <summary>Road cells that lead outside: the highway's ends first.</summary>
    public IReadOnlyList<int> Gates => _gates;

    public bool IsGate(int cell) => cell >= 0 && _gates.Contains(cell);

    /// <summary>The highway's ends belong to the map: the player can neither remove them nor does he pay for them, and they let everyone through.</summary>
    private bool IsFixedGate(int cell) => cell >= 0 && (cell == OutsideCell || cell == OutsideCell2);

    /// <summary>Cars standing outside the player's gates, waiting to be let in.</summary>
    public int QueuedOutside
    {
        get
        {
            var now = Clock.PhysicsSeconds;
            return _incoming.Where(g => !IsFixedGate(g.Key)).Sum(g => g.Value.Count(c => c.ReadyAt <= now));
        }
    }

    /// <summary>How many people from outside the city's firms can win over; the jobs beyond that are for residents.</summary>
    public int OutsiderLimit => Math.Max(OutsidersAlways, (int)(Jobs * (OutsideLines > 0 ? OutsiderShareByMetro : OutsiderShare)));

    /// <summary>Whether a road network leads outside.</summary>
    private bool LeadsOutside(int component) => component >= 0 && _outsideComps.Contains(component);

    /// <summary>
    /// One gate for every stretch of road along an edge that a street runs into: the cell in the middle of those streets.
    /// A road that only follows the edge has none.
    /// </summary>
    private void FindGates()
    {
        _gates.Clear();
        if (OutsideCell >= 0) _gates.Add(OutsideCell);
        if (OutsideCell2 >= 0) _gates.Add(OutsideCell2);
        var run = new List<int>();
        for (var side = 0; side < 4; side++)
        {
            run.Clear();
            for (var k = 0; k < Grid.Size; k++)
            {
                var cell = side switch
                {
                    0 => Grid.Index(Grid.Size - 1, k),
                    1 => Grid.Index(k, Grid.Size - 1),
                    2 => Grid.Index(0, k),
                    _ => Grid.Index(k, 0),
                };
                if (Roads.Lanes[cell] == 0 || Roads.Highway[cell])
                {
                    Close();
                    continue;
                }
                var inner = RoadNetwork.LinkId(cell, (side + 2) & 3);
                // in the corners the next cell inward lies on the edge itself
                if (k is > 0 and < Grid.Size - 1 && Roads.LinkExists(inner) && Roads.LinkExists(RoadNetwork.LinkId(RoadNetwork.LinkTo(inner), side))) run.Add(cell);
            }
            Close();
        }
        for (var i = 0; i < Traffic.Exits.Length; i++) Traffic.Exits[i] = false;
        foreach (var g in _gates) Traffic.Exits[g] = true;

        void Close()
        {
            if (run.Count > 0 && !_gates.Contains(run[run.Count / 2])) _gates.Add(run[run.Count / 2]);
            run.Clear();
        }
    }

    /// <summary>Which way off the map a gate lies.</summary>
    public static Dir4 GateSide(int gate)
    {
        var c = Grid.FromIndex(gate);
        return c.Y == 0 ? Dir4.N : c.Y == Grid.Size - 1 ? Dir4.S : c.X == 0 ? Dir4.W : Dir4.E;
    }

    private int LanesIn(int gate) => Roads.LanesForward(RoadNetwork.LinkId(gate, (int)GateSide(gate).Opposite()));

    /// <summary>How long a car driving up now would stand outside, in physics seconds.</summary>
    private float GateWait(int gate) =>
        IsFixedGate(gate) || !_incoming.TryGetValue(gate, out var q) ? 0
            : q.Count / (float)(GateCarsPerLaneMinute * LanesIn(gate)) * 60 / (float)SimClock.CalendarPerPhysics;

    /// <summary>The gate with the quickest drive to (inbound) or from a cell, the wait outside included; near ties are shared out by who asks. -1 when no gate can be reached.</summary>
    public int GateFor(int cell, int who, bool inbound)
    {
        if (cell < 0) return -1;
        Span<float> time = stackalloc float[_gates.Count];
        var best = float.PositiveInfinity;
        for (var i = 0; i < time.Length; i++)
        {
            time[i] = inbound ? Traffic.Paths.TravelSeconds(_gates[i], cell) + GateWait(_gates[i]) : Traffic.Paths.TravelSeconds(cell, _gates[i]);
            best = Math.Min(best, time[i]);
        }
        if (!float.IsFinite(best)) return -1;
        var near = 0;
        foreach (var t in time)
            if (t <= best * GateTie) near++;
        var pick = (int)((uint)who % (uint)near);
        for (var i = 0; i < time.Length; i++)
            if (time[i] <= best * GateTie && pick-- == 0) return _gates[i];
        return -1;
    }

    /// <summary>Sends a car in from outside: it drives up to the gate, and at a gate of the player's own waits its turn. Its trip is timed from its arrival at the gate.</summary>
    internal void EnterCity(int gate, int dest, int owner, byte kind, double? start = null)
    {
        var ready = Clock.PhysicsSeconds + ApproachSeconds;
        Join(gate, new Incoming(dest, owner, kind, ++_incomingSeed, ready, start ?? ready));
    }

    private void Join(int gate, Incoming car)
    {
        if (!_incoming.TryGetValue(gate, out var q)) _incoming[gate] = q = new Queue<Incoming>();
        q.Enqueue(car);
    }

    private void StepGates()
    {
        var now = Clock.PhysicsSeconds;
        while (_outgoing.TryPeek(out var left) && now - left.At > ApproachSeconds) _outgoing.Dequeue();
        foreach (var gate in _gates)
        {
            if (!_incoming.TryGetValue(gate, out var q) || q.Count == 0) continue;
            var room = IsFixedGate(gate) ? int.MaxValue : Clock.Tick % GateTicks == 0 ? LanesIn(gate) : 0;
            while (room > 0 && q.TryPeek(out var car) && car.ReadyAt <= now)
            {
                q.Dequeue();
                // lost the job on the way: nobody is in that car any more
                if (car.Owner >= 0 && !People.TryResolve(car.Owner, out _)) continue;
                Traffic.Spawn(gate, car.Dest, car.Owner, car.Kind, car.Start, car.Seed);
                room--;
            }
        }
    }

    /// <summary>Finds the gates after the roads changed; whoever was heading for or waiting at one that is gone takes another, or gives up.</summary>
    private void GatesAfterRoadsChanged(int[] before)
    {
        _outsideComps.Clear();
        foreach (var g in _gates) _outsideComps.Add(ComponentOf(g));
        var gone = before.Where(g => !_gates.Contains(g)).ToArray();
        if (gone.Length == 0) return;
        Traffic.Redirect(gone, (at, owner) => GateFor(at, owner, inbound: false));
        foreach (var g in gone)
        {
            if (!_incoming.Remove(g, out var q)) continue;
            foreach (var car in q)
                if (GateFor(car.Dest, car.Owner, inbound: true) is >= 0 and var other) Join(other, car);
                else Traffic.OnArrive?.Invoke(car.Owner, true, 0);
        }
    }

    private void OnExit(int gate, int lane, byte kind, int seed) => _outgoing.Enqueue(new Outgoing(gate, lane, kind, seed, Clock.PhysicsSeconds));

    /// <summary>Cars on the road beyond the edge: driving up, standing in the queue, or driving away.</summary>
    private void SnapshotOutside(List<VehicleView> output)
    {
        var now = Clock.PhysicsSeconds;
        Span<float> tail = stackalloc float[RoadNetwork.MaxLanes];
        foreach (var (gate, q) in _incoming)
        {
            if (q.Count == 0 || !IsGate(gate)) continue;
            var lanes = LanesIn(gate);
            // the queue outside starts behind whoever has just driven in
            var inside = RoadNetwork.LinkId(gate, (int)GateSide(gate).Opposite());
            for (var l = 0; l < lanes; l++) tail[l] = -Traffic.Room(inside, l, KindCar) - Traffic.LengthOf(KindCar) / 2;
            var n = 0;
            foreach (var car in q)
            {
                var lane = n++ % lanes;
                var natural = (float)Math.Max(0, car.ReadyAt - now) * ApproachSpeed;
                var distance = Math.Max(natural, tail[lane] + Traffic.LengthOf(car.Kind) / 2);
                tail[lane] = distance + Traffic.LengthOf(car.Kind) / 2 + Traffic.Clearance;
                if (distance > ApproachSeconds * ApproachSpeed) continue;
                output.Add(Beyond(gate, lane, distance, true, car.Kind, car.Seed, distance > natural ? 0 : ApproachSpeed));
            }
        }
        foreach (var car in _outgoing)
            if (IsGate(car.Gate)) output.Add(Beyond(car.Gate, car.Lane, (float)(now - car.At) * ApproachSpeed, false, car.Kind, car.Seed, ApproachSpeed));
    }

    private static VehicleView Beyond(int gate, int lane, float distance, bool inbound, byte kind, int seed, float speed)
    {
        var side = GateSide(gate);
        var c = Grid.FromIndex(gate);
        Int2 off = Dirs.Offsets[(int)side];
        var dir = inbound ? side.Opposite() : side;
        Int2 ahead = Dirs.Offsets[(int)dir];
        var lateral = 1.75f + lane * 3.5f;
        return new VehicleView
        {
            X = (c.X + 0.5f) * Grid.CellMeters + off.X * distance - ahead.Y * lateral, Z = (c.Y + 0.5f) * Grid.CellMeters + off.Y * distance + ahead.X * lateral,
            Dir = (byte)dir, Heading = (int)dir * MathF.PI / 2, Kind = kind, Seed = seed, Speed = speed, Tag = -1,
        };
    }
}
