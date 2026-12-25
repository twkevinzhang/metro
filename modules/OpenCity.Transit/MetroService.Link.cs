namespace OpenCity.Sim;

/// <summary>Stations that are put on a line as they are built.</summary>
public sealed partial class MetroService
{
    /// <summary>What a line becomes with a station at the cell, and what the tunnels and trains for that take.</summary>
    /// <param name="lineId">The line to put it on, or -1 for a new one.</param>
    /// <param name="from">The station a new line begins at, or -1 when this is to be its first.</param>
    /// <param name="station">The station at the cell, or -1 when it is still to be built.</param>
    public StopPlan PlanStop(int lineId, int from, Int2 cell, int station)
    {
        var at = Grid.Index(cell);
        if (lineId < 0)
        {
            if (Network.Lines.Count >= MetroNetwork.MaxLines) return StopPlan.No(LinkRefusal.LinesFull);
            if (_stations.Station(from) is not { } first) return new(LinkRefusal.None, [at], false, new(0, 0, 0));
            if (first.Cell == cell) return StopPlan.No(LinkRefusal.OnThisLine);
            var dug = NewCells(first.Id, station, cell);
            var daily = dug * MetroNetwork.TunnelUpkeepPerCell + MetroNetwork.DefaultTrains * MetroNetwork.TrainUpkeep;
            return Planned([Grid.Index(first.Cell), at], false, dug, MetroNetwork.DefaultTrains * MetroNetwork.TrainCost, daily, [first.Id, station]);
        }
        if (Network.Line(lineId) is not { } line) return StopPlan.No(LinkRefusal.NoLine);
        var idAt = new Dictionary<int, int>();
        foreach (var id in line.Stations) idAt[Grid.Index(_stations.Cell(id))] = id;
        var hop = idAt.ContainsKey(at) ? -1 : HopUnder(line, cell);
        var goesOn = (!_stations.IsPortal(line.Stations[0]), !_stations.IsPortal(line.Stations[^1]));
        if (StopOrder.With([.. line.Stations.Select(id => Grid.Index(_stations.Cell(id)))], line.Loop, at, hop, goesOn) is not { } with)
            return StopPlan.No(LinkRefusal.OnThisLine);
        long cells = 0;
        // on the way the tunnel is there already; otherwise only the hops to and from the stop can be new
        if (hop < 0)
            foreach (var (a, b) in StopOrder.Hops(with.Stops, with.Loop))
                if (a == at || b == at) cells += NewCells(idAt[a == at ? b : a], station, cell);
        return Planned(with.Stops, with.Loop, cells, 0, cells * MetroNetwork.TunnelUpkeepPerCell, [station]);

        StopPlan Planned(List<int> stops, bool loop, long tunnel, long trains, long daily, int[] ids)
        {
            var idle = ids.Count(id => id >= 0 && !Network.Served.Contains(id)) + (station < 0 ? 1 : 0);
            var even = (int)Math.Ceiling((daily + (long)idle * MetroNetwork.StationUpkeep) / (double)MetroNetwork.Fare);
            return new(LinkRefusal.None, stops, loop, new(tunnel * MetroNetwork.LineCostPerCell + trains, daily, even));
        }
    }

    /// <summary>Cells to dig from a station to one that stands at the cell or is still to; none where some line runs that way already.</summary>
    private long NewCells(int other, int station, Int2 cell)
    {
        var there = station >= 0 ? Network.Connected(other, station) : Network.Lines.Exists(l =>
            HopUnder(l, cell) is >= 0 and var hop && (l.Stations[hop] == other || l.Stations[(hop + 1) % l.Stations.Count] == other));
        return there ? 0 : _stations.Cell(other).ManhattanTo(cell);
    }

    /// <summary>Makes a line of the plan; by now every station stands.</summary>
    /// <param name="idAt">The station at a cell.</param>
    public void Link(int lineId, StopPlan plan, Func<int, int> idAt, double now)
    {
        var ids = plan.Stops.Select(idAt).ToList();
        var whole = new MetroPlan(ids, plan.Loop, plan.Works);
        if (lineId < 0)
        {
            if (ids.Count > 1) Open(whole, now);
        }
        // a station built on the line's own track is one of its stops by now
        else if (Network.Line(lineId) is { } line && (line.Loop != plan.Loop || !line.Stations.SequenceEqual(ids))) Extend(lineId, whole, now);
    }
}
