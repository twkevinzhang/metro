namespace OpenCity.Sim;

/// <summary>The quickest ride of each kind between two places, in physics seconds door to door; +inf where there is none.</summary>
public readonly record struct TransitQuote(float Metro, RidePlan ByMetro, float Bus, RidePlan ByBus, float Both, RidePlan ByBoth)
{
    /// <summary>What the fares come to, in dollars.</summary>
    public int MetroFares => MetroNetwork.Fare;
    public int BusFares { get; init; }
    public int BothFares { get; init; }
}

/// <summary>
/// Buses, the metro, and the passengers who change between them. The city's clock drives <see cref="Metro"/> and <see cref="Buses"/>
/// one after the other; whatever they need done elsewhere goes to the one receiver given here.
/// </summary>
public sealed partial class TransitSystem
{
    /// <summary>A bus stop this close to a station (Manhattan cells) is its interchange.</summary>
    public const int TransferCells = 2;

    private readonly StationMap _stations;
    private readonly Walk _onFoot;
    private readonly TransferPlanner _transfers;
    private readonly Action<TransitEvent> _report;

    /// <param name="feet">How long people take to the stops and from there; null for as the crow flies.</param>
    /// <param name="gates">The road cells that lead out of the map; null where there are none.</param>
    public TransitSystem(RoadNetwork roads, IBuildings buildings, Action<TransitEvent> report, IFootways? feet = null, Func<IReadOnlyList<int>>? gates = null)
    {
        _onFoot = new Walk(feet);
        _report = report;
        _stations = new StationMap(buildings, feet);
        Metro = new MetroService(roads, buildings, _stations, _onFoot, Pass);
        Buses = new BusService(roads, buildings, _onFoot, Pass, gates);
        _transfers = new TransferPlanner(_stations, Metro.Network, Buses.Network, _onFoot);
    }

    public BusService Buses { get; }
    public MetroService Metro { get; }

    /// <summary>Whether people can change between buses that stop here and the metro.</summary>
    public bool IsInterchange(Int2 stop) => _transfers.IsInterchange(stop);

    /// <summary>Finds everybody who is on foot to, from or between rides right now.</summary>
    public void Walkers(List<OnFoot> into)
    {
        into.Clear();
        Buses.Walkers(into);
        Metro.Walkers(into);
    }

    /// <param name="atRush">By the buses of the rush hours, for those who ask about their way to work; otherwise by those that run now.</param>
    public TransitQuote Quote(Doorsteps from, Doorsteps to, bool atRush = false)
    {
        TripEnd start = EndOf(from, _from), end = EndOf(to, _to);
        var metro = Metro.Seconds(start, end, out var byMetro);
        var bus = Buses.Seconds(start, end, out var byBus, atRush);
        var both = _transfers.Seconds(start, end, out var byBoth, atRush);
        return new(metro, byMetro, bus, byBus, both, byBoth)
        {
            BusFares = float.IsFinite(bus) ? BusFares(byBus, atRush) : 0,
            BothFares = float.IsFinite(both) ? MetroNetwork.Fare + BusFares(byBoth, atRush) : 0,
        };
    }

    private int BusFares(RidePlan plan, bool atRush) => BusNetwork.Fare * (Rides(plan.BusIn1, plan.BusIn2, atRush) + Rides(plan.BusOut1, plan.BusOut2, atRush));

    private int Rides(int from, int to, bool atRush) => from < 0 || to < 0 ? 0 : Buses.Network.Boardings(from, to, atRush);

    /// <summary>Finds everywhere that one ride from this door, changes between lines of its kind included, lets people off, the soonest reached first.</summary>
    /// <param name="atRush">See <see cref="Quote"/>.</param>
    public void RidesFrom(Doorsteps door, List<RideEnd> into, bool atRush = false)
    {
        into.Clear();
        Metro.RidesFrom(door, into);
        Buses.RidesFrom(door, into, atRush);
        into.Sort((a, b) => (a.Seconds, a.Cell.X, a.Cell.Y, a.Reach).CompareTo((b.Seconds, b.Cell.X, b.Cell.Y, b.Reach)));
    }

    /// <summary>Finds the stations and the bus stops one can walk to from this door that something runs from: buildings and road cells.</summary>
    public void StopsNear(Doorsteps door, List<int> stations, List<int> stops)
    {
        stations.Clear();
        stops.Clear();
        if (door.Count == 0) return;
        foreach (var id in Metro.Network.Served)
            if (_stations.OnFoot(door, id) && float.IsFinite(_onFoot.Seconds(door, _stations.Stop(id)!.Value))) stations.Add(id);
        Buses.Network.StopsNear(door, stops);
        stops.RemoveAll(stop => !float.IsFinite(_onFoot.Seconds(door, stop)) || !Buses.Network.Lines.Concat(Buses.Network.Coaches).Any(l => !l.Broken && l.Stops.Contains(stop)));
    }

    /// <summary>A passenger sets out. Exactly one <see cref="RideArrived"/> or <see cref="Stranded"/> will follow.</summary>
    /// <param name="before">Physics seconds they have been on the way already.</param>
    public void Board(int token, Doorsteps from, Doorsteps to, RidePlan plan, double now, float before = 0)
    {
        if (plan.BusIn1 < 0)
        {
            Metro.SetOut(new MetroRider { Token = token, From = from, DestStation = plan.Station2, Dest = to, Start = now - before, Onward = AfterMetro(plan) }, plan.Station1, now);
            return;
        }
        var (walk, door, _) = _onFoot.SetOut(from, plan.BusIn1, now);
        Buses.SetOut(new BusRider { Token = token, DestStop = plan.BusIn2, Dest = to, Start = now - before, Onward = plan.Station1 >= 0 ? plan : null, FootFrom = new(WalkEndKind.Door, door.Cell, door.Side), FootLeft = now }, plan.BusIn1, now + walk);
    }

    private static RidePlan? AfterMetro(RidePlan plan) => plan.BusOut1 >= 0 ? plan : null;

    private void Pass(TransitEvent e)
    {
        switch (e)
        {
            case ToMetro change: ChangeToMetro(change); break;
            case ToBus change: ChangeToBus(change); break;
            default: _report(e); break;
        }
    }

    /// <summary>Off the bus at an interchange: walk over to the station. A station that has gone means driving on from the stop.</summary>
    private void ChangeToMetro(ToMetro c)
    {
        if (_stations.Station(c.Plan.Station1) is not { } s)
        {
            _report(new Stranded(c.Token, c.Stop, c.To.Cell, c.Start));
            return;
        }
        Buses.TransfersToday++;
        Metro.SetOut(new MetroRider { Token = c.Token, From = c.Stop, DestStation = c.Plan.Station2, Dest = c.To, Start = c.Start, Onward = AfterMetro(c.Plan), FromStop = true }, s.Id, c.Now);
    }

    /// <summary>A stop that has gone means driving on from the station.</summary>
    private void ChangeToBus(ToBus c)
    {
        if (!Buses.Network.Stops.ContainsKey(c.Plan.BusOut1))
        {
            _report(new Stranded(c.Token, c.DriveFrom, c.To.Cell, c.Start));
            return;
        }
        Buses.TransfersToday++;
        var (walk, from, _) = _onFoot.SetOut(_stations.Stop(c.Station)!.Value, c.Plan.BusOut1, WalkEndKind.Stop, c.Now);
        Buses.SetOut(new BusRider { Token = c.Token, DestStop = c.Plan.BusOut2, Dest = c.To, Start = c.Start, FootFrom = from, FootLeft = c.Now }, c.Plan.BusOut1, c.Now + walk);
    }
}
