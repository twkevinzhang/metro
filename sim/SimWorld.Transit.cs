namespace OpenCity.Sim;

/// <summary>Trips that use both: a bus to the metro, from the metro, or at both ends.</summary>
public sealed partial class SimWorld
{
    /// <summary>A bus stop this close to a station (Manhattan cells) is its interchange.</summary>
    public const int TransferCells = 2;

    /// <summary>Stops and stations of a combined trip, in order; -1 where that end is on foot.</summary>
    internal readonly record struct TransitPlan(int BusIn1, int BusIn2, int Station1, int Station2, int BusOut1, int BusOut2);

    /// <summary>One way between a station and the far end of the trip; stops are -1 on foot.</summary>
    private readonly record struct Access(int Station, float Seconds, int StopA, int StopB);

    private readonly List<(int station, List<int> stops)> _interchanges = [];
    private readonly List<Access> _accessIn = [], _accessOut = [];
    private (int metro, int bus) _interchangeVersion = (-1, -1);

    /// <summary>Passengers handed from a bus to the metro or back since midnight.</summary>
    public int TransfersToday { get; private set; }

    /// <summary>Whether people can change between buses that stop here and the metro.</summary>
    public bool IsInterchange(Int2 stop)
    {
        foreach (var id in Metro.Served)
            if (Station(id) is { } s && s.Cell.ManhattanTo(stop) <= TransferCells) return true;
        return false;
    }

    /// <summary>Best door-to-door physics seconds for a trip that uses the metro and a bus at one or both ends, or +inf.</summary>
    private float TransitSeconds(int from, int to, out TransitPlan plan)
    {
        plan = default;
        if (Metro.Lines.Count == 0 || Buses.Lines.Count == 0) return float.PositiveInfinity;
        RefreshInterchanges();
        if (_interchanges.Count == 0) return float.PositiveInfinity;
        StopsNear(from, _nearFrom);
        StopsNear(to, _nearTo);
        if (_nearFrom.Count == 0 && _nearTo.Count == 0) return float.PositiveInfinity;
        FindAccess(from, _nearFrom, _accessIn, outbound: false);
        FindAccess(to, _nearTo, _accessOut, outbound: true);
        var best = float.PositiveInfinity;
        foreach (var o in _accessOut)
        foreach (var i in _accessIn)
        {
            if (i.Station == o.Station || (i.StopA < 0 && o.StopA < 0) || i.Seconds + o.Seconds >= best) continue;
            var total = i.Seconds + o.Seconds + Metro.Plan(i.Station, o.Station, out _);
            if (total >= best) continue;
            best = total;
            plan = new TransitPlan(i.StopA, i.StopB, i.Station, o.Station, o.StopA, o.StopB);
        }
        return best;
    }

    /// <summary>Quickest way on foot and quickest by bus between a cell and each station within reach.</summary>
    private void FindAccess(int cell, List<int> near, List<Access> into, bool outbound)
    {
        into.Clear();
        var c = Grid.FromIndex(cell);
        foreach (var id in Metro.Served)
            if (Buildings[id] is { } s && s.Cell.ManhattanTo(c) <= MetroNetwork.WalkRadiusCells) into.Add(new Access(id, WalkSeconds(cell, s), -1, -1));
        if (near.Count == 0) return;
        foreach (var (station, stops) in _interchanges)
        {
            var best = new Access(station, float.PositiveInfinity, -1, -1);
            foreach (var hub in stops)
            foreach (var stop in near)
            {
                var (a, b) = outbound ? (hub, stop) : (stop, hub);
                var t = Buses.Plan(a, b, Drive, out _) + WalkSeconds(hub, Buildings[station]!) + WalkSeconds(stop, cell);
                if (t < best.Seconds) best = new Access(station, t, a, b);
            }
            if (float.IsFinite(best.Seconds)) into.Add(best);
        }
    }

    private void StopsNear(int cell, List<int> into)
    {
        into.Clear();
        var c = Grid.FromIndex(cell);
        foreach (var stop in Buses.Stops.Keys)
            if (Grid.FromIndex(stop).ManhattanTo(c) <= BusNetwork.WalkRadiusCells) into.Add(stop);
    }

    private void RefreshInterchanges()
    {
        if (_interchangeVersion == (Metro.Version, Buses.Version)) return;
        _interchangeVersion = (Metro.Version, Buses.Version);
        _interchanges.Clear();
        foreach (var id in Metro.Served)
        {
            if (Station(id) is not { } s) continue;
            var stops = Buses.Stops.Keys.Where(c => Grid.FromIndex(c).ManhattanTo(s.Cell) <= TransferCells).ToList();
            if (stops.Count > 0) _interchanges.Add((id, stops));
        }
    }

    internal void StartTransitTrip(int token, int from, int to, TransitPlan plan, double now)
    {
        if (plan.BusIn1 < 0)
        {
            StartMetroTrip(token, from, to, plan.Station1, plan.Station2, now, plan);
            return;
        }
        var r = new BusRider { Token = token, DestStop = plan.BusIn2, DestCell = to, Start = now, Onward = plan };
        _walkToStop.Enqueue(r with { Line = plan.BusIn1 }, now + WalkSeconds(from, plan.BusIn1));
    }

    /// <summary>Off the bus at an interchange: walk over to the station. A station that has gone means driving on from the stop.</summary>
    private void ChangeToMetro(BusRider r, int stop, TransitPlan plan, double now)
    {
        if (Station(plan.Station1) is not { } s)
        {
            FallbackDrive(r, stop);
            return;
        }
        TransfersToday++;
        var m = new MetroRider { Token = r.Token, From = stop, DestStation = plan.Station2, DestCell = r.DestCell, Start = r.Start, Onward = plan.BusOut1 >= 0 ? plan : null };
        _walkToStation.Enqueue(m with { Line = s.Id }, now + WalkSeconds(stop, s));
    }

    /// <summary>Out of the last station with a bus still to catch. A stop that has gone means driving on from the station.</summary>
    private void ChangeToBus(MetroRider r, Building station, TransitPlan plan, double now)
    {
        if (!Buses.Stops.ContainsKey(plan.BusOut1))
        {
            MetroFallback(r, station.Id);
            return;
        }
        TransfersToday++;
        var b = new BusRider { Token = r.Token, DestStop = plan.BusOut2, DestCell = r.DestCell, Start = r.Start };
        _walkToStop.Enqueue(b with { Line = plan.BusOut1 }, now + WalkSeconds(plan.BusOut1, station));
    }
}
