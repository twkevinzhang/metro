namespace OpenCity.Sim;

/// <summary>A bus standing at a stop: the link it is to leave by, and its line's colour.</summary>
public readonly record struct StandingBus(int Id, int Link, int Color);

/// <summary>Bus lines and the buses that run them as real traffic; riders queue at stops and board in order.</summary>
public sealed partial class BusService
{
    /// <summary>Weight of the latest drive in a leg's average, and of what it was before.</summary>
    private const float NewDrive = 0.3f, OldDrives = 0.7f;
    /// <summary>Share of the even gap between buses that has to pass before the next one may leave a stop.</summary>
    private const double LeastGap = 0.8;
    /// <summary>How often the quickest rides are worked out afresh from the measured drives.</summary>
    private const int ReplanMinutes = 60;

    private sealed class BusVehicle
    {
        public int Id, Line, Color;
        /// <summary>Route index of the stop the bus is at or heading to.</summary>
        public int Pos;
        public int AtCell, Heading;
        public readonly List<BusRider> Riders = [];
        public double DepartedAt;
        public bool Retire, Dwelling;
        /// <summary>Not needed any more: takes nobody else on, and goes back to the depot once everybody aboard has got to their stop.</summary>
        public bool Ending;
        /// <summary>See <see cref="BusLine.Terminal"/>.</summary>
        public int Terminal = -1;
        /// <summary>On the way from the depot to its first stop, or back to the depot.</summary>
        public bool Fresh, Home;
        /// <summary>Beyond the edge of the map; and on its way back in from there to its next stop.</summary>
        public bool Away, Entering;
        /// <summary>A coach at its terminal: when its turn to leave comes. Until then it stands inside.</summary>
        public double Turn;

        /// <summary>Whether it is there for whoever waits.</summary>
        public bool Runs => !Retire && !Ending;
        /// <summary>A coach that stands in its terminal.</summary>
        public bool Inside => Terminal >= 0 && Dwelling && !Away;

        public TripOwner Owner => new(TripPurpose.Bus, Id);
    }

    private readonly RoadNetwork _roads;
    private readonly IBuildings _buildings;
    private readonly Walk _onFoot;
    private readonly Action<TransitEvent> _report;
    /// <summary>
    /// Buses keep a fixed route: shortest by speed limit, preferring bus lanes, whatever the congestion. The traffic drives
    /// them by the same rule, so what is drawn and estimated here is the way they go.
    /// </summary>
    private readonly Pathfinder _paths;
    /// <summary>The same as if no road were closed: a protest does not change what the player makes of a line.</summary>
    private readonly Pathfinder _usualPaths;
    private readonly Dictionary<int, BusVehicle> _buses = [];
    private readonly PriorityQueue<BusRider, double> _walkToStop = new();
    private readonly PriorityQueue<WalkHome, double> _walkFromStop = new();
    private readonly PriorityQueue<int, double> _busReady = new();
    private readonly List<int> _nearFrom = [], _leg = [];
    private int _nextBusId, _nextLineId;
    /// <summary>Cells of walkway there were when the roads last changed.</summary>
    private int _walkways;

    internal BusService(RoadNetwork roads, IBuildings buildings, Walk onFoot, Action<TransitEvent> report, Func<IReadOnlyList<int>>? gates)
    {
        (_roads, _buildings, _onFoot, _report) = (roads, buildings, onFoot, report);
        _paths = new Pathfinder(roads, Speed);
        _usualPaths = new Pathfinder(roads, Speed, passesClosed: true);
        Network = new BusNetwork(_paths, gates ?? (() => []), onFoot);
    }

    private float Speed(int link) => _roads.SpeedLimit(link) * (_roads.BusLaneActive(link) ? Shared.BusLaneBoost : 1f);

    public BusNetwork Network { get; }

    public int BusesOut => _buses.Values.Count(b => !b.Home);
    public int RidersWaiting => Network.Stops.Values.Sum(s => s.Waiting);
    public int MaxLoad => _buses.Count == 0 ? 0 : _buses.Values.Max(b => b.Riders.Count);
    /// <summary>Riders walking to or from a stop, waiting, or on board.</summary>
    public int TripsInProgress => _walkToStop.Count + _walkFromStop.Count + RidersWaiting + _buses.Values.Sum(b => b.Riders.Count);
    /// <summary>Riders who gave up waiting and drove instead (running total).</summary>
    public int RidersGaveUp { get; private set; }
    /// <summary>Passengers handed from a bus to the metro or back since midnight.</summary>
    public int TransfersToday { get; internal set; }

    // ---- lines and stops ----

    /// <summary>Lines whose buses drive over this cell when no road is closed.</summary>
    public List<int> LinesThrough(int cell) => Network.Lines.Where(l => LegThrough(l, cell) >= 0).Select(l => l.Id).ToList();

    /// <summary>After which of the line's <see cref="BusLine.Stops"/> its buses drive over the cell, or -1.</summary>
    private int LegThrough(BusLine line, int cell)
    {
        var cells = new List<int>();
        RoutePath(line.Way(null, out _), _usualPaths, cells);
        var leg = 0;
        foreach (var c in cells)
        {
            // on the way back the legs come in reverse
            if (c == cell) return leg < line.Stops.Count - 1 || line.Loop ? leg : 2 * line.Stops.Count - 3 - leg;
            if (c < 0) leg++;
        }
        return -1;
    }

    /// <summary>Roads a line's buses drive, stop to stop, with -1 after each leg; those on the deck have numbers of their own.</summary>
    public void RoutePath(BusLine line, List<int> cells)
    {
        if (line.Terminal >= 0 && line.Stops.Count > 1) CoachPath(line.Out.Cell, line.Stops[1], line.In.Cell, cells);
        else RoutePath(line.Route, _paths, cells);
    }

    private void RoutePath(int[] route, Pathfinder paths, List<int> cells)
    {
        cells.Clear();
        for (var i = 0; i < route.Length; i++)
        {
            paths.Way(route[i], route[(i + 1) % route.Length], _leg);
            cells.AddRange(_leg);
            cells.Add(-1);
        }
    }

    /// <summary>The roads the buses of a line through these stops would drive, as <see cref="RoutePath"/> gives them for one that is there; a leg no road leads along ends where it began.</summary>
    public List<int> RouteThrough(IReadOnlyList<int> stops, bool loop)
    {
        var cells = new List<int>();
        var line = new BusLine { Id = -1, Stops = [.. stops], Loop = loop };
        line.Rebuild();
        RoutePath(line, cells);
        return cells;
    }

    /// <summary>Expected gap between buses at a stop, in game minutes: in the rush hours, or at any other time.</summary>
    public float HeadwayMinutes(BusLine line, bool atRush = false) =>
        (float)(Network.CycleSeconds(line) / Math.Max(1, line.Wanted(atRush)) * SimClock.CalendarPerPhysics / 60);

    /// <summary>A new stop; the lines that drive past it call there from now on.</summary>
    /// <param name="joins">False to leave the lines as they are.</param>
    public void AddStop(int cell, double now, bool joins = true)
    {
        var joining = !joins ? [] : Network.Lines.Select(l => (line: l, leg: LegThrough(l, cell))).Where(j => j.leg >= 0).ToList();
        Network.Stops[cell] = new BusStop { Cell = cell };
        foreach (var (line, leg) in joining) line.Stops.Insert(leg + 1, cell);
        RestartLines(joining.ConvertAll(j => j.line), now);
    }

    public void RemoveStop(int cell, double now)
    {
        if (Network.IsOutside(cell) || !Network.Stops.Remove(cell, out var stop)) return;
        foreach (var line in Network.Coaches)
            if (line.Stops.Contains(cell)) Halt(line);
        var changed = new List<BusLine>();
        foreach (var line in Network.Lines)
        {
            if (!line.Stops.Contains(cell)) continue;
            line.Stops.RemoveAll(c => c == cell);
            for (var i = line.Stops.Count - 1; i > 0; i--)
                if (line.Stops[i] == line.Stops[i - 1]) line.Stops.RemoveAt(i);
            if (line.Loop && line.Stops.Count > 1 && line.Stops[0] == line.Stops[^1]) line.Stops.RemoveAt(line.Stops.Count - 1);
            changed.Add(line);
        }
        RestartLines(changed, now);
        foreach (var r in stop.Queue) Strand(r, cell);
    }

    /// <summary>New line through existing stops, in order; false when that is not possible. A loop returns from the last stop to the first; otherwise buses drive back the way they came.</summary>
    public bool AddLine(IReadOnlyList<int> stops, bool loop, double now)
    {
        var cells = new List<int>();
        foreach (var c in stops)
        {
            if (!Network.Stops.ContainsKey(c) || Network.IsOutside(c)) return false;
            if (cells.Count == 0 || cells[^1] != c) cells.Add(c);
        }
        if (cells.Count > 1 && cells[0] == cells[^1])
        {
            cells.RemoveAt(cells.Count - 1);
            loop = true;
        }
        var color = Network.FreeColor();
        if (cells.Count < 2 || color < 0) return false;
        var line = new BusLine { Id = _nextLineId++, Color = color, Stops = cells, Loop = loop };
        line.Rebuild(_roads.Closed);
        Network.Lines.Add(line);
        Network.LinesChanged();
        SpawnBuses(line, 0, now);
        return true;
    }

    private static int Allowed(int buses) => Math.Clamp(buses, BusNetwork.MinBuses, BusNetwork.MaxBuses);

    /// <summary>Sets how many buses run all day. There are never fewer in the rush hours: that number goes up with it, but not down.</summary>
    public bool SetBuses(int lineId, int count, double now)
    {
        if (Network.Line(lineId) is not { } line) return false;
        line.Buses = Allowed(count);
        line.RushBuses = Math.Max(line.RushBuses, line.Buses);
        Resize(line, now);
        return true;
    }

    /// <summary>Sets how many buses run in the rush hours, no fewer than run all day.</summary>
    public bool SetRushBuses(int lineId, int count, double now)
    {
        if (Network.Line(lineId) is not { } line) return false;
        line.RushBuses = Math.Max(line.Buses, Allowed(count));
        Resize(line, now);
        return true;
    }

    private void Resize(BusLine line, double now)
    {
        Fit(line, now);
        // the city's own buses come out one by one, see FillLines
        if (line.Terminal >= 0 && Running(line).Count is var active && active < line.Wanted(Network.Rush)) SpawnBuses(line, active, now);
        Network.LinesChanged();
    }

    /// <summary>Tells the lines the minute of the day: some run more buses in the rush hours.</summary>
    public void SetTime(int minute, double now)
    {
        if (BusNetwork.IsRush(minute) == Network.Rush) return;
        Network.Rush = !Network.Rush;
        var changed = Network.All.Where(l => l.RushBuses != l.Buses).ToList();
        if (changed.Count > 0) Network.Epoch++;
        foreach (var line in changed)
        {
            Fit(line, now);
            // the turns of coaches were given out at the distance of the few: the first of the many need not wait for those
            if (Network.Rush && line.Terminal >= 0 && line.LastDeparture.Length > 0) line.LastDeparture[0] = Math.Min(line.LastDeparture[0], now);
        }
    }

    public bool DeleteLine(int lineId)
    {
        if (Network.Lines.Find(l => l.Id == lineId) is not { } line) return false;
        Network.Lines.Remove(line);
        RetireBuses(lineId);
        Network.LinesChanged();
        ReplanWaiters(lineId);
        return true;
    }

    /// <summary>Bus lanes were painted or taken away: the buses may find another way quicker.</summary>
    public void BusLanesChanged() => Network.Touch();

    /// <summary>Stops whose road is gone disappear with it. Coaches look for a way out of the map again if theirs is gone.</summary>
    public void RoadsChanged(double now)
    {
        List<int>? gone = null;
        foreach (var cell in Network.Stops.Keys)
            if (_roads.Lanes[cell] == 0 && !Network.IsOutside(cell)) (gone ??= []).Add(cell);
        foreach (var cell in gone ?? []) RemoveStop(cell, now);
        // the way along a walkway may have become shorter or longer
        if (_walkways + _roads.WalkwayCells > 0) Network.Touch();
        _walkways = _roads.WalkwayCells;
        RouteCoaches(now);
    }

    /// <summary>Roads were closed or opened: lines pass by the stops there, and call at them again afterwards.</summary>
    public void RoadsClosed(double now)
    {
        _paths.Epoch++;
        Network.Touch();
        RestartLines(Network.Lines.FindAll(l => l.Way(_roads.Closed, out var idle) is var way && (idle != l.Idle || !way.SequenceEqual(l.Route))), now);
        RouteCoaches(now);
    }

    /// <summary>The stops of these lines changed: new buses drive the new route, and a line left with a single stop goes.</summary>
    private void RestartLines(List<BusLine> changed, double now)
    {
        foreach (var line in changed)
        {
            RetireBuses(line.Id);
            if (line.Stops.Count < 2) Network.Lines.Remove(line);
            else line.Rebuild(_roads.Closed);
        }
        Network.LinesChanged();
        foreach (var line in changed)
        {
            if (line.Stops.Count >= 2) SpawnBuses(line, 0, now);
            ReplanWaiters(line.Id);
        }
    }

    /// <summary>The lines the player drew; coaches belong to their terminals.</summary>
    public SavedLine[] Capture() => Network.Lines.Select(l => new SavedLine([.. l.Stops], l.Loop, l.Buses, l.Color, l.RushBuses)).ToArray();

    /// <summary>The stops and lines of a save; what no longer has a road under it is left out.</summary>
    public void Restore(IEnumerable<int> stops, IEnumerable<SavedLine> lines, double now)
    {
        foreach (var cell in stops)
            if (cell >= 0 && cell < Grid.CellCount && _roads.Lanes[cell] > 0) Network.Stops[cell] = new BusStop { Cell = cell };
        foreach (var saved in lines)
        {
            var at = saved.Stops.Where(Network.Stops.ContainsKey).ToList();
            if (at.Count < 2 || Network.Lines.Count >= BusNetwork.MaxLines) continue;
            var color = Network.Lines.Exists(l => l.Color == saved.Color) || saved.Color is < 0 or >= BusNetwork.MaxLines ? Network.FreeColor() : saved.Color;
            var line = new BusLine { Id = _nextLineId++, Color = color, Stops = at, Loop = saved.Loop, Buses = Allowed(saved.Vehicles), RushBuses = Allowed(Math.Max(saved.Vehicles, saved.Rush)) };
            line.Rebuild(_roads.Closed);
            Network.Lines.Add(line);
            SpawnBuses(line, 0, now);
        }
        Network.Touch();
    }

    /// <summary>Has the stops stand where they once did, and the lines run as they did then, by their colours. Those that do so already are left alone, and so are the doors of terminals.</summary>
    public void Become(IReadOnlyCollection<int> stops, IEnumerable<SavedLine> lines, double now)
    {
        foreach (var cell in Network.Stops.Keys.Where(c => !stops.Contains(c) && !IsTerminalDoor(c)).ToList()) RemoveStop(cell, now);
        foreach (var cell in stops)
            if (!Network.Stops.ContainsKey(cell) && _roads.Lanes[cell] > 0) Network.Stops[cell] = new BusStop { Cell = cell };
        Network.LinesChanged();

        var others = Network.Lines.ToList();
        var rerouted = new List<BusLine>();
        var missing = new List<SavedLine>();
        foreach (var was in lines)
        {
            if (others.Find(o => o.Color == was.Color) is not { } line)
            {
                missing.Add(was);
                continue;
            }
            others.Remove(line);
            if (line.Loop == was.Loop && line.Stops.SequenceEqual(was.Stops))
            {
                if (line.Buses != was.Vehicles) SetBuses(line.Id, was.Vehicles, now);
                if (line.RushBuses != Math.Max(was.Vehicles, was.Rush)) SetRushBuses(line.Id, was.Rush, now);
                continue;
            }
            (line.Stops, line.Loop, line.Buses, line.RushBuses) = ([.. was.Stops], was.Loop, was.Vehicles, Math.Max(was.Vehicles, was.Rush));
            rerouted.Add(line);
        }
        foreach (var line in others) DeleteLine(line.Id);
        if (rerouted.Count > 0) RestartLines(rerouted, now);
        if (missing.Count == 0) return;
        Restore([], missing, now);
        Network.LinesChanged();
    }

    // ---- buses ----

    /// <summary>Of all doors of all depots the one that is the shortest drive from a road cell, or to it; cell -1 without one. Coaches know but one place: their terminal.</summary>
    private Footing NearestDepot(int terminal, int cell, bool from)
    {
        if (terminal >= 0) return TerminalDoor(terminal, from);
        Footing best = new(-1);
        var least = float.PositiveInfinity;
        for (var id = 0; id < _buildings.Count; id++)
        {
            if (!_buildings.Exists(id) || _buildings.Lot(id) is not { Kind: BuildingKind.BusDepot } lot) continue;
            foreach (var d in Doors.ForCars(lot.Doors))
            {
                var t = d.Cell == cell ? 0 : from ? _paths.TravelSeconds(d.Cell, cell) : _paths.TravelSeconds(cell, d.Cell);
                if (t < least) (least, best) = (t, d.Foot);
            }
        }
        return best;
    }

    /// <summary>The colour of a bus's line; 0 when there is no such bus any more.</summary>
    public int ColorOf(int bus) => _buses.TryGetValue(bus, out var b) ? b.Color : 0;

    /// <summary>The line a bus or coach runs on; -1 when there is no such bus any more.</summary>
    public int LineOf(int bus) => _buses.TryGetValue(bus, out var b) ? b.Line : -1;

    /// <summary>The buses that stand at a stop, whether or not the traffic has them on the road. Coaches wait inside their terminal.</summary>
    public void Standing(List<StandingBus> into)
    {
        into.Clear();
        foreach (var bus in _buses.Values)
        {
            if (!bus.Dwelling || bus.Away || bus.Terminal >= 0 || Network.Line(bus.Line) is not { } line || bus.Pos >= line.Route.Length) continue;
            var link = _paths.NextLink(bus.AtCell, line.Route[(bus.Pos + 1) % line.Route.Length]);
            if (link >= 0) into.Add(new StandingBus(bus.Id, link, bus.Color));
        }
    }

    /// <summary>
    /// Lines that are short of buses, because the player wants more, for want of a depot or because one could not get through. One that
    /// is running gets a single bus a minute; one that has none left gets them all, as there is nothing on the road to fit them in between.
    /// </summary>
    private void FillLines(double now)
    {
        foreach (var line in Network.All)
        {
            var wanted = line.Wanted(Network.Rush);
            var active = _buses.Values.Count(b => b.Line == line.Id && b.Runs);
            if (active < wanted) active += CallBack(line, wanted - active, now);
            if (active >= wanted) continue;
            if (active == 0 || line.Terminal >= 0) SpawnBuses(line, active, now);
            else AddBus(line, now);
        }
    }

    private List<BusVehicle> Running(BusLine line) => [.. _buses.Values.Where(b => b.Line == line.Id && b.Runs)];

    /// <summary>
    /// Has a line run no more buses than it should at this time. Those it can do without take nobody else on, and go back once they are
    /// empty. If there are too few, those that are about to go stay; whatever is still missing comes out of the depot, see <see cref="FillLines"/>.
    /// </summary>
    private void Fit(BusLine line, double now)
    {
        var running = Running(line);
        var over = running.Count - line.Wanted(Network.Rush);
        if (over < 0) CallBack(line, -over, now);
        if (over <= 0) return;
        // coaches that stand in their terminal are home already, and those behind in the queue would be the last to leave
        var inside = running.Where(b => b.Inside).OrderByDescending(b => b.Turn).ThenByDescending(b => b.Id).ToList();
        foreach (var bus in inside.Take(over))
        {
            running.Remove(bus);
            SendHome(bus, bus.AtCell, now);
        }
        if (inside.Count > 0)
        {
            // the next one in need not wait for the turns of those that have gone
            var pos = inside[0].Pos;
            line.LastDeparture[pos] = Math.Min(line.LastDeparture[pos], inside.Skip(over).Select(b => b.Turn).DefaultIfEmpty(now).Max());
        }
        over -= inside.Count;
        if (over <= 0) return;
        running.Sort((a, b) => a.Id.CompareTo(b.Id));
        var (arrives, round) = Round(line);
        var moments = running.ConvertAll(b => arrives[b.Pos] - SecondsToStop(b, line, now));
        for (; over > 0; over--)
        {
            var spare = WidestGap.Spare(moments, round);
            running[spare].Ending = true;
            running.RemoveAt(spare);
            moments.RemoveAt(spare);
        }
    }

    /// <summary>Has buses that were about to go back to the depot stay, as many as are needed. Returns how many did.</summary>
    private int CallBack(BusLine line, int needed, double now)
    {
        var back = 0;
        foreach (var b in _buses.Values)
        {
            if (back == needed) break;
            // a coach that has got to its terminal is home
            if (b.Line != line.Id || !b.Ending || b.Retire || b.Inside) continue;
            b.Ending = false;
            back++;
            // it has let nobody on at the stop where it stands
            if (b.Dwelling && !b.Away) BoardRiders(b, line, now);
        }
        return back;
    }

    /// <summary>When in the round a bus gets to each stop of the route, and how many seconds the round takes.</summary>
    private (double[] Arrives, double Round) Round(BusLine line)
    {
        var arrives = new double[line.Route.Length];
        double round = 0;
        for (var i = 0; i < arrives.Length; i++)
        {
            arrives[i] = round;
            round += Network.StopAndLeg(line, i);
        }
        return (arrives, round);
    }

    /// <summary>One more bus for a line that is running: to where the gap will be widest by the time it gets there from its depot.</summary>
    private void AddBus(BusLine line, double now)
    {
        if (line.Idle) return;
        var len = line.Route.Length;
        var (arrives, round) = Round(line);
        var running = Running(line).ConvertAll(b => arrives[b.Pos] - SecondsToStop(b, line, now));
        var (joining, waiting, depots) = (new double[len], new int[len], new Footing[len]);
        for (var i = 0; i < len; i++)
        {
            var stop = line.Route[i];
            depots[i] = NearestDepot(line.Terminal, stop, from: true);
            joining[i] = depots[i].Cell < 0 ? double.NaN : arrives[i] - DriveFrom(depots[i].Cell, stop);
            if (Network.Stops.TryGetValue(stop, out var here)) waiting[i] = here.Queue.Count(r => r.Line == line.Id && r.BoardPos == i);
        }
        if (WidestGap.Find(joining, waiting, running, round) is >= 0 and var pos) SendOut(line, pos, depots[pos], now);
    }

    /// <summary>How long until a bus is at the stop it is heading to, going by how long the drive usually takes.</summary>
    private double SecondsToStop(BusVehicle bus, BusLine line, double now)
    {
        if (bus.Dwelling) return 0;
        var drive = bus.Fresh ? DriveFrom(bus.AtCell, bus.Heading) : Network.Seg(line, (bus.Pos - 1 + line.Route.Length) % line.Route.Length);
        return float.IsFinite(drive) ? Math.Max(0, drive - (now - bus.DepartedAt)) : 0;
    }

    private float DriveFrom(int depot, int stop) => depot == stop ? 0 : _paths.TravelSeconds(depot, stop);

    /// <summary>Sends the buses a line lacks out of the nearest depot, spread over its stops. Without a depot, or with its stops closed, the line does not run.</summary>
    private void SpawnBuses(BusLine line, int from, double now)
    {
        if (line.Idle || NearestDepot(line.Terminal, line.Route[0], from: true).Cell < 0)
        {
            if (from > 0 || line.SegBroken.All(b => b)) return;
            Array.Fill(line.SegBroken, true);
            Network.Touch();
            return;
        }
        if (from == 0 && line.Broken)
        {
            Array.Fill(line.SegBroken, false);
            Network.Touch();
        }
        var (len, wanted) = (line.Route.Length, line.Wanted(Network.Rush));
        for (var i = from; i < wanted; i++)
        {
            var along = i * len / (float)wanted;
            // coaches come out of the terminal one by one, each in its turn
            var pos = line.Terminal >= 0 ? 0 : (int)along % len;
            if (NearestDepot(line.Terminal, line.Route[pos], from: true) is { Cell: >= 0 } depot) SendOut(line, pos, depot, now);
        }
    }

    private void SendOut(BusLine line, int pos, Footing depot, double now)
    {
        var bus = new BusVehicle
        {
            Id = _nextBusId++, Line = line.Id, Terminal = line.Terminal, Color = line.Color, Pos = pos,
            AtCell = depot.Cell, Heading = line.Route[pos], DepartedAt = now, Fresh = true,
        };
        // it may be there before Go returns, so it has to be known by then
        _buses[bus.Id] = bus;
        Go(bus, depot);
    }

    /// <summary>Off to where it is heading.</summary>
    /// <param name="from">Where it stands: in the street, or if there is a side to it in the building there.</param>
    /// <param name="into">The side of the road cell it is heading to with the building it goes into, -1 when it stops in the street.</param>
    private void Go(BusVehicle bus, Footing from, int into = -1) =>
        _report(new BusGo(new TripRequest(bus.Owner, VehicleKinds.Bus, from.Cell, bus.Heading, FromOutside: bus.Entering, ToOutside: !bus.Home && Network.IsOutside(bus.Heading), FromSide: from.Side, ToSide: into)));

    private void RetireBuses(int lineId)
    {
        foreach (var b in _buses.Values)
            if (b.Line == lineId) b.Retire = true;
    }

    private void Depart(int id, double now)
    {
        if (!_buses.TryGetValue(id, out var bus)) return;
        bus.Dwelling = false;
        (bus.Entering, bus.Away) = (bus.Away, false);
        if (bus.Retire || bus.Ending && bus.Riders.Count == 0 || Network.Line(bus.Line) is not { } line || bus.Pos >= line.Route.Length)
        {
            SendHome(bus, bus.AtCell, now);
            return;
        }
        var turned = bus.Terminal >= 0 && !bus.Entering;
        if ((bus.Entering || turned) && !bus.Ending) BoardRiders(bus, line, now);
        var from = line.Route[bus.Pos];
        // the turns of the coaches behind it are given out already, and nobody could get on one that is about to go
        if (!turned && !bus.Ending) line.LastDeparture[bus.Pos] = now;
        // coaches wait their turn inside the terminal, not on the street before it
        var leaves = Inside(bus.Pos) ? line.Out : from;
        bus.Pos = (bus.Pos + 1) % line.Route.Length;
        var goes = Inside(bus.Pos) ? line.In : line.Route[bus.Pos];
        bus.Heading = goes.Cell;
        // like anybody's drive, the leg is timed from the gate
        bus.DepartedAt = bus.Entering ? now + Shared.ApproachSeconds : now;
        Go(bus, leaves, goes.Side);

        bool Inside(int pos) => bus.Terminal >= 0 && !Network.IsOutside(line.Route[pos]);
    }

    /// <summary>Everybody off, and back to the depot.</summary>
    private void SendHome(BusVehicle bus, int cell, double now)
    {
        bus.Retire = true;
        foreach (var r in bus.Riders) Alight(r, cell, now);
        bus.Riders.Clear();
        // a coach at one of the doors of its terminal is home
        if (bus.Terminal >= 0 && !bus.Entering && Network.CoachesOf(bus.Terminal) is { } own && Array.IndexOf(own.Doors, cell) >= 0)
        {
            TakeOff(bus);
            return;
        }
        if (NearestDepot(bus.Terminal, cell, from: false) is not { Cell: >= 0 } depot || bus.Entering && !Network.Gates.Contains(cell))
        {
            TakeOff(bus);
            return;
        }
        (bus.Home, bus.Fresh, bus.AtCell, bus.Heading) = (true, false, cell, depot.Cell);
        Go(bus, cell, depot.Side);
    }

    private void TakeOff(BusVehicle bus)
    {
        _buses.Remove(bus.Id);
        _report(new BusRecall(bus.Owner));
    }

    /// <summary>The trip of a bus is over: at its stop or depot, or <paramref name="failed"/> somewhere on the way.</summary>
    public void Arrived(int id, bool failed, double now)
    {
        if (!_buses.TryGetValue(id, out var bus)) return;
        if (bus.Entering && failed)
        {
            foreach (var r in bus.Riders) Strand(r, RidePlan.OffMap);
            bus.Riders.Clear();
        }
        bus.Entering = false;
        if (bus.Home || bus.Fresh && failed)
        {
            TakeOff(bus);
            return;
        }
        if (bus.Retire || Network.Line(bus.Line) is not { } line || bus.Pos >= line.Route.Length)
        {
            SendHome(bus, failed ? bus.AtCell : bus.Heading, now);
            return;
        }
        var len = line.Route.Length;
        var prev = (bus.Pos - 1 + len) % len;
        if (!bus.Fresh && failed != line.SegBroken[prev])
        {
            line.SegBroken[prev] = failed;
            Network.Touch();
        }
        if (!failed && !bus.Fresh)
        {
            var seg = (float)(now - bus.DepartedAt);
            line.SegSeconds[prev] = line.SegSeconds[prev] > 0 ? line.SegSeconds[prev] * OldDrives + seg * NewDrive : seg;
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
        bus.Dwelling = true;
        // on beyond the edge and back; those who wait out there board when it turns round
        bus.Away = Network.IsOutside(bus.AtCell);
        if (bus.Ending)
        {
            // it keeps no distance from the others: nobody waits for it
            _busReady.Enqueue(id, now + (bus.Away ? BusNetwork.AwaySeconds : failed ? BusNetwork.RetrySeconds : BusNetwork.DwellSeconds + BusNetwork.BoardSeconds * moved));
            return;
        }
        var spacing = LeastGap * Network.CycleSeconds(line) / line.Wanted(Network.Rush);
        if (bus.Terminal >= 0 && !bus.Away)
        {
            // coaches leave their terminal in turn: with no other stops to sort them out they would all drive together for ever, and more of them would be no sooner there
            bus.Turn = Math.Max(now + (failed ? BusNetwork.RetrySeconds : BusNetwork.DwellSeconds), line.LastDeparture[bus.Pos] + spacing);
            line.LastDeparture[bus.Pos] = bus.Turn;
            _busReady.Enqueue(id, bus.Turn);
            return;
        }
        if (!bus.Away) moved += BoardRiders(bus, line, now);
        var ready = now + (bus.Away ? BusNetwork.AwaySeconds : failed ? BusNetwork.RetrySeconds : BusNetwork.DwellSeconds + BusNetwork.BoardSeconds * moved);
        // buses bunch up on their own (the first one does all the boarding); hold a bus that has caught up with the one ahead
        ready = Math.Max(ready, Math.Min(line.LastDeparture[bus.Pos] + spacing, now + BusNetwork.MaxHoldSeconds));
        _busReady.Enqueue(id, ready);
    }

    /// <summary>Those who wait where the bus stands get on, as many as there is room for. Returns how many did.</summary>
    private int BoardRiders(BusVehicle bus, BusLine line, double now)
    {
        var moved = 0;
        if (Network.Stops.TryGetValue(bus.AtCell, out var stop))
        {
            var outside = Network.IsOutside(bus.AtCell);
            var q = stop.Queue;
            var keep = 0;
            for (var i = 0; i < q.Count; i++)
            {
                var r = q[i];
                if (r.Line == line.Id && r.BoardPos == bus.Pos && bus.Riders.Count < BusNetwork.Capacity)
                {
                    // like anybody who drives in, they count the time from the gate
                    if (outside) r.Start += Shared.ApproachSeconds;
                    bus.Riders.Add(r);
                    line.RidersToday++;
                    Network.RidersToday++;
                    moved++;
                }
                else q[keep++] = r;
            }
            q.RemoveRange(keep, q.Count - keep);
        }
        line.PeakLoadToday = Math.Max(line.PeakLoadToday, bus.Riders.Count / (float)BusNetwork.Capacity);
        line.LoadSumToday += bus.Riders.Count / (float)BusNetwork.Capacity;
        line.LoadCountToday++;
        return moved;
    }

    // ---- riders ----

    /// <summary>Adds the stops that buses from near this door go to.</summary>
    internal void RidesFrom(Doorsteps door, List<RideEnd> into, bool atRush)
    {
        Network.StopsNear(door, _nearFrom);
        if (_nearFrom.Count == 0) return;
        foreach (var to in Network.Stops.Keys)
        {
            if (Network.IsOutside(to)) continue;
            var best = float.PositiveInfinity;
            foreach (var from in _nearFrom) best = Math.Min(best, Network.Plan(from, to, out _, atRush) + _onFoot.Seconds(door, from));
            if (float.IsFinite(best)) into.Add(new(Grid.FromIndex(to), _onFoot.Most(BusNetwork.WalkRadiusCells), best));
        }
    }

    /// <summary>Best door-to-door physics seconds by bus, or +inf; also the stops to walk to and from.</summary>
    internal float Seconds(TripEnd from, TripEnd to, out RidePlan plan, bool atRush)
    {
        plan = RidePlan.ByBus(-1, -1);
        var best = float.PositiveInfinity;
        foreach (var (b, _, last) in to.Stops)
        {
            float[]? times = null;
            foreach (var (a, number, first) in from.Stops)
            {
                // the ways are found when first asked for, by the traffic there is then: not before somebody has a use for them
                if (times is null && (Network.SamePlace(a, b) || (times = Network.TimesTo(b, atRush)) is null)) continue;
                var total = BusNetwork.Ride(times, number) + first + last;
                if (total < best)
                {
                    best = total;
                    plan = RidePlan.ByBus(a, b);
                }
            }
        }
        return best;
    }

    /// <summary>A rider sets off on foot and will be at the stop by <paramref name="there"/>.</summary>
    internal void SetOut(BusRider r, int stop, double there) =>
        // while walking, Line holds the stop being walked to
        _walkToStop.Enqueue(r with { Line = stop }, there);

    private void ArriveAtStop(BusRider r, int cell, double now)
    {
        if (!Network.Stops.TryGetValue(cell, out var stop) || !float.IsFinite(Network.Plan(cell, r.DestStop, out var leg)))
        {
            Strand(r, cell);
            return;
        }
        (r.Line, r.BoardPos, r.AlightPos) = leg;
        r.WaitingSince = now;
        QueueFor(leg, stop).Queue.Add(r);
    }

    /// <summary>Where one waits for the bus of the next leg: at a terminal, the stop it leaves from.</summary>
    private BusStop QueueFor((int line, int board, int alight) leg, BusStop here) =>
        Network.Line(leg.line) is { } line && Network.Stops.TryGetValue(line.Route[leg.board], out var stop) ? stop : here;

    /// <summary>Gave up on the bus: on from the stop some other way. The time already lost stays in the commute.</summary>
    private void Strand(BusRider r, int cell) => _report(new Stranded(r.Token, Network.IsOutside(cell) ? RidePlan.OffMap : cell, r.Dest.Cell, r.Start));

    private void Alight(BusRider r, int cell, double now)
    {
        if (!Network.SamePlace(cell, r.DestStop))
        {
            ArriveAtStop(r, cell, now);
            return;
        }
        // out of a terminal they go by the side that is nearest
        cell = r.DestStop;
        if (r.Onward is { } plan)
        {
            _report(new ToMetro(r.Token, cell, r.Dest, r.Start, plan, now));
            return;
        }
        var (walk, _, door) = _onFoot.SetOut(cell, r.Dest, now);
        _walkFromStop.Enqueue(new(r.Token, (float)(now + walk - r.Start), new(WalkEndKind.Stop, cell), new(WalkEndKind.Door, door.Cell, door.Side), now), now + walk);
    }

    /// <summary>Riders queued for a line that changed pick a new way from where they stand, or give up.</summary>
    private void ReplanWaiters(int lineId)
    {
        List<(BusStop Stop, BusRider Rider)>? moved = null;
        foreach (var stop in Network.Stops.Values)
        {
            var q = stop.Queue;
            var keep = 0;
            for (var i = 0; i < q.Count; i++)
            {
                var r = q[i];
                if (r.Line == lineId)
                {
                    var t = Network.Plan(stop.Cell, r.DestStop, out var leg);
                    if (!float.IsFinite(t))
                    {
                        Strand(r, stop.Cell);
                        continue;
                    }
                    (r.Line, r.BoardPos, r.AlightPos) = leg;
                    if (QueueFor(leg, stop) is var other && other != stop)
                    {
                        (moved ??= []).Add((other, r));
                        continue;
                    }
                }
                q[keep++] = r;
            }
            q.RemoveRange(keep, q.Count - keep);
        }
        foreach (var (stop, r) in moved ?? []) stop.Queue.Add(r);
    }

    // ---- per tick / per minute / per day ----

    public void Step(double now)
    {
        while (_walkToStop.TryPeek(out var r, out var at) && at <= now)
        {
            _walkToStop.Dequeue();
            // whoever has not come into the city yet is still outside it when the way in is gone
            if (r.FootFrom is { Kind: WalkEndKind.Door, At: RidePlan.OffMap } && !Network.IsOutside(r.Line)) Strand(r, RidePlan.OffMap);
            else ArriveAtStop(r, r.Line, now);
        }
        while (_walkFromStop.TryPeek(out var done, out var at) && at <= now)
        {
            _walkFromStop.Dequeue();
            _report(new RideArrived(done.Token, done.Travel));
        }
        while (_busReady.TryPeek(out var id, out var at) && at <= now)
        {
            _busReady.Dequeue();
            Depart(id, now);
        }
    }

    public void Minute(int minute, double now)
    {
        SetTime(minute, now);
        if (minute % ReplanMinutes == 0) Network.Epoch++;
        FillLines(now);
        foreach (var stop in Network.Stops.Values)
        {
            var q = stop.Queue;
            var keep = 0;
            for (var i = 0; i < q.Count; i++)
            {
                if (now - q[i].WaitingSince > BusNetwork.MaxWaitSeconds)
                {
                    RidersGaveUp++;
                    Strand(q[i], stop.Cell);
                }
                else q[keep++] = q[i];
            }
            q.RemoveRange(keep, q.Count - keep);
        }
    }

    public TransitDay CloseDay()
    {
        var day = new TransitDay((long)Network.RidersToday * BusNetwork.Fare, Network.Upkeep);
        Network.RidersYesterday = Network.RidersToday;
        Network.RidersToday = 0;
        TransfersToday = 0;
        foreach (var l in Network.All)
        {
            l.BalanceYesterday = (long)l.RidersToday * BusNetwork.Fare - l.Upkeep;
            l.RidersYesterday = l.RidersToday;
            l.RidersToday = 0;
            l.PeakLoadYesterday = l.PeakLoadToday;
            l.PeakLoadToday = 0;
            l.AvgLoadYesterday = l.AvgLoadToday;
            l.LoadSumToday = 0;
            l.LoadCountToday = 0;
        }
        Network.Touch();
        return day;
    }
}
