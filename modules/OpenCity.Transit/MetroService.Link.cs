namespace OpenCity.Sim;

/// <summary>Stations that are put on a line as they are built.</summary>
public sealed partial class MetroService
{
    /// <summary>A station built this close to the track of a line, in cells, becomes one of its stops.</summary>
    public const int NearCells = 2;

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
            return Planned([Grid.Index(first.Cell), at], false, dug, MetroNetwork.DefaultTrains * MetroNetwork.TrainCost, daily, first.Id, station);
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
        return Planned(with.Stops, with.Loop, cells, 0, cells * MetroNetwork.TunnelUpkeepPerCell, station);
    }

    /// <param name="ids">The stations whose upkeep the fares have to carry as well unless a line serves them already; -1 for one still to be built.</param>
    private StopPlan Planned(List<int> stops, bool loop, long tunnel, long trains, long daily, params int[] ids)
    {
        var idle = ids.Count(id => id < 0 || !Network.Served.Contains(id));
        var even = (int)Math.Ceiling((daily + (long)idle * MetroNetwork.StationUpkeep) / (double)MetroNetwork.Fare);
        return new(LinkRefusal.None, stops, loop, new(tunnel * MetroNetwork.LineCostPerCell + trains, daily, even));
    }

    /// <summary>What every line becomes whose track passes within <see cref="NearCells"/> of a station still to be built at the cell. The short way over to it is not charged.</summary>
    public List<(int Line, StopPlan Plan)> PlanNear(Int2 cell)
    {
        var near = new List<(int, StopPlan)>();
        var at = Grid.Index(cell);
        foreach (var line in Network.Lines)
        {
            int[] stops = [.. line.Stations.Select(id => Grid.Index(_stations.Cell(id)))];
            var goesOn = (!_stations.IsPortal(line.Stations[0]), !_stations.IsPortal(line.Stations[^1]));
            if (HopNear(line, stops, at, goesOn) is { } hop && StopOrder.With(stops, line.Loop, at, hop, goesOn) is { } with)
                near.Add((line.Id, Planned(with.Stops, with.Loop, 0, 0, 0, -1)));
        }
        return near;
    }

    /// <summary>A station by itself, on no line but those near it.</summary>
    public StopPlan PlanAlone(Int2 cell) => Planned([Grid.Index(cell)], false, 0, 0, 0, -1);

    /// <summary>The hop of the line that passes a cell closest, -1 where that is an end it can go on from, or null when it keeps away.</summary>
    private static int? HopNear(MetroLine line, int[] stops, int at, (bool First, bool Last) goesOn)
    {
        var cell = Grid.FromIndex(at);
        if (HopUnder(line, cell) is >= 0 and var under) return under;
        // half a cell more, so that the whole of the last one counts
        const float reach = (NearCells + 0.5f) * Grid.CellMeters, step = 4, same = 1;
        var centre = new System.Numerics.Vector2(cell.X + 0.5f, cell.Y + 0.5f) * Grid.CellMeters;
        var hops = line.Loop ? stops.Length : stops.Length - 1;
        var away = new float[hops];
        for (var i = 0; i < hops; i++)
        {
            var hop = line.Track[i];
            var steps = Math.Max(1, (int)MathF.Ceiling(hop.Length / step));
            away[i] = float.PositiveInfinity;
            for (var k = 0; k <= steps; k++) away[i] = MathF.Min(away[i], System.Numerics.Vector2.Distance(centre, hop.At(k / (float)steps)));
        }
        var least = away.Min();
        if (least > reach) return null;
        if (!line.Loop && (goesOn.First && least > Off(stops[0]) - same || goesOn.Last && least > Off(stops[^1]) - same)) return -1;
        // next to a stop two hops are as close
        return Enumerable.Range(0, hops).Where(i => away[i] < least + same)
            .MinBy(i => StopOrder.Far(stops[i], at) + StopOrder.Far(at, stops[(i + 1) % stops.Length]) - StopOrder.Far(stops[i], stops[(i + 1) % stops.Length]));

        float Off(int stop) => System.Numerics.Vector2.Distance(centre, new System.Numerics.Vector2(Grid.FromIndex(stop).X + 0.5f, Grid.FromIndex(stop).Y + 0.5f) * Grid.CellMeters);
    }

    /// <summary>What a line becomes when one of its hops is pulled over to a station that stands, and what the new tunnels take.</summary>
    /// <param name="hop">After which of its stops.</param>
    public StopPlan PlanPull(int lineId, int hop, int station)
    {
        if (Network.Line(lineId) is not { } line || _stations.Station(station) is not { } to || hop < 0 || hop >= (line.Loop ? line.Stations.Count : line.Stations.Count - 1))
            return StopPlan.No(LinkRefusal.NoLine);
        if (line.Stations.Contains(station)) return StopPlan.No(LinkRefusal.OnThisLine);
        int a = line.Stations[hop], b = line.Stations[(hop + 1) % line.Stations.Count];
        var dug = NewCells(a, station, to.Cell) + NewCells(b, station, to.Cell);
        // the tunnel it leaves is no longer kept up, unless another line runs through it
        var left = Network.Lines.Exists(l => l != line && StopOrder.Hops(l.Stations, l.Loop).Any(h => h == (a, b) || h == (b, a))) ? 0 : _stations.Cell(a).ManhattanTo(_stations.Cell(b));
        List<int> stops = [.. line.Stations.Select(id => Grid.Index(_stations.Cell(id)))];
        stops.Insert(hop + 1, Grid.Index(to.Cell));
        return Planned(stops, line.Loop, dug, 0, Math.Max(0, dug - left) * MetroNetwork.TunnelUpkeepPerCell, station);
    }

    /// <summary>Cells to dig from a station to one that stands at the cell or is still to; none where some line runs that way already.</summary>
    private long NewCells(int other, int station, Int2 cell)
    {
        var (from, to) = (Grid.Index(_stations.Cell(other)), Grid.Index(cell));
        // the lines near a new station call there as well
        var there = station >= 0 ? Network.Connected(other, station)
            : PlanNear(cell).Exists(l => StopOrder.Hops(l.Plan.Stops, l.Plan.Loop).Any(h => h == (from, to) || h == (to, from)));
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
