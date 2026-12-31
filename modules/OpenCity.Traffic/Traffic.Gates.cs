namespace OpenCity.Sim;

/// <summary>
/// Ways in and out of the map: the two ends of the highway, and the one of the highway the player may add. No other road leads
/// outside. Cars drive up to a gate off the map; how many get in is up to the traffic there.
/// </summary>
public sealed partial class Traffic
{
    /// <summary>Physics seconds a car is seen on the road beyond the edge, driving up to the gate or away from it.</summary>
    public const float ApproachSeconds = Shared.ApproachSeconds;
    private const float ApproachSpeed = RoadNetwork.HighwaySpeed;
    /// <summary>Gates whose trip takes at most this much longer than the quickest share the traffic with it.</summary>
    private const float GateTie = 1.2f;

    private readonly record struct Incoming(int Dest, int Owner, byte Kind, int Seed, double ReadyAt, LotEnds Ends);
    private readonly record struct Outgoing(int Gate, int Lane, int Owner, byte Kind, int Seed, double At);

    private readonly List<int> _gates = [];
    private readonly HashSet<int> _outsideComps = [];
    private readonly Dictionary<int, Queue<Incoming>> _incoming = [];
    private readonly Queue<Outgoing> _outgoing = new();
    private int _incomingSeed;

    /// <summary>The ends of the highway that belongs to the map, or -1.</summary>
    public int HighwayEnd { get; set; } = -1;
    public int HighwayEnd2 { get; set; } = -1;
    /// <summary>Where the highway that the player built leaves the map, or -1.</summary>
    public int OwnHighwayEnd { get; set; } = -1;

    /// <summary>Road cells that lead outside: the highway's ends first.</summary>
    public IReadOnlyList<int> Gates => _gates;

    public bool IsGate(int cell) => cell >= 0 && _gates.Contains(cell);

    /// <summary>Whether a road network leads outside.</summary>
    public bool LeadsOutside(int component) => component >= 0 && _outsideComps.Contains(component);

    private void FindGates()
    {
        _gates.Clear();
        foreach (var end in (ReadOnlySpan<int>)[HighwayEnd, HighwayEnd2, OwnHighwayEnd])
            if (end >= 0) _gates.Add(end);
        for (var i = 0; i < Exits.Length; i++) Exits[i] = false;
        foreach (var g in _gates) Exits[g] = true;
    }

    private int LanesIn(int gate) => _roads.LanesForward(RoadNetwork.LinkId(gate, (int)Edge.SideOf(gate).Opposite()));

    /// <summary>The gate with the quickest drive to (inbound) or from a cell; near ties are shared out by who asks. -1 when no gate can be reached.</summary>
    /// <param name="by">Ways to go by instead of the city's own, for those who only look on.</param>
    public int GateFor(int cell, int who, bool inbound, Pathfinder? by = null) => GateFor(Doors.Street(cell), who, inbound, by);

    /// <summary>The same for a building, by whichever of its doors is quickest for each gate.</summary>
    public int GateFor(Doorway[] doors, int who, bool inbound, Pathfinder? by = null)
    {
        by ??= Paths;
        if (doors.Length == 0) return -1;
        Span<float> time = stackalloc float[_gates.Count];
        var best = float.PositiveInfinity;
        for (var i = 0; i < time.Length; i++)
        {
            time[i] = float.PositiveInfinity;
            foreach (var d in doors) time[i] = Math.Min(time[i], inbound ? by.TravelSeconds(_gates[i], d.Cell) : by.TravelSeconds(d.Cell, _gates[i]));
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

    /// <summary>Sends a car in from outside: it drives up to the gate. Its trip is timed from its arrival at the gate.</summary>
    private void EnterCity(int gate, int dest, int owner, byte kind, double now, in LotEnds ends) =>
        Join(gate, new Incoming(dest, owner, kind, ++_incomingSeed, now + ApproachSeconds, ends));

    private void Join(int gate, Incoming car)
    {
        if (!_incoming.TryGetValue(gate, out var q)) _incoming[gate] = q = new Queue<Incoming>();
        q.Enqueue(car);
    }

    /// <summary>Lets in who has driven up to a gate; call once a tick, after the vehicles have moved.</summary>
    public void AdmitFromOutside(double now)
    {
        while (_outgoing.TryPeek(out var left) && now - left.At > ApproachSeconds) _outgoing.Dequeue();
        foreach (var gate in _gates)
        {
            if (!_incoming.TryGetValue(gate, out var q) || q.Count == 0) continue;
            while (q.TryPeek(out var car) && car.ReadyAt <= now)
            {
                q.Dequeue();
                Spawn(gate, car.Dest, car.Owner, car.Kind, car.ReadyAt, car.Seed, car.Ends);
            }
        }
    }

    /// <summary>Which road networks lead outside, after the roads changed.</summary>
    private void GatesAfterRoadsChanged()
    {
        _outsideComps.Clear();
        foreach (var g in _gates) _outsideComps.Add(_components.Of(g));
    }

    private void DriveOff(Car c) => _outgoing.Enqueue(new Outgoing(c.Dest, c.Lane, c.Owner, c.Kind, c.Seed, _now));

    /// <summary>Cars on the road beyond the edge: driving up or driving away.</summary>
    public void SnapshotOutside(List<VehicleView> output, double now)
    {
        Span<float> tail = stackalloc float[RoadNetwork.MaxLanes];
        foreach (var (gate, q) in _incoming)
        {
            if (q.Count == 0 || !IsGate(gate)) continue;
            var lanes = LanesIn(gate);
            tail.Fill(-Gap);
            var n = 0;
            foreach (var car in q)
            {
                var lane = n++ % lanes;
                var natural = (float)Math.Max(0, car.ReadyAt - now) * ApproachSpeed;
                var distance = tail[lane] = Math.Max(natural, tail[lane] + Gap);
                if (distance > ApproachSeconds * ApproachSpeed) continue;
                output.Add(Beyond(gate, lane, distance, true, car.Owner, car.Kind, car.Seed, distance > natural ? 0 : ApproachSpeed));
            }
        }
        foreach (var car in _outgoing)
            if (IsGate(car.Gate)) output.Add(Beyond(car.Gate, car.Lane, (float)(now - car.At) * ApproachSpeed, false, car.Owner, car.Kind, car.Seed, ApproachSpeed));
    }

    private static VehicleView Beyond(int gate, int lane, float distance, bool inbound, int owner, byte kind, int seed, float speed)
    {
        var side = Edge.SideOf(gate);
        var c = Grid.FromIndex(gate);
        Int2 off = Dirs.Offsets[(int)side];
        var dir = inbound ? side.Opposite() : side;
        Int2 ahead = Dirs.Offsets[(int)dir];
        var lateral = 1.75f + lane * 3.5f;
        return new VehicleView
        {
            X = (c.X + 0.5f) * Grid.CellMeters + off.X * distance - ahead.Y * lateral, Z = (c.Y + 0.5f) * Grid.CellMeters + off.Y * distance + ahead.X * lateral,
            Dir = (byte)dir, Heading = (int)dir * MathF.PI / 2, Kind = kind, Seed = seed, Speed = speed, Tag = kind == VehicleKinds.Bus ? owner : -1,
        };
    }
}
