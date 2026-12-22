namespace OpenCity.Sim;

/// <summary>Bus stops, lines and the buses that drive them as real traffic; riders queue at stops and board in order.</summary>
public sealed partial class SimWorld
{
    private sealed class BusVehicle
    {
        public int Id, Line, Color;
        /// <summary>Route index of the stop the bus is at or heading to.</summary>
        public int Pos;
        public int AtCell, Heading;
        public readonly List<BusRider> Riders = [];
        public double DepartedAt;
        public bool Retire, Dwelling;
        /// <summary>On the way from the depot to its first stop, or back to the depot.</summary>
        public bool Fresh, Home;
    }

    private readonly Dictionary<int, BusVehicle> _buses = [];
    private readonly PriorityQueue<BusRider, double> _walkToStop = new();
    private readonly PriorityQueue<(int token, float travel), double> _walkFromStop = new();
    private readonly PriorityQueue<int, double> _busReady = new();
    private readonly List<int> _nearFrom = [], _nearTo = [];
    private int _nextBusId, _nextLineId;

    public int BusesOut => _buses.Values.Count(b => !b.Home);
    public int BusRidersWaiting => Buses.Stops.Values.Sum(s => s.Waiting);
    public int MaxBusLoad => _buses.Count == 0 ? 0 : _buses.Values.Max(b => b.Riders.Count);
    /// <summary>Riders walking to or from a stop, waiting, or on board.</summary>
    public int BusTripsInProgress => _walkToStop.Count + _walkFromStop.Count + BusRidersWaiting + _buses.Values.Sum(b => b.Riders.Count);
    /// <summary>Riders who gave up waiting and drove instead (running total).</summary>
    public int BusRidersGaveUp { get; private set; }

    private float Drive(int a, int b) => Traffic.BusPaths.TravelSeconds(a, b);

    private static float WalkSeconds(int a, int b) =>
        Grid.FromIndex(a).ManhattanTo(Grid.FromIndex(b)) * Grid.CellMeters / MetroNetwork.WalkSpeed;

    // ---- player actions ----

    /// <summary>Lines whose buses drive over this cell.</summary>
    public List<int> BusLinesThrough(Int2 cell) => Buses.Lines.Where(l => LegThrough(l, Grid.Index(cell)) >= 0).Select(l => l.Id).ToList();

    /// <summary>After which of the line's <see cref="BusLine.Stops"/> its buses drive over the cell, or -1.</summary>
    private int LegThrough(BusLine line, int cell)
    {
        var cells = new List<int>();
        BusRoutePath(line, cells);
        var leg = 0;
        foreach (var c in cells)
        {
            // on the way back the legs come in reverse
            if (c == cell) return leg < line.Stops.Count - 1 || line.Loop ? leg : 2 * line.Stops.Count - 3 - leg;
            if (c < 0) leg++;
        }
        return -1;
    }

    /// <summary>Place a stop on a road cell, or remove the one already there.</summary>
    public bool ToggleBusStop(Int2 cell)
    {
        if (!Roads.IsRoad(cell))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        var i = Grid.Index(cell);
        if (Buses.Stops.ContainsKey(i))
        {
            RemoveBusStop(i);
            return true;
        }
        if (Roads.IsIntersection(i) || IsGate(i) || Roads.Highway[i])
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(BusNetwork.StopCost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        var joining = Buses.Lines.Select(l => (line: l, leg: LegThrough(l, i))).Where(j => j.leg >= 0).ToList();
        Buses.Stops[i] = new BusStop { Cell = i };
        foreach (var (line, leg) in joining) line.Stops.Insert(leg + 1, i);
        RestartLines(joining.ConvertAll(j => j.line));
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>New line through existing stops, in order. A loop returns from the last stop to the first; otherwise buses drive back the way they came.</summary>
    public bool CreateBusLine(IReadOnlyList<Int2> stops, bool loop)
    {
        var cells = new List<int>();
        foreach (var s in stops)
        {
            if (!Grid.InBounds(s) || !Buses.Stops.ContainsKey(Grid.Index(s)))
            {
                Emit(SimEvent.Invalid);
                return false;
            }
            var c = Grid.Index(s);
            if (cells.Count == 0 || cells[^1] != c) cells.Add(c);
        }
        if (cells.Count > 1 && cells[0] == cells[^1])
        {
            cells.RemoveAt(cells.Count - 1);
            loop = true;
        }
        var color = Buses.FreeColor();
        if (cells.Count < 2 || color < 0)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        var line = new BusLine { Id = _nextLineId++, Color = color, Stops = cells, Loop = loop };
        line.Rebuild();
        Buses.Lines.Add(line);
        Buses.LinesChanged();
        SpawnBuses(line, 0);
        Emit(SimEvent.Built);
        return true;
    }

    public bool SetLineBuses(int lineId, int count)
    {
        if (Buses.Line(lineId) is not { } line) return false;
        line.Buses = Math.Clamp(count, BusNetwork.MinBuses, BusNetwork.MaxBuses);
        var active = 0;
        foreach (var b in _buses.Values)
            if (b.Line == lineId && !b.Retire) active++;
        if (active < line.Buses) SpawnBuses(line, active);
        else
            foreach (var b in _buses.Values)
            {
                if (active <= line.Buses) break;
                if (b.Line != lineId || b.Retire) continue;
                b.Retire = true;
                active--;
            }
        Buses.LinesChanged();
        return true;
    }

    public bool DeleteBusLine(int lineId)
    {
        if (Buses.Line(lineId) is not { } line) return false;
        Buses.Lines.Remove(line);
        RetireBuses(lineId);
        Buses.LinesChanged();
        ReplanWaiters(lineId);
        return true;
    }

    /// <summary>Reserve (or free) the outermost lane for buses along a stretch of road.</summary>
    public bool PaintBusLane(Int2 a, Int2 b, bool on)
    {
        long cost = 0;
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (Roads.Lanes[i] > 0 && Roads.BusLane[i] != on && on && !Roads.Highway[i]) cost += BusNetwork.LaneCostPerCell;
        }
        if (!Budget.TrySpend(cost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        var changed = false;
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (Roads.Lanes[i] == 0 || Roads.BusLane[i] == on || Roads.Highway[i]) continue;
            Roads.BusLane[i] = on;
            changed = true;
        }
        if (changed)
        {
            Roads.Touch();
            Buses.Touch();
        }
        return changed;
    }

    /// <summary>Expected gap between buses at a stop, in game minutes.</summary>
    public float BusHeadwayMinutes(BusLine line) =>
        (float)(BusNetwork.CycleSeconds(line, Drive) / Math.Max(1, line.Buses) * SimClock.CalendarPerPhysics / 60);

    /// <summary>Road cells a line's buses drive, stop to stop (for drawing).</summary>
    public void BusRoutePath(BusLine line, List<int> cells)
    {
        cells.Clear();
        for (var i = 0; i < line.Route.Length; i++)
        {
            int c = line.Route[i], dest = line.Route[(i + 1) % line.Route.Length];
            cells.Add(c);
            for (var guard = 0; c != dest && guard < Grid.CellCount; guard++)
            {
                var link = Traffic.BusPaths.NextLink(c, dest);
                if (link < 0) break;
                c = RoadNetwork.LinkTo(link);
                cells.Add(c);
            }
            cells.Add(-1);
        }
    }

    /// <summary>All vehicles for drawing: moving traffic (buses tagged with their line colour) plus buses standing at stops.</summary>
    public void SnapshotVehicles(List<VehicleView> output)
    {
        Traffic.Snapshot(output);
        for (var i = 0; i < output.Count; i++)
        {
            var v = output[i];
            if (v.Kind != KindBus) continue;
            v.Tag = BusOf(v.Tag)?.Color ?? 0;
            output[i] = v;
        }
        foreach (var bus in _buses.Values)
        {
            // seen on the road already, unless time has just leapt
            if (!bus.Dwelling || Traffic.Stands(OwnerOf(bus).Number) || Buses.Line(bus.Line) is not { } line || bus.Pos >= line.Route.Length) continue;
            var link = Traffic.BusPaths.NextLink(bus.AtCell, line.Route[(bus.Pos + 1) % line.Route.Length]);
            if (link < 0) continue;
            output.Add(Traffic.ViewAt(link, 0, KindBus, bus.Color, bus.Id));
        }
        SnapshotOutside(output);
    }

    // ---- lines and buses ----

    /// <summary>The depot that is the shortest drive from a road cell, or null.</summary>
    private Building? NearestDepot(int cell, bool from)
    {
        Building? best = null;
        var least = float.PositiveInfinity;
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.BusDepot } || b.AccessCell < 0) continue;
            var t = b.AccessCell == cell ? 0 : from ? Traffic.BusPaths.TravelSeconds(b.AccessCell, cell) : Traffic.BusPaths.TravelSeconds(cell, b.AccessCell);
            if (t < least) (least, best) = (t, b);
        }
        return best;
    }

    private static TripOwner OwnerOf(BusVehicle bus) => new(TripPurpose.Bus, bus.Id);

    private BusVehicle? BusOf(int owner) => TripOwner.Of(owner) is { Purpose: TripPurpose.Bus } o ? _buses.GetValueOrDefault(o.Id) : null;

    /// <summary>Buses drive into their depot and nowhere else; everybody else to whatever building there is.</summary>
    private bool HasLot(int road, int lot, byte kind, int owner)
    {
        if (BuildingAt[lot] is not (>= 0 and var id)) return false;
        if (kind != KindBus) return true;
        return Buildings[id]!.Kind == BuildingKind.BusDepot && BusOf(owner) is { } bus
            && (bus.Home ? bus.Heading : bus.Fresh ? bus.AtCell : -1) == road;
    }

    /// <summary>Lines that are short of buses, for want of a depot or because one could not get through, get them as soon as they can.</summary>
    private void FillLines()
    {
        foreach (var line in Buses.Lines)
        {
            var active = _buses.Values.Count(b => b.Line == line.Id && !b.Retire);
            if (active < line.Buses) SpawnBuses(line, active);
        }
    }

    /// <summary>Sends the buses a line lacks out of the nearest depot, spread over its stops. Without a depot the line does not run.</summary>
    private void SpawnBuses(BusLine line, int from)
    {
        if (NearestDepot(line.Route[0], from: true) is null)
        {
            if (from > 0 || line.SegBroken.All(b => b)) return;
            Array.Fill(line.SegBroken, true);
            Buses.Touch();
            return;
        }
        if (from == 0 && line.Broken)
        {
            Array.Fill(line.SegBroken, false);
            Buses.Touch();
        }
        var len = line.Route.Length;
        var now = Clock.PhysicsSeconds;
        for (var i = from; i < line.Buses; i++)
        {
            var along = i * len / (float)line.Buses;
            var pos = (int)along % len;
            var bus = new BusVehicle
            {
                Id = _nextBusId++, Line = line.Id, Color = line.Color, Pos = pos,
                Heading = line.Route[pos], DepartedAt = now, Fresh = true,
            };
            if (NearestDepot(bus.Heading, from: true) is not { } depot) continue;
            bus.AtCell = depot.AccessCell;
            _buses[bus.Id] = bus;
            Dispatch(new TripRequest(OwnerOf(bus), KindBus, bus.AtCell, bus.Heading, DepotCell: bus.AtCell));
        }
    }

    private void RetireBuses(int lineId)
    {
        foreach (var b in _buses.Values)
            if (b.Line == lineId) b.Retire = true;
    }

    private void RemoveBusStop(int cell)
    {
        if (!Buses.Stops.Remove(cell, out var stop)) return;
        var changed = new List<BusLine>();
        foreach (var line in Buses.Lines)
        {
            if (!line.Stops.Contains(cell)) continue;
            line.Stops.RemoveAll(c => c == cell);
            for (var i = line.Stops.Count - 1; i > 0; i--)
                if (line.Stops[i] == line.Stops[i - 1]) line.Stops.RemoveAt(i);
            if (line.Loop && line.Stops.Count > 1 && line.Stops[0] == line.Stops[^1]) line.Stops.RemoveAt(line.Stops.Count - 1);
            changed.Add(line);
        }
        RestartLines(changed);
        foreach (var r in stop.Queue) FallbackDrive(r, cell);
    }

    /// <summary>The stops of these lines changed: new buses drive the new route, and a line left with a single stop goes.</summary>
    private void RestartLines(List<BusLine> changed)
    {
        foreach (var line in changed)
        {
            RetireBuses(line.Id);
            if (line.Stops.Count < 2) Buses.Lines.Remove(line);
            else line.Rebuild();
        }
        Buses.LinesChanged();
        foreach (var line in changed)
        {
            if (line.Stops.Count >= 2) SpawnBuses(line, 0);
            ReplanWaiters(line.Id);
        }
    }

    /// <summary>Stops whose road is gone disappear with it.</summary>
    private void BusesAfterRoadsChanged()
    {
        List<int>? gone = null;
        foreach (var cell in Buses.Stops.Keys)
            if (Roads.Lanes[cell] == 0) (gone ??= []).Add(cell);
        if (gone is null) return;
        foreach (var cell in gone) RemoveBusStop(cell);
    }

    /// <summary>Riders queued for a line that changed pick a new way from where they stand, or give up and drive.</summary>
    private void ReplanWaiters(int lineId)
    {
        foreach (var stop in Buses.Stops.Values)
        {
            var q = stop.Queue;
            var keep = 0;
            for (var i = 0; i < q.Count; i++)
            {
                var r = q[i];
                if (r.Line == lineId)
                {
                    var t = Buses.Plan(stop.Cell, r.DestStop, Drive, out var leg);
                    if (!float.IsFinite(t))
                    {
                        FallbackDrive(r, stop.Cell);
                        continue;
                    }
                    (r.Line, r.BoardPos, r.AlightPos) = leg;
                }
                q[keep++] = r;
            }
            q.RemoveRange(keep, q.Count - keep);
        }
    }

    // ---- riders ----

    /// <summary>Best door-to-door physics seconds by bus, or +inf; also the stops to walk to and from.</summary>
    private float BusSeconds(int from, int to, out int s1, out int s2)
    {
        s1 = s2 = -1;
        if (Buses.Lines.Count == 0) return float.PositiveInfinity;
        StopsNear(from, _nearFrom);
        StopsNear(to, _nearTo);
        var best = float.PositiveInfinity;
        foreach (var b in _nearTo)
        foreach (var a in _nearFrom)
        {
            if (a == b) continue;
            var total = Buses.Plan(a, b, Drive, out _) + WalkSeconds(from, a) + WalkSeconds(b, to);
            if (total < best)
            {
                best = total;
                (s1, s2) = (a, b);
            }
        }
        return best;
    }

    private void StartBusTrip(int token, int from, int to, int s1, int s2, double now)
    {
        var r = new BusRider { Token = token, DestStop = s2, DestCell = to, Start = now };
        // while walking, Line holds the stop being walked to
        _walkToStop.Enqueue(r with { Line = s1 }, now + WalkSeconds(from, s1));
    }

    private void ArriveAtStop(BusRider r, int cell, double now)
    {
        if (!Buses.Stops.TryGetValue(cell, out var stop) || !float.IsFinite(Buses.Plan(cell, r.DestStop, Drive, out var leg)))
        {
            FallbackDrive(r, cell);
            return;
        }
        (r.Line, r.BoardPos, r.AlightPos) = leg;
        r.WaitingSince = now;
        stop.Queue.Add(r);
    }

    /// <summary>Gave up on the bus: drive from the stop. The time already lost stays in the commute.</summary>
    private void FallbackDrive(BusRider r, int cell) => DriveOn(r.Token, cell, r.DestCell, r.Start);

    private void Alight(BusRider r, int cell, double now)
    {
        if (cell != r.DestStop)
        {
            ArriveAtStop(r, cell, now);
            return;
        }
        if (r.Onward is { } plan)
        {
            ChangeToMetro(r, cell, plan, now);
            return;
        }
        var walk = WalkSeconds(cell, r.DestCell);
        _walkFromStop.Enqueue((r.Token, (float)(now + walk - r.Start)), now + walk);
    }

    // ---- per tick / per minute ----

    private void StepBuses()
    {
        var now = Clock.PhysicsSeconds;
        while (_walkToStop.TryPeek(out var r, out var at) && at <= now)
        {
            _walkToStop.Dequeue();
            ArriveAtStop(r, r.Line, now);
        }
        while (_walkFromStop.TryPeek(out var done, out var at) && at <= now)
        {
            _walkFromStop.Dequeue();
            FinishTrip(done.token, false, done.travel);
        }
        while (_busReady.TryPeek(out var id, out var at) && at <= now)
        {
            _busReady.Dequeue();
            BusDepart(id, now);
        }
    }

    private void BusDepart(int id, double now)
    {
        if (!_buses.TryGetValue(id, out var bus)) return;
        bus.Dwelling = false;
        if (bus.Retire || Buses.Line(bus.Line) is not { } line || bus.Pos >= line.Route.Length)
        {
            Scrap(bus, bus.AtCell, now);
            return;
        }
        var from = line.Route[bus.Pos];
        line.LastDeparture[bus.Pos] = now;
        bus.Pos = (bus.Pos + 1) % line.Route.Length;
        bus.Heading = line.Route[bus.Pos];
        bus.DepartedAt = now;
        Dispatch(new TripRequest(OwnerOf(bus), KindBus, from, bus.Heading));
    }

    private void Scrap(BusVehicle bus, int cell, double now)
    {
        foreach (var r in bus.Riders) Alight(r, cell, now);
        bus.Riders.Clear();
        if (NearestDepot(cell, from: false) is not { } depot)
        {
            TakeOff(bus);
            return;
        }
        (bus.Home, bus.Fresh, bus.AtCell, bus.Heading) = (true, false, cell, depot.AccessCell);
        Dispatch(new TripRequest(OwnerOf(bus), KindBus, cell, bus.Heading, DepotCell: bus.Heading));
    }

    private void TakeOff(BusVehicle bus)
    {
        _buses.Remove(bus.Id);
        var owner = OwnerOf(bus).Number;
        Traffic.RemoveOwners(o => o == owner);
    }

    private void OnBusArrive(int id, bool failed)
    {
        if (!_buses.TryGetValue(id, out var bus)) return;
        var now = Clock.PhysicsSeconds;
        if (bus.Home || bus.Fresh && failed)
        {
            TakeOff(bus);
            return;
        }
        if (bus.Retire || Buses.Line(bus.Line) is not { } line || bus.Pos >= line.Route.Length)
        {
            Scrap(bus, failed ? bus.AtCell : bus.Heading, now);
            return;
        }
        var len = line.Route.Length;
        var prev = (bus.Pos - 1 + len) % len;
        if (!bus.Fresh && failed != line.SegBroken[prev])
        {
            line.SegBroken[prev] = failed;
            Buses.Touch();
        }
        if (!failed && !bus.Fresh)
        {
            var seg = (float)(now - bus.DepartedAt);
            line.SegSeconds[prev] = line.SegSeconds[prev] > 0 ? line.SegSeconds[prev] * 0.7f + seg * 0.3f : seg;
        }
        bus.Fresh = false;
        // an unreachable stop is skipped: the bus counts as there so nobody is stranded on board
        bus.AtCell = line.Route[bus.Pos];

        var moved = 0;
        for (var i = bus.Riders.Count - 1; i >= 0; i--)
        {
            var r = bus.Riders[i];
            if (r.AlightPos != bus.Pos) continue;
            bus.Riders.RemoveAt(i);
            moved++;
            Alight(r, bus.AtCell, now);
        }
        if (Buses.Stops.TryGetValue(bus.AtCell, out var stop))
        {
            var q = stop.Queue;
            var keep = 0;
            for (var i = 0; i < q.Count; i++)
            {
                var r = q[i];
                if (r.Line == line.Id && r.BoardPos == bus.Pos && bus.Riders.Count < BusNetwork.Capacity)
                {
                    bus.Riders.Add(r);
                    line.RidersToday++;
                    Buses.RidersToday++;
                    moved++;
                }
                else q[keep++] = r;
            }
            q.RemoveRange(keep, q.Count - keep);
        }
        line.PeakLoadToday = Math.Max(line.PeakLoadToday, bus.Riders.Count / (float)BusNetwork.Capacity);
        line.LoadSumToday += bus.Riders.Count / (float)BusNetwork.Capacity;
        line.LoadCountToday++;
        bus.Dwelling = true;
        var ready = now + (failed ? BusNetwork.RetrySeconds : BusNetwork.DwellSeconds + BusNetwork.BoardSeconds * moved);
        // buses bunch up on their own (the first one does all the boarding); hold a bus that has caught up with the one ahead
        var spacing = 0.8 * BusNetwork.CycleSeconds(line, Drive) / line.Buses;
        ready = Math.Max(ready, Math.Min(line.LastDeparture[bus.Pos] + spacing, now + BusNetwork.MaxHoldSeconds));
        _busReady.Enqueue(id, ready);
    }

    private void BusMinute(int minute)
    {
        if (minute % 60 == 0) Buses.Epoch++;
        FillLines();
        var now = Clock.PhysicsSeconds;
        foreach (var stop in Buses.Stops.Values)
        {
            var q = stop.Queue;
            var keep = 0;
            for (var i = 0; i < q.Count; i++)
            {
                if (now - q[i].WaitingSince > BusNetwork.MaxWaitSeconds)
                {
                    BusRidersGaveUp++;
                    FallbackDrive(q[i], stop.Cell);
                }
                else q[keep++] = q[i];
            }
            q.RemoveRange(keep, q.Count - keep);
        }
    }

    private void BusDaily(ref long income, ref long expense)
    {
        income += (long)Buses.RidersToday * BusNetwork.Fare;
        expense += (long)Buses.TotalBuses * BusNetwork.BusUpkeep;
        Buses.RidersYesterday = Buses.RidersToday;
        Buses.RidersToday = 0;
        TransfersToday = 0;
        foreach (var l in Buses.Lines)
        {
            l.RidersYesterday = l.RidersToday;
            l.RidersToday = 0;
            l.PeakLoadYesterday = l.PeakLoadToday;
            l.PeakLoadToday = 0;
            l.AvgLoadYesterday = l.AvgLoadToday;
            l.LoadSumToday = 0;
            l.LoadCountToday = 0;
        }
        Buses.Touch();
    }
}
