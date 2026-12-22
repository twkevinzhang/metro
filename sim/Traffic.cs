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
/// The city's traffic. Every vehicle is a solid body driven by somebody (<see cref="SolidTraffic"/>), and its trip lasts until
/// it gets there: nobody is taken off the road for standing in a jam. Only while time leaps are trips estimated instead.
/// </summary>
public sealed partial class Traffic
{
    /// <summary>Metres from one waiting car to the next outside the gates.</summary>
    public const float Gap = 7.5f;
    private const int LinkSlots = Grid.CellCount * 4;

    public delegate void ArriveHandler(int owner, bool failed, float travelPhysicsSeconds);

    private readonly RoadNetwork _roads;
    private readonly SolidTraffic _streets;
    private readonly float[] _linkSpeedEma = new float[LinkSlots];

    public Traffic(RoadNetwork roads)
    {
        _roads = roads;
        Paths = new Pathfinder(roads, LinkSpeed);
        BusPaths = new Pathfinder(roads, link => roads.SpeedLimit(link) * (roads.BusLaneActive(link) ? Shared.BusLaneBoost : 1f));
        _streets = new SolidTraffic(roads, _linkSpeedEma, PathsFor) { Exits = Exits, OnArrive = Arrived, OnLost = c => OnArrive?.Invoke(c.Owner, true, (float)(_now - c.Started)) };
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
    /// <summary>Vehicles on the road, and those that cannot get on to it yet.</summary>
    public int Count => _streets.Cars.Count;
    public int PendingCount => _streets.Waiting;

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

    /// <summary>Puts a vehicle on the road as soon as there is room. Its trip is timed from <paramref name="start"/>, which may lie in the past; <paramref name="seed"/> keeps the looks of a car already seen.</summary>
    public void Spawn(int originCell, int destCell, int owner, byte kind, double start, int seed = 0)
    {
        if (originCell == destCell) OnArrive?.Invoke(owner, false, 0);
        else if (Leaping) Plan(Add(-1, originCell, destCell, owner, kind, start, seed), _now);
        else _streets.Send(originCell, destCell, kind, owner, start, seed);
    }

    private void Arrived(Car c)
    {
        if (!c.TurnedBack && Exits[c.Dest]) OnExit?.Invoke(c.Dest, c.Lane, c.Kind, c.Seed);
        OnArrive?.Invoke(c.Owner, c.TurnedBack, (float)(_now - c.Started));
    }

    public void Step(double now, float dt)
    {
        _now = now;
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
                if (_linkSpeedEma[link] > 0 && _load[link] == 0) _linkSpeedEma[link] += (_roads.SpeedLimit(link) - _linkSpeedEma[link]) * 0.5f;
        if (!Leaping || (_leapRefreshes = !_leapRefreshes)) Paths.Epoch++;
    }

    /// <summary>Call after roads change: vehicles on vanished links are lost, with their trip.</summary>
    public void OnRoadsChanged()
    {
        EndLeap();
        _streets.Rebuild();
    }

    /// <inheritdoc cref="SolidTraffic.FixedSignals"/>
    public bool FixedSignals { get => _streets.FixedSignals; set => _streets.FixedSignals = value; }
    /// <inheritdoc cref="SolidTraffic.SignalCycle"/>
    public double SignalCycle { get => _streets.SignalCycle; set => _streets.SignalCycle = value; }

    /// <summary>Whether whoever comes here in this direction has green.</summary>
    public bool IsGreen(int cell, int dir) => _streets.Light(cell, dir);

    /// <inheritdoc cref="SolidTraffic.StopLine"/>
    public float StopLine(int link) => _streets.StopLine(link);

    /// <inheritdoc cref="SolidTraffic.HasLot"/>
    public Func<int, int, byte, int, bool>? HasLot { get => _streets.HasLot; set => _streets.HasLot = value; }

    /// <inheritdoc cref="SolidTraffic.Stands"/>
    public bool Stands(int owner) => _streets.Stands(owner);

    /// <summary>Vehicles that stand in each other by more than a scrape.</summary>
    public int Overlaps(float scrape) => _streets.Overlaps(scrape);

    /// <summary>Drop every vehicle and pending trip without callbacks (used on load).</summary>
    public void Clear()
    {
        _streets.Remove(_ => true);
        ForgetTrips();
    }

    /// <summary>Remove every vehicle and pending trip whose owner matches, without callbacks.</summary>
    public void RemoveOwners(Predicate<int> match)
    {
        _streets.Remove(c => match(c.Owner));
        ForgetTrips(match);
    }

    /// <summary>Gives every vehicle bound for one of the cells a new destination, chosen from where it is and who owns it; -1 leaves it as it is. Call before <see cref="OnRoadsChanged"/>, which finds them their new way.</summary>
    public void Redirect(int[] dests, Func<int, int, int> pick) =>
        _streets.Redirect((c, at) => Array.IndexOf(dests, c.Dest) >= 0 ? pick(at, c.Owner) : -1);

    /// <summary>Owner and current cell of every vehicle of one kind that is on a road.</summary>
    public void Locate(byte kind, List<(int owner, int cell)> output)
    {
        output.Clear();
        foreach (var t in _trips)
            if (t.Kind == kind && t.Link >= 0) output.Add((t.Owner, Whereabouts(t)));
        foreach (var c in _streets.Cars)
            if (c.Kind == kind) output.Add((c.Owner, SolidTraffic.CellOf(c)));
    }

    public void Snapshot(List<VehicleView> output)
    {
        output.Clear();
        foreach (var c in _streets.Cars)
            output.Add(new VehicleView { X = c.X, Z = c.Y, Dir = (byte)RoadNetwork.LinkDir(SolidTraffic.LinkOf(c)), Heading = c.H, Kind = c.Kind, Seed = c.Seed, Speed = Math.Max(0, c.Forward), Tag = c.Owner });
    }

    /// <summary>A standing vehicle in the kerb lane of a link (used for buses waiting at a stop).</summary>
    public VehicleView ViewAt(int link, float pos, byte kind, int tag, int seed)
    {
        _roads.Place(link, pos, _roads.Lateral(link, _roads.LanesForward(link) - 1), out var x, out var z, out var heading);
        return new VehicleView { X = x, Z = z, Dir = (byte)RoadNetwork.LinkDir(link), Heading = heading, Kind = kind, Seed = seed, Speed = 0, Tag = tag };
    }

    /// <summary>Origin and destination cells of every vehicle currently on links leaving or entering a cell.</summary>
    public void FlowsThrough(int cell, List<(int origin, int dest)> output)
    {
        output.Clear();
        foreach (var c in _streets.Cars)
            if (SolidTraffic.LinkOf(c) is var link && (RoadNetwork.LinkFrom(link) == cell || RoadNetwork.LinkTo(link) == cell)) output.Add((c.Origin, c.Dest));
    }
}
