namespace OpenCity.Sim;

/// <summary>Plans trips that use both: a bus to the metro, from the metro, or at both ends.</summary>
internal sealed class TransferPlanner(StationMap stations, MetroNetwork metro, BusNetwork buses, Walk walk)
{
    private readonly List<(int station, List<int> stops)> _interchanges = [];
    private (int metro, int bus) _interchangeVersion = (-1, -1);

    public bool IsInterchange(Int2 stop)
    {
        if (buses.IsOutside(Grid.Index(stop))) return false;
        foreach (var id in metro.Served)
            if (stations.Station(id) is { } s && s.Cell.ManhattanTo(stop) <= TransitSystem.TransferCells) return true;
        return false;
    }

    /// <summary>Best door-to-door physics seconds for a trip that uses the metro and a bus at one or both ends, or +inf.</summary>
    public float Seconds(TripEnd from, TripEnd to, out RidePlan plan, bool atRush)
    {
        plan = default;
        if (metro.Lines.Count == 0 || buses.Lines.Count + buses.Coaches.Count == 0) return float.PositiveInfinity;
        RefreshInterchanges();
        if (_interchanges.Count == 0) return float.PositiveInfinity;
        if (from.Stops.Count == 0 && to.Stops.Count == 0) return float.PositiveInfinity;
        var into = from.AccessFor(outbound: false, atRush) ??= FindAccess(from, outbound: false, atRush);
        var outOf = to.AccessFor(outbound: true, atRush) ??= FindAccess(to, outbound: true, atRush);
        var best = float.PositiveInfinity;
        foreach (var o in outOf)
        foreach (var i in into)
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
    private List<Access> FindAccess(TripEnd at, bool outbound, bool atRush)
    {
        var into = new List<Access>();
        foreach (var (id, seconds) in at.Stations) into.Add(new Access(id, seconds, -1, -1));
        if (at.Stops.Count == 0) return into;
        foreach (var (station, stops) in _interchanges)
        {
            if (!stations.IsOpen(station)) continue;
            var there = stations.Stop(station)!.Value;
            var best = new Access(station, float.PositiveInfinity, -1, -1);
            foreach (var hub in stops)
            {
                var over = walk.Seconds(hub, there);
                float[]? times = null;
                var number = buses.NumberOf(hub);
                foreach (var (stop, its, seconds) in at.Stops)
                {
                    float ride;
                    if (outbound) ride = buses.SamePlace(hub, stop) ? float.PositiveInfinity : BusNetwork.Ride(buses.TimesTo(stop, atRush), number);
                    else if (times is null && (buses.SamePlace(stop, hub) || (times = buses.TimesTo(hub, atRush)) is null)) continue;
                    else ride = BusNetwork.Ride(times, its);
                    var t = ride + over + seconds;
                    if (t < best.Seconds) best = outbound ? new Access(station, t, hub, stop) : new Access(station, t, stop, hub);
                }
            }
            if (float.IsFinite(best.Seconds)) into.Add(best);
        }
        return into;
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
