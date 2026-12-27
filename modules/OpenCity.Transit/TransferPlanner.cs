namespace OpenCity.Sim;

/// <summary>Plans trips that use both: a bus to the metro, from the metro, or at both ends.</summary>
internal sealed class TransferPlanner(StationMap stations, MetroNetwork metro, BusNetwork buses, Walk walk)
{
    /// <summary>One way between a station and the far end of the trip; stops are -1 on foot.</summary>
    private readonly record struct Access(int Station, float Seconds, int StopA, int StopB);

    private readonly List<(int station, List<int> stops)> _interchanges = [];
    private readonly List<Access> _accessIn = [], _accessOut = [];
    private readonly List<int> _nearFrom = [], _nearTo = [];
    private (int metro, int bus) _interchangeVersion = (-1, -1);

    public bool IsInterchange(Int2 stop)
    {
        if (buses.IsOutside(Grid.Index(stop))) return false;
        foreach (var id in metro.Served)
            if (stations.Station(id) is { } s && s.Cell.ManhattanTo(stop) <= TransitSystem.TransferCells) return true;
        return false;
    }

    /// <summary>Best door-to-door physics seconds for a trip that uses the metro and a bus at one or both ends, or +inf.</summary>
    public float Seconds(Doorsteps from, Doorsteps to, out RidePlan plan, bool atRush)
    {
        plan = default;
        if (metro.Lines.Count == 0 || buses.Lines.Count + buses.Coaches.Count == 0) return float.PositiveInfinity;
        RefreshInterchanges();
        if (_interchanges.Count == 0) return float.PositiveInfinity;
        buses.StopsNear(from, _nearFrom);
        buses.StopsNear(to, _nearTo);
        if (_nearFrom.Count == 0 && _nearTo.Count == 0) return float.PositiveInfinity;
        FindAccess(from, _nearFrom, _accessIn, outbound: false, atRush);
        FindAccess(to, _nearTo, _accessOut, outbound: true, atRush);
        var best = float.PositiveInfinity;
        foreach (var o in _accessOut)
        foreach (var i in _accessIn)
        {
            if (i.Station == o.Station || (i.StopA < 0 && o.StopA < 0) || i.Seconds + o.Seconds >= best) continue;
            var total = i.Seconds + o.Seconds + metro.Plan(i.Station, o.Station, out _);
            if (total >= best) continue;
            best = total;
            plan = new RidePlan(i.StopA, i.StopB, i.Station, o.Station, o.StopA, o.StopB);
        }
        return best;
    }

    /// <summary>Quickest way on foot and quickest by bus between a door and each station within reach.</summary>
    private void FindAccess(Doorsteps at, List<int> near, List<Access> into, bool outbound, bool atRush)
    {
        into.Clear();
        foreach (var id in metro.Served)
            if (stations.OnFoot(at, id)) into.Add(new Access(id, walk.Seconds(at, stations.Stop(id)!.Value), -1, -1));
        if (near.Count == 0) return;
        foreach (var (station, stops) in _interchanges)
        {
            if (!stations.IsOpen(station)) continue;
            var there = stations.Stop(station)!.Value;
            var best = new Access(station, float.PositiveInfinity, -1, -1);
            foreach (var hub in stops)
            foreach (var stop in near)
            {
                var (a, b) = outbound ? (hub, stop) : (stop, hub);
                var t = buses.Plan(a, b, out _, atRush) + walk.Seconds(hub, there) + walk.Seconds(at, stop);
                if (t < best.Seconds) best = new Access(station, t, a, b);
            }
            if (float.IsFinite(best.Seconds)) into.Add(best);
        }
    }

    private void RefreshInterchanges()
    {
        if (_interchangeVersion == (metro.Version, buses.Version)) return;
        _interchangeVersion = (metro.Version, buses.Version);
        _interchanges.Clear();
        foreach (var id in metro.Served)
        {
            if (stations.Station(id) is not { } s) continue;
            var stops = buses.Stops.Keys.Where(c => !buses.IsOutside(c) && Grid.FromIndex(c).ManhattanTo(s.Cell) <= TransitSystem.TransferCells).ToList();
            if (stops.Count > 0) _interchanges.Add((id, stops));
        }
    }
}
