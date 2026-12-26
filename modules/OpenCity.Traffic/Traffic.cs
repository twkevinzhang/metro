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
    /// <summary>Height above the ground, and how steeply it climbs, in radians: the highway rises over a street at an interchange, and ramps lead up to the deck.</summary>
    public float Y, Pitch;
    /// <summary>Owner id from the traffic model; for buses the world replaces it with the line colour.</summary>
    public int Tag;
}

/// <summary>
/// The city's traffic. Every vehicle is driven on its own by somebody (<see cref="SolidTraffic"/>), and its trip lasts until
/// it gets there: nobody is taken off the road for standing in a jam. Only while time leaps are trips estimated instead.
/// </summary>
public sealed partial class Traffic
{
    /// <summary>Metres from one waiting car to the next outside the gates.</summary>
    public const float Gap = 7.5f;
    private const int LinkSlots = RoadNetwork.LinkCount;

    public delegate void ArriveHandler(int owner, bool failed, float travelPhysicsSeconds);

    private readonly RoadNetwork _roads;
    private readonly RoadComponents _components;
    private readonly Action<TripResult> _report;
    private readonly SolidTraffic _streets;
    private readonly float[] _linkSpeedEma = new float[LinkSlots];

    /// <param name="components">Brought up to date by whoever changes the roads, before <see cref="OnRoadsChanged"/>.</param>
    /// <param name="report">Told how each trip ended, at the very moment it does: whoever is sent out in answer may still set off within the same step.</param>
    public Traffic(RoadNetwork roads, RoadComponents components, Action<TripResult> report)
    {
        (_roads, _components, _report) = (roads, components, report);
        Paths = new Pathfinder(roads, LinkSpeed);
        BusPaths = new Pathfinder(roads, link => roads.SpeedLimit(link) * (roads.BusLaneActive(link) ? Shared.BusLaneBoost : 1f));
        EmergencyPaths = new Pathfinder(roads, LinkSpeed, passesClosed: true);
        _streets = new SolidTraffic(roads, _linkSpeedEma, PathsFor) { Exits = Exits, OnArrive = Arrived, OnLost = c => Report(c.Owner, c.Lost, (float)(_now - c.Started)) };
    }

    public Pathfinder Paths { get; }
    /// <summary>
    /// Buses keep a fixed route: shortest by speed limit, preferring bus lanes, whatever the congestion.
    /// Following the cars' fastest path would pull them off their bus lanes into the side streets at rush hour.
    /// </summary>
    public Pathfinder BusPaths { get; }

    /// <summary>The fire engine and the ambulance are let through where the road is closed.</summary>
    public Pathfinder EmergencyPaths { get; }

    /// <summary>How long everybody's drives take, and those of buses.</summary>
    public ITravelTimes Drives => Paths;
    public ITravelTimes Buses => BusPaths;

    private Pathfinder PathsFor(byte kind) => kind switch
    {
        VehicleKinds.Bus => BusPaths,
        VehicleKinds.FireEngine or VehicleKinds.Ambulance => EmergencyPaths,
        _ => Paths,
    };

    /// <summary>
    /// Closes these roads, and opens all others. Whoever drives there may leave, and whoever was bound for them turns back.
    /// While time leaps, trips find their way anew at the next junction.
    /// </summary>
    public void SetClosed(IReadOnlyCollection<int> cells)
    {
        var was = 0;
        foreach (var closed in _roads.Closed)
            if (closed) was++;
        if (was == cells.Count && cells.All(c => _roads.Closed[c])) return;
        Array.Clear(_roads.Closed);
        foreach (var c in cells) _roads.Closed[c] = true;
        SpeedsChanged();
        BusPaths.Epoch++;
        if (!Leaping) _streets.Rebuild();
    }

    /// <summary>Has the quickest ways worked out afresh.</summary>
    private void SpeedsChanged()
    {
        Paths.Epoch++;
        EmergencyPaths.Epoch++;
    }

    /// <summary>For tests: hears of the trips in place of the city.</summary>
    internal ArriveHandler? OnArrive { get; set; }
    /// <summary>Cells where an arriving vehicle drives on off the map.</summary>
    internal readonly bool[] Exits = new bool[RoadNetwork.NodeCount];
    /// <summary>Vehicles on the road, and those that cannot get on to it yet.</summary>
    public int Count => _streets.Cars.Count;
    /// <summary>Journeys under way, whether they are driven or, while time leaps, only reckoned.</summary>
    public int UnderWay => Leaping ? _trips.Count : _streets.Cars.Count;
    public int PendingCount => _streets.Waiting;
    /// <summary>For tests: the vehicles themselves.</summary>
    internal IReadOnlyList<Car> Cars => _streets.Cars;

    public float LinkSpeed(int link)
    {
        var e = _linkSpeedEma[link];
        return e > 0 ? e : _roads.SpeedLimit(link);
    }

    /// <summary>For tests: how fast cars have been going here of late, in metres per second.</summary>
    internal void SetLinkSpeed(int link, float speed) => _linkSpeedEma[link] = speed;

    /// <summary>0 = free flow, 1 = standstill.</summary>
    public float Congestion(int link)
    {
        if (!_roads.LinkExists(link)) return 0;
        return Math.Clamp(1 - LinkSpeed(link) / _roads.SpeedLimit(link), 0, 1);
    }

    /// <summary>
    /// Puts a vehicle on the road, or on its way to a gate. A trip that ends where it starts, or that no road leads to,
    /// is reported within this very call.
    /// </summary>
    public void Send(in TripRequest trip, double now)
    {
        if (trip.FromOutside) EnterCity(trip.From, trip.To, trip.Owner.Number, trip.Kind, now, trip.DepotCell);
        else Spawn(trip.From, trip.To, trip.Owner.Number, trip.Kind, now, depotCell: trip.DepotCell, leaves: trip.ToOutside);
    }

    /// <summary>Puts a vehicle on the road as soon as there is room. Its trip is timed from <paramref name="start"/>, which may lie in the past; <paramref name="seed"/> keeps the looks of a car already seen.</summary>
    internal void Spawn(int originCell, int destCell, int owner, byte kind, double start, int seed = 0, int depotCell = -1, bool leaves = false)
    {
        if (originCell == destCell) Report(owner, TripOutcome.Arrived, 0);
        else if (Leaping) Plan(Add(-1, originCell, destCell, owner, kind, start, seed, depotCell, leaves), _now);
        else _streets.Send(originCell, destCell, kind, owner, start, seed, depotCell, leaves);
    }

    private void Report(int owner, TripOutcome outcome, float seconds)
    {
        if (OnArrive is { } told) told(owner, outcome != TripOutcome.Arrived, seconds);
        else _report(new TripResult(TripOwner.Of(owner), outcome, seconds));
    }

    private void Arrived(Car c)
    {
        if (!c.TurnedBack && Exits[c.Dest]) DriveOff(c);
        Report(c.Owner, c.TurnedBack ? TripOutcome.TurnedBack : TripOutcome.Arrived, (float)(_now - c.Started));
    }

    /// <summary>Somebody on foot comes to a crosswalk between two junctions: cars wait until they are across, unless it is their turn.</summary>
    /// <param name="across">The physics second they will be on the other side.</param>
    public void LetAcross(int cell, double now, double across) => _streets.Crosswalks.Let(cell, now, across);

    /// <summary>Whether the cars wait at such a crosswalk for as long as somebody needs to get across.</summary>
    public bool LetsAcross(int cell, double seconds) => _streets.Crosswalks.Lets(cell, seconds);

    public void Step(double now, float dt)
    {
        _now = _streets.Crosswalks.Now = now;
        if (Leaping)
        {
            StepLeap();
            return;
        }
        for (var n = (int)MathF.Round(dt / SolidTraffic.StepSeconds); n > 0; n--) _streets.Step();
    }

    /// <summary>Let idle links recover toward free-flow speed and bump the routing epoch.</summary>
    public void RefreshCongestion()
    {
        if (!Leaping) _streets.Refresh();
        else
            for (var link = 0; link < LinkSlots; link++)
                if (_linkSpeedEma[link] > 0 && _load[link] == 0) _linkSpeedEma[link] += (_roads.SpeedLimit(link) - _linkSpeedEma[link]) * SolidTraffic.Recovery;
        SpeedsChanged();
    }

    /// <summary>Call after roads change: whoever makes for a gate that is gone takes another, and vehicles on vanished links are lost, with their trip.</summary>
    public void OnRoadsChanged()
    {
        var gates = _gates.ToArray();
        FindGates();
        GatesAfterRoadsChanged(gates);
        EndLeap();
        _streets.Rebuild();
    }

    /// <inheritdoc cref="SolidTraffic.FixedSignals"/>
    public bool FixedSignals { get => _streets.FixedSignals; set => _streets.FixedSignals = value; }
    /// <inheritdoc cref="SolidTraffic.SignalCycle"/>
    public double SignalCycle { get => _streets.SignalCycle; set => _streets.SignalCycle = value; }
    /// <inheritdoc cref="SolidTraffic.GivesUpAfter"/>
    public float GivesUpAfter { get => _streets.GivesUpAfter; set => _streets.GivesUpAfter = value; }
    /// <inheritdoc cref="SolidTraffic.FollowSeconds"/>
    public float FollowSeconds { get => _streets.FollowSeconds; set => _streets.FollowSeconds = value; }
    /// <inheritdoc cref="SolidTraffic.GaveUp"/>
    public IReadOnlyList<int> GaveUp => _streets.GaveUp;

    /// <summary>Whether whoever comes here in this direction has green.</summary>
    public bool IsGreen(int cell, int dir) => _streets.Light(cell, dir);

    /// <inheritdoc cref="Arterials.Roads"/>
    public List<(Dir4 Way, IReadOnlyList<int> Road)> ArterialRoads() => _streets.ArterialRoads();

    /// <inheritdoc cref="SolidTraffic.NextGreen"/>
    internal double NextGreen(int cell, int dir, double t) => _streets.NextGreen(cell, dir, t);

    /// <inheritdoc cref="SolidTraffic.LightAt"/>
    public float LightAt(int link) => _streets.LightAt(link);

    /// <summary>Says what stands on a cell from now on.</summary>
    public void SetLot(int cell, LotKind lot) => _streets.Lots[cell] = lot;

    /// <inheritdoc cref="SolidTraffic.Stands"/>
    public bool Stands(int owner) => _streets.Stands(owner);

    /// <summary>Vehicles that stand in each other by more than a scrape.</summary>
    public int Overlaps(float scrape) => _streets.Overlaps(scrape);

    /// <summary>
    /// Takes these owners' vehicles off the road, or out of the queue for it, without a report. Owners who go together must be
    /// named together: one at a time leaves the trips of a leap in another order.
    /// </summary>
    public void Recall(IReadOnlySet<TripOwner> owners) => RemoveOwners(owners.Select(o => o.Number).ToHashSet().Contains);

    /// <summary>The same by <see cref="TripOwner.Number"/>.</summary>
    internal void RemoveOwners(Predicate<int> match)
    {
        _streets.Remove(c => match(c.Owner));
        ForgetTrips(match);
    }

    /// <summary>
    /// These owners' journeys are called off. A vehicle on the road goes back to where it set out from, turning round in the street
    /// as soon as it can; one that has not got on to a road yet never does.
    /// </summary>
    /// <returns>The owners whose vehicles never got going, of whom nothing more will be heard.</returns>
    public List<TripOwner> SendBack(IReadOnlyCollection<TripOwner> owners)
    {
        var called = owners.Select(o => o.Number).ToHashSet();
        var never = new List<int>();
        // waiting outside the map
        foreach (var queue in _incoming.Values)
            for (var n = queue.Count; n > 0; n--)
            {
                var car = queue.Dequeue();
                if (called.Contains(car.Owner)) never.Add(car.Owner);
                else queue.Enqueue(car);
            }
        never.AddRange(_trips.Where(t => called.Contains(t.Owner)).Select(t => t.Owner));
        ForgetTrips(called.Contains);
        _streets.CallBack(called, (at, owner) => GateFor(at, owner, inbound: false), never);
        return never.Select(TripOwner.Of).ToList();
    }

    /// <summary>In <see cref="Redirect(IReadOnlyCollection{int}, IReadOnlyDictionary{TripOwner, int})"/>: out of town by whichever gate is quickest from where it is.</summary>
    public const int NearestGate = -2;

    /// <summary>
    /// Gives these owners' vehicles a new destination, or <see cref="NearestGate"/>, if they are bound for one of the cells;
    /// -1 leaves one as it is. Estimated trips keep theirs.
    /// </summary>
    public void Redirect(IReadOnlyCollection<int> dests, IReadOnlyDictionary<TripOwner, int> to)
    {
        Redirect(dests.ToArray(), (at, owner) => !to.TryGetValue(TripOwner.Of(owner), out var cell) ? -1 : cell == NearestGate ? GateFor(at, owner, inbound: false) : cell);
        // called home before it pulled out: it would wait there for ever, with everybody behind it
        var home = _streets.Parked.Where(c => c.Origin == c.Dest).Select(c => c.Owner).ToHashSet();
        if (home.Count == 0) return;
        _streets.Remove(c => home.Contains(c.Owner));
        foreach (var owner in home) Report(owner, TripOutcome.Arrived, 0);
    }

    /// <summary>Gives every vehicle bound for one of the cells a new destination, chosen from where it is and who owns it; -1 leaves it as it is. Comes before the streets are rebuilt, which finds them their new way.</summary>
    private void Redirect(int[] dests, Func<int, int, int> pick) =>
        _streets.Redirect((c, at) => Array.IndexOf(dests, c.Dest) >= 0 ? pick(at, c.Owner) : -1);

    /// <summary>Owner and current cell of every vehicle of one kind that is on a road.</summary>
    public void Locate(byte kind, List<(int owner, int cell)> output)
    {
        output.Clear();
        foreach (var t in _trips)
            if (t.Kind == kind && t.Link >= 0) output.Add((t.Owner, RoadNetwork.CellOf(Whereabouts(t))));
        foreach (var c in _streets.Cars)
            if (c.Kind == kind) output.Add((c.Owner, RoadNetwork.CellOf(_streets.NodeOf(c))));
    }

    public void Snapshot(List<VehicleView> output)
    {
        output.Clear();
        foreach (var c in _streets.Cars)
        {
            var link = SolidTraffic.LinkOf(c);
            var v = new VehicleView { X = c.X, Z = c.Y, Dir = (byte)_roads.Way(link), Heading = c.H, Kind = c.Kind, Seed = c.Seed, Speed = Math.Max(0, c.Forward), Tag = c.Owner };
            if (_roads.Rises(link))
            {
                // between the two axles
                float dx = c.C * c.HalfL, dz = c.S * c.HalfL, rear = _roads.Height(link, c.X - dx, c.Y - dz), front = _roads.Height(link, c.X + dx, c.Y + dz);
                (v.Y, v.Pitch) = ((rear + front) / 2, MathF.Atan2(front - rear, 2 * c.HalfL));
            }
            output.Add(v);
        }
    }

    /// <summary>A standing vehicle in the kerb lane of a link (used for buses waiting at a stop).</summary>
    public VehicleView ViewAt(int link, float pos, byte kind, int tag, int seed)
    {
        _roads.Place(link, pos, _roads.Lateral(link, _roads.LanesForward(link) - 1, pos), out var x, out var z, out var heading);
        return new VehicleView { X = x, Z = z, Dir = (byte)_roads.Way(link), Heading = heading, Kind = kind, Seed = seed, Speed = 0, Tag = tag };
    }

    /// <summary>Origin and destination cells of every vehicle currently on links leaving or entering a cell.</summary>
    public void FlowsThrough(int cell, List<(int origin, int dest)> output)
    {
        output.Clear();
        foreach (var c in _streets.Cars)
            if (SolidTraffic.LinkOf(c) is var link && (RoadNetwork.LinkFrom(link) == cell || _roads.LinkTo(link) == cell)) output.Add((c.Origin, c.Dest));
    }
}
