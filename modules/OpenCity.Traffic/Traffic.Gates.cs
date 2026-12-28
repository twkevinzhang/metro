namespace OpenCity.Sim;

/// <summary>
/// Ways in and out of the map: the two ends of the highway, and every two-way road the player takes to the edge.
/// Cars drive up to a gate off the map; a gate of the player's own lets only so many in, and the rest wait outside.
/// </summary>
public sealed partial class Traffic
{
    public const int GateCarsPerLaneMinute = 2;
    /// <summary>Physics seconds a car is seen on the road beyond the edge, driving up to the gate or away from it.</summary>
    public const float ApproachSeconds = Shared.ApproachSeconds;
    private const float ApproachSpeed = RoadNetwork.HighwaySpeed;
    /// <summary>Gates whose trip takes at most this much longer than the quickest share the traffic with it.</summary>
    private const float GateTie = 1.2f;
    private const int GateTicks = SimClock.TicksPerGameMinute / GateCarsPerLaneMinute;

    private readonly record struct Incoming(int Dest, int Owner, byte Kind, int Seed, double ReadyAt, LotEnds Ends);
    private readonly record struct Outgoing(int Gate, int Lane, int Owner, byte Kind, int Seed, double At);

    private readonly List<int> _gates = [];
    private readonly HashSet<int> _outsideComps = [];
    private readonly Dictionary<int, Queue<Incoming>> _incoming = [];
    private readonly Queue<Outgoing> _outgoing = new();
    private int _incomingSeed;

    /// <summary>The ends of the highway, or -1. They belong to the map: they let everyone through.</summary>
    public int HighwayEnd { get; set; } = -1;
    public int HighwayEnd2 { get; set; } = -1;

    /// <summary>Road cells that lead outside: the highway's ends first.</summary>
    public IReadOnlyList<int> Gates => _gates;

    public bool IsGate(int cell) => cell >= 0 && _gates.Contains(cell);

    private bool IsFixedGate(int cell) => cell >= 0 && (cell == HighwayEnd || cell == HighwayEnd2);

    /// <summary>Cars standing outside the player's gates, waiting to be let in.</summary>
    public int QueuedOutside(double now) =>
        _incoming.Where(g => !IsFixedGate(g.Key)).Sum(g => g.Value.Count(c => c.ReadyAt <= now));

    /// <summary>Whether a road network leads outside.</summary>
    public bool LeadsOutside(int component) => component >= 0 && _outsideComps.Contains(component);

    /// <summary>
    /// One gate for every stretch of road along an edge that a street runs into: the cell in the middle of those streets.
    /// A road that only follows the edge has none.
    /// </summary>
    private void FindGates()
    {
        _gates.Clear();
        if (HighwayEnd >= 0) _gates.Add(HighwayEnd);
        if (HighwayEnd2 >= 0) _gates.Add(HighwayEnd2);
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
                if (_roads.Lanes[cell] == 0 || _roads.Highway[cell])
                {
                    Close();
                    continue;
                }
                var inner = RoadNetwork.LinkId(cell, (side + 2) & 3);
                // in the corners the next cell inward lies on the edge itself
                if (k is > 0 and < Grid.Size - 1 && _roads.LinkExists(inner) && _roads.LinkExists(RoadNetwork.LinkId(_roads.LinkTo(inner), side))) run.Add(cell);
            }
            Close();
        }
        for (var i = 0; i < Exits.Length; i++) Exits[i] = false;
        foreach (var g in _gates) Exits[g] = true;

        void Close()
        {
            if (run.Count > 0 && !_gates.Contains(run[run.Count / 2])) _gates.Add(run[run.Count / 2]);
            run.Clear();
        }
    }

    private int LanesIn(int gate) => _roads.LanesForward(RoadNetwork.LinkId(gate, (int)Edge.SideOf(gate).Opposite()));

    /// <summary>How long a car driving up now would stand outside, in physics seconds.</summary>
    public float GateWait(int gate) =>
        IsFixedGate(gate) || !_incoming.TryGetValue(gate, out var q) ? 0
            : q.Count / (float)(GateCarsPerLaneMinute * LanesIn(gate)) * 60 / (float)SimClock.CalendarPerPhysics;

    /// <summary>The gate with the quickest drive to (inbound) or from a cell, the wait outside included; near ties are shared out by who asks. -1 when no gate can be reached.</summary>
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
            foreach (var d in doors) time[i] = Math.Min(time[i], inbound ? by.TravelSeconds(_gates[i], d.Cell) + GateWait(_gates[i]) : by.TravelSeconds(d.Cell, _gates[i]));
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
    private void EnterCity(int gate, int dest, int owner, byte kind, double now, in LotEnds ends) =>
        Join(gate, new Incoming(dest, owner, kind, ++_incomingSeed, now + ApproachSeconds, ends));

    private void Join(int gate, Incoming car)
    {
        if (!_incoming.TryGetValue(gate, out var q)) _incoming[gate] = q = new Queue<Incoming>();
        q.Enqueue(car);
    }

    /// <summary>Lets in who has waited long enough; call once a tick, after the vehicles have moved.</summary>
    public void AdmitFromOutside(long tick, double now)
    {
        while (_outgoing.TryPeek(out var left) && now - left.At > ApproachSeconds) _outgoing.Dequeue();
        foreach (var gate in _gates)
        {
            if (!_incoming.TryGetValue(gate, out var q) || q.Count == 0) continue;
            var room = IsFixedGate(gate) ? int.MaxValue : tick % GateTicks == 0 ? LanesIn(gate) : 0;
            while (room > 0 && q.TryPeek(out var car) && car.ReadyAt <= now)
            {
                q.Dequeue();
                Spawn(gate, car.Dest, car.Owner, car.Kind, car.ReadyAt, car.Seed, car.Ends);
                room--;
            }
        }
    }

    /// <summary>Finds the gates after the roads changed; whoever was heading for or waiting at one that is gone takes another, or gives up.</summary>
    private void GatesAfterRoadsChanged(int[] before)
    {
        _outsideComps.Clear();
        foreach (var g in _gates) _outsideComps.Add(_components.Of(g));
        var gone = before.Where(g => !_gates.Contains(g)).ToArray();
        if (gone.Length == 0) return;
        _streets.Redirect((c, at) => Array.IndexOf(gone, c.Dest) >= 0 ? GateFor(at, c.Owner, inbound: false) : -1);
        foreach (var g in gone)
        {
            if (!_incoming.Remove(g, out var q)) continue;
            foreach (var car in q)
                if (GateFor(car.Dest, car.Owner, inbound: true) is >= 0 and var other) Join(other, car);
                else Report(car.Owner, TripOutcome.GateClosed, 0);
        }
    }

    private void DriveOff(Car c) => _outgoing.Enqueue(new Outgoing(c.Dest, c.Lane, c.Owner, c.Kind, c.Seed, _now));

    /// <summary>Cars on the road beyond the edge: driving up, standing in the queue, or driving away.</summary>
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
