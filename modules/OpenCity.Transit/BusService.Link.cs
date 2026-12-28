namespace OpenCity.Sim;

/// <summary>Stops that are put on a line as they are built.</summary>
public sealed partial class BusService
{
    /// <summary>What a line becomes with a stop at the cell.</summary>
    /// <param name="lineId">The line to put it on, or -1 for a new one.</param>
    /// <param name="from">The stop a new line begins at, or -1 when this is to be its first.</param>
    public StopPlan PlanStop(int lineId, int from, int cell)
    {
        if (lineId < 0)
        {
            if (Network.FreeColor() < 0) return StopPlan.No(LinkRefusal.LinesFull);
            if (!Network.Stops.ContainsKey(from)) return new(LinkRefusal.None, [cell], false, new(0, 0, 0));
            if (from == cell) return StopPlan.No(LinkRefusal.OnThisLine);
            return Drives(from, cell) && Drives(cell, from)
                ? new(LinkRefusal.None, [from, cell], false, new(0, BusNetwork.DefaultBuses * BusNetwork.BusUpkeep, 0)) : StopPlan.No(LinkRefusal.NoWay);
        }
        if (Network.Line(lineId) is not { } line) return StopPlan.No(LinkRefusal.NoLine);
        var hop = line.Stops.Contains(cell) ? -1 : LegThrough(line, cell);
        if (StopOrder.With(line.Stops, line.Loop, cell, hop, (true, true)) is not { } with) return StopPlan.No(LinkRefusal.OnThisLine);
        if (hop < 0)
        {
            var had = StopOrder.Hops(line.Stops, line.Loop).ToHashSet();
            foreach (var (a, b) in StopOrder.Hops(with.Stops, with.Loop))
                if (!had.Contains((a, b)) && !(Drives(a, b) && (with.Loop || Drives(b, a)))) return StopPlan.No(LinkRefusal.NoWay);
        }
        return new(LinkRefusal.None, with.Stops, with.Loop, new(0, 0, 0));
    }

    private bool Drives(int from, int to) => _usualPaths.NextLink(from, to) >= 0;

    /// <summary>Makes a line of the plan; by now every stop stands.</summary>
    public void Link(int lineId, StopPlan plan, double now)
    {
        if (lineId < 0)
        {
            if (plan.Stops.Count > 1) AddLine(plan.Stops, plan.Loop, now);
        }
        // a stop built on the line's own way is one of its stops by now
        else if (Network.Line(lineId) is { } line && (line.Loop != plan.Loop || !line.Stops.SequenceEqual(plan.Stops)))
        {
            (line.Stops, line.Loop) = ([.. plan.Stops], plan.Loop);
            RestartLines([line], now);
        }
    }

    /// <summary>The roads a planned line would drive, like <see cref="RoutePath(BusLine, List{int})"/>.</summary>
    public void PlannedPath(StopPlan plan, List<int> cells)
    {
        var line = new BusLine { Stops = [.. plan.Stops], Loop = plan.Loop };
        RoutePath(line.Way(null, out _), _usualPaths, cells);
    }
}
