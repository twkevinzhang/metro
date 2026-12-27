namespace OpenCity.Sim;

/// <summary>Why no coaches run from a terminal: no road at a door that a stop can stand on, no way out of the map and back, or roads closed for now.</summary>
public enum CoachTrouble { None, NoDoor, NoWayOut, Closed }

/// <summary>Coach terminals: each runs its own coaches from the stops at its doors to the way out of the map that is the shortest drive.</summary>
public sealed partial class BusService
{
    /// <summary>A terminal stands: the road at each of its doors becomes a bus stop where there is none yet, and its coaches set off.</summary>
    /// <param name="joins">Whether lines that drive past a new stop call there, which those of a save do not.</param>
    /// <param name="rush">How many coaches run in the rush hours; fewer than <paramref name="coaches"/> means no more than those.</param>
    public void AddTerminal(int id, int coaches, double now, bool joins = true, int rush = 0)
    {
        if (Network.CoachesOf(id) is not null) return;
        var line = new BusLine { Id = _nextLineId++, Terminal = id, Color = BusNetwork.CoachColor, Buses = Allowed(coaches), RushBuses = Allowed(Math.Max(coaches, rush)) };
        // without a door it goes nowhere, and has to know that
        line.Rebuild();
        Network.Coaches.Add(line);
        RouteCoaches(now, joins);
    }

    /// <summary>A terminal is gone, and the stops at its doors with it.</summary>
    public void RemoveTerminal(int id, double now)
    {
        if (Network.CoachesOf(id) is not { } line) return;
        Network.Coaches.Remove(line);
        Halt(line);
        LeaveDoors(line.Doors, now);
        Network.Regroup();
        CloseIdleGates();
    }

    /// <summary>Whether this stop is at a door of a terminal: it goes when that goes, and not before.</summary>
    public bool IsTerminalDoor(int cell) => Network.Coaches.Exists(l => Array.IndexOf(l.Doors, cell) >= 0);

    /// <summary>Who waits for the coaches of a terminal: beyond the map, and in it.</summary>
    public (int Outside, int Here) WaitingFor(BusLine line)
    {
        int outside = 0, here = 0;
        foreach (var cell in line.Stops)
        {
            if (!Network.Stops.TryGetValue(cell, out var stop)) continue;
            var waiting = stop.Queue.Count(r => r.Line == line.Id);
            if (Network.IsOutside(cell)) outside += waiting;
            else here += waiting;
        }
        return (outside, here);
    }

    /// <summary>Why the coaches of a terminal do not run.</summary>
    public CoachTrouble TroubleOf(BusLine line)
    {
        if (line.Stops.Count == 0) return CoachTrouble.NoDoor;
        // a coach stuck in traffic is no trouble of the terminal's: the way is still there
        if (line.Stops.Count > 1 && !line.Idle && float.IsFinite(_paths.TravelSeconds(line.Out.Cell, line.Stops[1])) && float.IsFinite(_paths.TravelSeconds(line.Stops[1], line.In.Cell))) return CoachTrouble.None;
        return Network.Gates.Any(g => Array.Exists(line.Doors, d => d != g && Drives(d, g)) && Array.Exists(line.Doors, d => d != g && Drives(g, d))) && Array.IndexOf(_roads.Closed, true) >= 0 ? CoachTrouble.Closed : CoachTrouble.NoWayOut;
    }

    /// <summary>The roads the coaches of a terminal with these doors would drive, out of the map and back, as <see cref="RoutePath(BusLine, List{int})"/> gives them; empty when they could not get to any way out and back.</summary>
    public List<int> CoachPath(IReadOnlyList<int> doors)
    {
        var cells = new List<int>();
        if (WayOut([.. doors.Select(d => new Doorway(d, -1, true))], null) is { Gate: >= 0 } way) CoachPath(way.Out.Cell, way.Gate, way.In.Cell, cells);
        return cells;
    }

    private void CoachPath(int door, int gate, int back, List<int> cells)
    {
        cells.Clear();
        foreach (var (a, b) in new[] { (door, gate), (gate, back) })
        {
            _paths.Way(a, b, _leg);
            cells.AddRange(_leg);
            cells.Add(-1);
        }
    }

    /// <summary>
    /// Terminals whose doors or way out are no longer what they were have their coaches set out anew. A way out they can still use is kept,
    /// even when there is a quicker one: people wait there.
    /// </summary>
    /// <param name="joins">Whether lines that drive past a new stop call there.</param>
    public void RouteCoaches(double now, bool joins = true)
    {
        List<BusLine>? changed = null;
        var moved = false;
        foreach (var line in Network.Coaches)
        {
            Doorway[] doors = _buildings.Exists(line.Terminal) ? Array.FindAll(_buildings.Lot(line.Terminal).Doors, d => d.Cars) : [];
            var (out_, gate, in_) = WayOut(doors, line);
            int[] stops = Array.ConvertAll(doors, d => d.Cell), had = line.Doors, way = gate >= 0 ? [out_.Cell, gate] : stops.Length > 0 ? [stops[0]] : [];
            var same = line.Stops.SequenceEqual(way);
            if (same && had.AsSpan().SequenceEqual(stops) && (line.Out, line.In) == (out_, in_)) continue;
            if (!same) Halt(line);
            (line.Doors, line.Out, line.In, moved) = (stops, out_, in_, true);
            LeaveDoors(had, now);
            foreach (var stop in stops)
                if (!Network.Stops.ContainsKey(stop)) AddStop(stop, now, joins);
            if (same) continue;
            if (gate >= 0) Network.OpenGate(gate);
            line.Stops = [.. way];
            line.Rebuild();
            (changed ??= []).Add(line);
        }
        if (!moved) return;
        Network.Regroup();
        CloseIdleGates();
        Network.LinesChanged();
        foreach (var line in changed ?? []) SpawnBuses(line, 0, now);
    }

    /// <summary>Where the coaches of a terminal drive out, or in; cell -1 when they do not run.</summary>
    private Footing TerminalDoor(int terminal, bool from) => Network.CoachesOf(terminal) is { Stops.Count: > 0 } line ? from ? line.Out : line.In : new(-1);

    /// <summary>The way out of the map with the shortest drive there, by the doors that make for the shortest drives out and back; gate -1 when none can be got to and back from.</summary>
    /// <param name="had">What the coaches use now: they keep of it what still serves.</param>
    private (Footing Out, int Gate, Footing In) WayOut(Doorway[] doors, BusLine? had)
    {
        if (doors.Length == 0) return (new(-1), -1, new(-1));
        if (had is { Stops: [_, var kept] } && Network.Gates.Contains(kept) && To(kept) is { Seconds: < float.PositiveInfinity } there && Back(kept) is { Seconds: < float.PositiveInfinity } back)
            return (Serves(had.Out) && float.IsFinite(_paths.TravelSeconds(had.Out.Cell, kept)) ? had.Out : there.Door, kept,
                Serves(had.In) && float.IsFinite(_paths.TravelSeconds(kept, had.In.Cell)) ? had.In : back.Door);
        var best = (Out: doors[0].Foot, Gate: -1, In: doors[0].Foot);
        var least = float.PositiveInfinity;
        foreach (var gate in Network.Gates)
            if (Back(gate) is { Seconds: < float.PositiveInfinity } home && To(gate) is var way && way.Seconds < least) (least, best) = (way.Seconds, (way.Door, gate, home.Door));
        return best;

        bool Serves(Footing door) => Array.Exists(doors, d => d.Foot == door);
        (Footing Door, float Seconds) To(int gate) => Quickest(gate, d => _paths.TravelSeconds(d, gate));
        (Footing Door, float Seconds) Back(int gate) => Quickest(gate, d => _paths.TravelSeconds(gate, d));

        (Footing Door, float Seconds) Quickest(int gate, Func<int, float> drive)
        {
            var found = (doors[0].Foot, float.PositiveInfinity);
            // a city stop that the edge has come to is no place for them
            if (Network.Stops.ContainsKey(gate) && !Network.IsOutside(gate)) return found;
            foreach (var d in doors)
                if (d.Cell != gate && drive(d.Cell) is var t && t < found.Item2) found = (d.Foot, t);
            return found;
        }
    }

    /// <summary>Takes its coaches off the line, and has whoever waits for one go some other way.</summary>
    private void Halt(BusLine line)
    {
        RetireBuses(line.Id);
        line.Stops = [];
        line.Rebuild();
        Network.LinesChanged();
        ReplanWaiters(line.Id);
    }

    /// <summary>Takes away the stops that no terminal has at a door any more.</summary>
    private void LeaveDoors(int[] cells, double now)
    {
        foreach (var cell in cells)
            if (!IsTerminalDoor(cell)) RemoveStop(cell, now);
    }

    private void CloseIdleGates()
    {
        foreach (var cell in Network.Stops.Keys.Where(Network.IsOutside).ToList())
            if (!Network.Coaches.Exists(l => l.Stops.Contains(cell)) && Network.CloseGate(cell, out var stop))
                foreach (var r in stop.Queue) Strand(r, RidePlan.OffMap);
        Network.Touch();
    }
}
