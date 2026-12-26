namespace OpenCity.Sim;

/// <summary>Why no coaches run from a terminal: no road at its door that a stop can stand on, no way out of the map and back, or roads closed for now.</summary>
public enum CoachTrouble { None, NoDoor, NoWayOut, Closed }

/// <summary>Coach terminals: each runs its own coaches from the stop at its door to the way out of the map that is the shortest drive.</summary>
public sealed partial class BusService
{
    /// <summary>A terminal stands: its door becomes a bus stop if there is none yet, and its coaches set off.</summary>
    public void AddTerminal(int id, int coaches, double now)
    {
        if (Network.CoachesOf(id) is not null) return;
        var line = new BusLine { Id = _nextLineId++, Terminal = id, Color = BusNetwork.CoachColor, Buses = Math.Clamp(coaches, BusNetwork.MinBuses, BusNetwork.MaxBuses) };
        // without a door it goes nowhere, and has to know that
        line.Rebuild();
        Network.Coaches.Add(line);
        RouteCoaches(now);
    }

    /// <summary>A terminal is gone, and the stop at its door with it.</summary>
    public void RemoveTerminal(int id, double now)
    {
        if (Network.CoachesOf(id) is not { } line) return;
        Network.Coaches.Remove(line);
        var door = Door(line);
        Halt(line);
        LeaveDoor(door, now);
        CloseIdleGates();
    }

    /// <summary>Whether this stop is the door of a terminal: it goes when that goes, and not before.</summary>
    public bool IsTerminalDoor(int cell) => Network.Coaches.Exists(l => Door(l) == cell);

    /// <summary>Who waits for the coaches of a terminal: beyond the map, and at its door.</summary>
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
        if (line.Stops.Count > 1 && !line.Idle && float.IsFinite(_paths.TravelSeconds(line.Stops[0], line.Stops[1])) && float.IsFinite(_paths.TravelSeconds(line.Stops[1], line.Stops[0]))) return CoachTrouble.None;
        var door = line.Stops[0];
        return Network.Gates.Any(g => g != door && Drives(door, g) && Drives(g, door)) && Array.IndexOf(_roads.Closed, true) >= 0 ? CoachTrouble.Closed : CoachTrouble.NoWayOut;
    }

    /// <summary>The way out of the map that coaches from this road cell would take, or -1 when they could not get to any and back.</summary>
    public int CoachGateFrom(int door) => GateFrom(door, -1);

    /// <summary>
    /// Terminals whose door or way out is no longer what it was have their coaches set out anew. A way out they can still use is kept,
    /// even when there is a quicker one: people wait there.
    /// </summary>
    public void RouteCoaches(double now)
    {
        List<BusLine>? changed = null;
        foreach (var line in Network.Coaches)
        {
            var door = _buildings.Exists(line.Terminal) ? _buildings.Lot(line.Terminal).AccessCell : -1;
            var gate = GateFrom(door, line.Stops.Count > 1 ? line.Stops[1] : -1);
            int[] way = door < 0 ? [] : gate < 0 ? [door] : [door, gate];
            if (line.Stops.SequenceEqual(way)) continue;
            var had = Door(line);
            Halt(line);
            if (had != door) LeaveDoor(had, now);
            if (door >= 0 && !Network.Stops.ContainsKey(door)) AddStop(door, now);
            if (gate >= 0) Network.OpenGate(gate);
            line.Stops = [.. way];
            line.Rebuild();
            (changed ??= []).Add(line);
        }
        if (changed is null) return;
        CloseIdleGates();
        Network.LinesChanged();
        foreach (var line in changed) SpawnBuses(line, 0, now);
    }

    private static int Door(BusLine line) => line.Stops.Count > 0 ? line.Stops[0] : -1;

    private int GateFrom(int door, int had)
    {
        if (door < 0) return -1;
        if (had >= 0 && Network.Gates.Contains(had) && float.IsFinite(Drive(had))) return had;
        var best = -1;
        var least = float.PositiveInfinity;
        foreach (var gate in Network.Gates)
            if (Drive(gate) is var t && t < least) (least, best) = (t, gate);
        return best;

        // a city stop that the edge has come to is no place for them
        float Drive(int gate) =>
            gate == door || Network.Stops.ContainsKey(gate) && !Network.IsOutside(gate) || !float.IsFinite(_paths.TravelSeconds(gate, door)) ? float.PositiveInfinity : _paths.TravelSeconds(door, gate);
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

    private void LeaveDoor(int cell, double now)
    {
        if (cell >= 0 && !IsTerminalDoor(cell)) RemoveStop(cell, now);
    }

    private void CloseIdleGates()
    {
        foreach (var cell in Network.Stops.Keys.Where(Network.IsOutside).ToList())
            if (!Network.Coaches.Exists(l => l.Stops.Contains(cell)) && Network.CloseGate(cell, out var stop))
                foreach (var r in stop.Queue) Strand(r, RidePlan.OffMap);
        Network.Touch();
    }
}
