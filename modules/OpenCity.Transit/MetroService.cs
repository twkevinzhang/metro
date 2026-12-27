namespace OpenCity.Sim;

/// <summary>Metro lines and the trains that run them; riders wait on platforms and board in order.</summary>
public sealed partial class MetroService
{
    /// <summary>Seconds before the first train of a new line leaves.</summary>
    private const int FirstTrainSeconds = 1;
    /// <summary>Share of the even gap between trains that has to pass before the next one may leave a station.</summary>
    private const double LeastGap = 0.8;

    private sealed class MetroTrain
    {
        public int Id, Line;
        /// <summary>Route index of the station the train is at or heading to.</summary>
        public int Pos;
        /// <summary>People who got off at this stop.</summary>
        public int Moved;
        public readonly List<MetroRider> Riders = [];
        public double DepartedAt, ArrivesAt;
        public bool Retire, Dwelling;
        /// <summary>Off the map, beyond the portal it called at last.</summary>
        public bool Away;
    }

    private readonly RoadNetwork _roads;
    private readonly IBuildings _buildings;
    private readonly StationMap _stations;
    private readonly Walk _onFoot;
    private readonly Action<TransitEvent> _report;
    private readonly Dictionary<int, BoardingState> _boardings = [];
    private readonly Dictionary<int, MetroTrain> _trains = [];
    private readonly PriorityQueue<int, double> _trainEvents = new();
    private readonly PriorityQueue<MetroRider, double> _walkToStation = new();
    private readonly List<int> _nearFrom = [], _nearTo = [];
    private int _nextTrainId, _nextLineId;

    internal MetroService(RoadNetwork roads, IBuildings buildings, StationMap stations, Walk onFoot, Action<TransitEvent> report) =>
        (_roads, _buildings, _stations, _onFoot, _report) = (roads, buildings, stations, onFoot, report);

    public MetroNetwork Network { get; } = new();

    /// <summary>Land value each cell gets from the stations in use around it.</summary>
    public float[] StationLift { get; } = new float[Grid.CellCount];

    public int TrainsOut => _trains.Count;
    public int MaxLoad => _trains.Count == 0 ? 0 : _trains.Values.Max(t => t.Riders.Count);
    /// <summary>Riders walking to or from a station, waiting, or on board.</summary>
    public int TripsInProgress => _walkToStation.Count + Network.InTransit.Count + Network.WaitingTotal + _trains.Values.Sum(t => t.Riders.Count);
    /// <summary>Riders who gave up waiting and drove instead (running total).</summary>
    public int RidersGaveUp { get; private set; }

    // ---- stations ----

    /// <summary>A station or portal was built, or came with a save: who boards there is counted here.</summary>
    public void CountBoardings(int station, BoardingState boardings) => _boardings[station] = boardings;

    /// <summary>A station was built. One that stands on the track of lines is served by them from now on: the tunnel is there already.</summary>
    public void AddStation(int id, double now)
    {
        NetworkChanged();
        JoinLinesUnder(id, now);
    }

    /// <summary>A demolished station or portal leaves its lines; a line left with fewer than two stops, or none in the city, goes too.</summary>
    /// <param name="accessCell">The road at its door, where those on its platform set off from.</param>
    public void RemoveStation(int id, int accessCell, double now)
    {
        _boardings.Remove(id);
        var stranded = new List<(MetroRider, int)>();
        foreach (var line in Network.Lines.Where(l => l.Stations.Contains(id)).ToList())
        {
            stranded.AddRange(ScrapTrains(line));
            line.Stations.RemoveAll(s => s == id);
            for (var i = line.Stations.Count - 1; i > 0; i--)
                if (line.Stations[i] == line.Stations[i - 1]) line.Stations.RemoveAt(i);
            if (line.Loop && line.Stations.Count > 1 && line.Stations[0] == line.Stations[^1]) line.Stations.RemoveAt(line.Stations.Count - 1);
            if (line.Stations.Count < 2 || line.Stations.TrueForAll(_stations.IsPortal))
            {
                Network.Lines.Remove(line);
                continue;
            }
            if (line.Stations.Count == 2) line.Loop = false;
            line.Rebuild(_buildings);
            SpawnTrains(line, now);
        }
        Network.Platforms.Remove(id, out var platform);
        NetworkChanged();
        ResettleRiders(stranded, now);
        foreach (var r in platform ?? []) StrandAt(accessCell, r);
    }

    /// <summary>A station stands somewhere else: its lines dig new tunnels and start afresh; whoever was on its platform goes on from the old place.</summary>
    public void MoveStation(int id, int oldAccess, double now)
    {
        var stranded = new List<(MetroRider, int)>();
        foreach (var line in Network.Lines.Where(l => l.Stations.Contains(id)).ToList())
        {
            stranded.AddRange(ScrapTrains(line));
            line.Rebuild(_buildings);
            SpawnTrains(line, now);
        }
        Network.Platforms.Remove(id, out var platform);
        NetworkChanged();
        ResettleRiders(stranded, now);
        foreach (var r in platform ?? []) StrandAt(oldAccess, r);
        JoinLinesUnder(id, now);
    }

    /// <summary>Lines whose track passes under this cell.</summary>
    public List<int> LinesUnder(Int2 cell) => Network.Lines.Where(l => HopUnder(l, cell) >= 0).Select(l => l.Id).ToList();

    /// <summary>Which hop of the line (counted by its <see cref="MetroLine.Stations"/>) passes under the cell, or -1.</summary>
    private static int HopUnder(MetroLine line, Int2 cell)
    {
        const float step = 2;
        var hops = line.Loop ? line.Stations.Count : line.Stations.Count - 1;
        for (var i = 0; i < hops; i++)
        {
            var hop = line.Track[i];
            for (float s = 0; s <= hop.Length; s += step)
            {
                var at = hop.At(s / hop.Length) / Grid.CellMeters;
                if ((int)MathF.Floor(at.X) == cell.X && (int)MathF.Floor(at.Y) == cell.Y) return i;
            }
        }
        return -1;
    }

    /// <summary>Puts a station that stands on the track of other lines between the two stops it lies between.</summary>
    private void JoinLinesUnder(int station, double now)
    {
        var cell = _stations.Cell(station);
        var joining = Network.Lines.Where(l => !l.Stations.Contains(station)).Select(l => (line: l, hop: HopUnder(l, cell))).Where(j => j.hop >= 0).ToList();
        if (joining.Count == 0) return;
        var stranded = new List<(MetroRider, int)>();
        foreach (var (line, hop) in joining)
        {
            stranded.AddRange(ScrapTrains(line));
            line.Stations.Insert(hop + 1, station);
            line.Rebuild(_buildings);
            SpawnTrains(line, now);
        }
        NetworkChanged();
        ResettleRiders(stranded, now);
    }

    /// <summary>Spreads the land value of the stations in use.</summary>
    public void RecomputeLift()
    {
        Array.Clear(StationLift);
        const int radius = MetroNetwork.WalkRadiusCells;
        foreach (var id in Network.Served)
        {
            if (_stations.Station(id) is not { } s) continue;
            for (var dy = -radius; dy <= radius; dy++)
            for (var dx = -radius + Math.Abs(dy); dx <= radius - Math.Abs(dy); dx++)
                if (Grid.InBounds(new Int2(s.Cell.X + dx, s.Cell.Y + dy))) StationLift[Grid.Index(s.Cell.X + dx, s.Cell.Y + dy)] = MetroNetwork.StationLandBonus;
        }
    }

    /// <summary>Lines or stations changed: plan routes afresh, and the land is worth something else.</summary>
    private void NetworkChanged()
    {
        Network.Touch();
        RecomputeLift();
        _report(new StationLiftChanged());
    }

    // ---- planning lines ----

    /// <summary>A line through these stops in order, and what it takes; null when that is not a line: fewer than two stops, or a portal in the wrong place. A loop carries on from the last station to the first; otherwise trains turn round at the ends.</summary>
    /// <param name="stops">Ids of stations, or <see cref="MetroNetwork.PlannedPortal"/>.</param>
    public MetroPlan? Plan(IReadOnlyList<int> stops, bool loop)
    {
        if (Joined(stops, ref loop) is not { } ids) return null;
        var (cells, portals) = (NewTunnelCells(ids, loop), ids.Count(id => id < 0));
        var daily = cells * MetroNetwork.TunnelUpkeepPerCell + MetroNetwork.DefaultTrains * MetroNetwork.TrainUpkeep + portals * (long)MetroNetwork.StationUpkeep;
        return new MetroPlan(ids, loop, new MetroWorks(
            portals * (long)MetroNetwork.PortalCost + cells * MetroNetwork.LineCostPerCell + MetroNetwork.DefaultTrains * MetroNetwork.TrainCost, daily, BreakEven(ids, daily)));
    }

    /// <summary>Lines that stop short at this station and can be drawn on from it.</summary>
    public List<int> LinesEndingAt(int station) =>
        _stations.Station(station) is not null
            ? Network.Lines.Where(l => !l.Loop && (l.Stations[0] == station || l.Stations[^1] == station)).Select(l => l.Id).ToList() : [];

    /// <summary>
    /// The line drawn on through these stops, the first being the end it goes on from, and what that costs: the new tunnels
    /// and portal, no trains. Null when it is not possible. It may not call twice at a station, except that reaching its
    /// other end closes the loop.
    /// </summary>
    public MetroPlan? PlanExtension(int lineId, IReadOnlyList<int> way)
    {
        if (Network.Line(lineId) is not { } line || way.Count < 2 || !LinesEndingAt(way[0]).Contains(line.Id)) return null;
        var old = line.Stations.ToList();
        if (old[^1] != way[0]) old.Reverse();
        var all = old.Concat(way.Skip(1)).ToArray();
        var loop = all.Length > 3 && all[0] == all[^1];
        if (all.Skip(loop ? 1 : 0).Distinct().Count() != all.Length - (loop ? 1 : 0) || Joined(all, ref loop) is not { } ids) return null;
        // keep the order the line had, so it goes on from either end
        if (line.Stations[^1] != ids[old.Count - 1] && !loop) ids.Reverse();
        var (cells, portals) = (NewTunnelCells(ids, loop), ids.Count(id => id < 0));
        var daily = cells * MetroNetwork.TunnelUpkeepPerCell + portals * (long)MetroNetwork.StationUpkeep;
        return new MetroPlan(ids, loop, new MetroWorks(portals * (long)MetroNetwork.PortalCost + cells * MetroNetwork.LineCostPerCell, daily, BreakEven(ids, daily)));
    }

    /// <summary>Riders a day whose fares would carry that expense together with the stations that no line serves yet.</summary>
    private int BreakEven(List<int> ids, long daily)
    {
        var idle = ids.Distinct().Count(id => id >= 0 && !Network.Served.Contains(id));
        return (int)Math.Ceiling((daily + (long)idle * MetroNetwork.StationUpkeep) / (double)MetroNetwork.Fare);
    }

    /// <summary>The stops without repeats next to each other; ending where it began makes it a loop.</summary>
    private List<int>? Joined(IReadOnlyList<int> stops, ref bool loop)
    {
        var ids = new List<int>();
        foreach (var id in stops)
            if (ids.Count == 0 || ids[^1] != id) ids.Add(id);
        if (ids.Count > 1 && ids[0] == ids[^1])
        {
            ids.RemoveAt(ids.Count - 1);
            loop = true;
        }
        if (ids.Count < 2) return null;
        if (ids.Count == 2) loop = false;
        return PortalsFit(ids, loop) ? ids : null;
    }

    /// <summary>Whether these stops make a line: portals only at the ends, never on a loop, and something in between for the city.</summary>
    private bool PortalsFit(List<int> ids, bool loop)
    {
        bool Outside(int id) => id < 0 || _stations.IsPortal(id);
        if (!ids.Exists(Outside)) return true;
        return !loop && !ids.TrueForAll(Outside) && !ids[1..^1].Exists(Outside);
    }

    private long NewTunnelCells(List<int> ids, bool loop)
    {
        var seen = new HashSet<(int, int)>();
        long cells = 0;
        for (var i = 0; i + 1 < ids.Count || (loop && i < ids.Count); i++)
        {
            int a = ids[i], b = ids[(i + 1) % ids.Count];
            if (!seen.Add((Math.Min(a, b), Math.Max(a, b))) || Network.Connected(a, b)) continue;
            cells += _stations.Cell(a).ManhattanTo(_stations.Cell(b));
        }
        return cells;
    }

    // ---- lines and trains ----

    /// <summary>Opens a planned line; by now every portal has been built and stands in the plan by its id.</summary>
    public void Open(MetroPlan plan, double now)
    {
        AddLine(plan.Stops, plan.Loop, MetroNetwork.DefaultTrains, Network.FreeColorOrDefault(), now);
        NetworkChanged();
    }

    /// <summary>Draws a line on as planned; its colour and its trains stay.</summary>
    public void Extend(int lineId, MetroPlan plan, double now)
    {
        if (Network.Line(lineId) is not { } line) return;
        var stranded = ScrapTrains(line);
        (line.Stations, line.Loop) = (plan.Stops, plan.Loop);
        line.Rebuild(_buildings);
        SpawnTrains(line, now);
        NetworkChanged();
        ResettleRiders(stranded, now);
    }

    public void SetTrains(int lineId, int count, double now)
    {
        if (Network.Line(lineId) is not { } line) return;
        line.Trains = Math.Clamp(count, MetroNetwork.MinTrains, MetroNetwork.MaxTrains);
        var active = 0;
        foreach (var t in _trains.Values)
            if (t.Line == lineId && !t.Retire) active++;
        // more trains come one by one, see FillLines
        foreach (var t in _trains.Values)
        {
            if (active <= line.Trains) break;
            if (t.Line != lineId || t.Retire) continue;
            t.Retire = true;
            active--;
        }
        NetworkChanged();
    }

    public void DeleteLine(int lineId, double now)
    {
        if (Network.Line(lineId) is not { } line) return;
        var stranded = ScrapTrains(line);
        Network.Lines.Remove(line);
        NetworkChanged();
        ResettleRiders(stranded, now);
    }

    public SavedLine[] Capture() => Network.Lines.Select(l => new SavedLine([.. l.Stations], l.Loop, l.Trains, l.Color)).ToArray();

    /// <summary>The lines of a save, without the stations that no longer stand.</summary>
    /// <param name="pairs">They come from a save made when every two stations had a line of their own. There may be more of them than there are colours: they all stay, sharing colours.</param>
    public void Restore(IEnumerable<SavedLine> lines, bool pairs, double now)
    {
        foreach (var saved in lines)
        {
            var ids = saved.Stops.Where(s => _stations.Stop(s) is not null).ToList();
            for (var i = ids.Count - 1; i > 0; i--)
                if (ids[i] == ids[i - 1]) ids.RemoveAt(i);
            if (ids.Count > 1 && ids[0] == ids[^1]) ids.RemoveAt(ids.Count - 1);
            if (ids.Count < 2 || (!pairs && Network.Lines.Count >= MetroNetwork.MaxLines)) continue;
            var color = Network.Lines.Exists(l => l.Color == saved.Color) || saved.Color is < 0 or >= MetroNetwork.MaxLines ? Network.FreeColor() : saved.Color;
            AddLine(ids, saved.Loop && ids.Count > 2, saved.Vehicles, color < 0 ? Network.Lines.Count % MetroNetwork.MaxLines : color, now);
        }
        NetworkChanged();
    }

    /// <summary>Has the lines run as they once did, by their colours. Those that do so already are left alone.</summary>
    public void Become(IEnumerable<SavedLine> lines, double now)
    {
        var others = Network.Lines.ToList();
        var changed = lines.Where(l => !others.Remove(others.Find(o => o.Color == l.Color && o.Trains == l.Vehicles && Same(o, l))!)).ToList();
        if (changed.Count == 0 && others.Count == 0) return;
        var stranded = new List<(MetroRider, int)>();
        var missing = new List<SavedLine>();
        foreach (var was in changed)
        {
            if (others.Find(o => o.Color == was.Color) is not { } line)
            {
                missing.Add(was);
                continue;
            }
            others.Remove(line);
            if (Same(line, was))
            {
                SetTrains(line.Id, was.Vehicles, now);
                continue;
            }
            stranded.AddRange(ScrapTrains(line));
            (line.Stations, line.Loop, line.Trains) = ([.. was.Stops], was.Loop, was.Vehicles);
            line.Rebuild(_buildings);
            SpawnTrains(line, now);
        }
        foreach (var line in others)
        {
            stranded.AddRange(ScrapTrains(line));
            Network.Lines.Remove(line);
        }
        foreach (var was in missing) AddLine([.. was.Stops], was.Loop, was.Vehicles, was.Color, now);
        NetworkChanged();
        ResettleRiders(stranded, now);

        static bool Same(MetroLine line, SavedLine was) => line.Loop == was.Loop && line.Stations.SequenceEqual(was.Stops);
    }

    private void AddLine(List<int> ids, bool loop, int trains, int color, double now)
    {
        var line = new MetroLine { Id = _nextLineId++, Color = color, Stations = ids, Loop = loop, Trains = Math.Clamp(trains, MetroNetwork.MinTrains, MetroNetwork.MaxTrains) };
        line.Rebuild(_buildings);
        Network.Lines.Add(line);
        SpawnTrains(line, now);
    }

    /// <summary>Lines whose player wants more trains get one a minute.</summary>
    private void FillLines(double now)
    {
        foreach (var line in Network.Lines)
            if (_trains.Values.Count(t => t.Line == line.Id && !t.Retire) < line.Trains) AddTrain(line, now);
    }

    /// <summary>One more train for a line that is running, at the station where the gap is widest; it takes on who waits there.</summary>
    private void AddTrain(MetroLine line, double now)
    {
        var len = line.Route.Length;
        var running = new List<double>();
        foreach (var t in _trains.Values)
            if (t.Line == line.Id && !t.Retire) running.Add(line.Arrives[t.Pos] + (t.Away ? now - t.DepartedAt : t.Dwelling ? 0 : now - t.ArrivesAt));
        var waiting = new int[len];
        for (var i = 0; i < len; i++)
            if (Network.Platforms.TryGetValue(line.Route[i], out var q)) waiting[i] = q.Count(r => r.Line == line.Id && r.BoardPos == i);
        var train = new MetroTrain { Id = _nextTrainId++, Line = line.Id, Pos = WidestGap.Find(line.Arrives, waiting, running, line.CycleSeconds) };
        _trains[train.Id] = train;
        TrainBoard(train, now);
    }

    /// <summary>All the trains of a line that has none, spread evenly.</summary>
    private void SpawnTrains(MetroLine line, double now)
    {
        var len = line.Route.Length;
        for (var i = 0; i < line.Trains; i++)
        {
            var along = i * len / (float)line.Trains;
            var pos = (int)along % len;
            var t = new MetroTrain { Id = _nextTrainId++, Line = line.Id, Pos = pos, Dwelling = true };
            _trains[t.Id] = t;
            _trainEvents.Enqueue(t.Id, now + FirstTrainSeconds + (along - (int)along) * line.SegSeconds[pos]);
        }
    }

    /// <summary>Takes a line's trains away at once; returns who was on board and the station each is put off at.</summary>
    private List<(MetroRider rider, int station)> ScrapTrains(MetroLine line)
    {
        var off = new List<(MetroRider, int)>();
        foreach (var t in _trains.Values.Where(t => t.Line == line.Id).ToList())
        {
            _trains.Remove(t.Id);
            foreach (var r in t.Riders) off.Add((r, line.Route[t.Pos]));
        }
        return off;
    }

    /// <summary>After the network changed: everyone put off a train or standing on a platform finds a new way, or gives up.</summary>
    private void ResettleRiders(List<(MetroRider rider, int station)> stranded, double now)
    {
        foreach (var l in Network.Lines) l.Waiting = 0;
        foreach (var (station, q) in Network.Platforms)
        {
            var keep = 0;
            for (var i = 0; i < q.Count; i++)
            {
                var r = q[i];
                if (!float.IsFinite(Network.Plan(station, r.DestStation, out var leg)))
                {
                    Strand(r, station);
                    continue;
                }
                (r.Line, r.BoardPos, r.AlightPos) = leg;
                Network.Line(r.Line)!.Waiting++;
                q[keep++] = r;
            }
            q.RemoveRange(keep, q.Count - keep);
        }
        foreach (var (r, station) in stranded) ArriveAtStation(r, station, now);
    }

    /// <summary>All trains for drawing, interpolated along their tunnels.</summary>
    public void Snapshot(List<MetroTrainView> into, double now)
    {
        into.Clear();
        foreach (var t in _trains.Values)
        {
            if (Network.Line(t.Line) is not { } line || t.Pos >= line.Route.Length) continue;
            var len = line.Route.Length;
            if (t.Away)
            {
                // half the time outward, half of it back
                var side = Edge.SideOf(Grid.Index(_stations.Cell(line.Route[t.Pos])));
                var along = (float)Math.Clamp((now - t.DepartedAt) / MetroNetwork.OffMapSeconds, 0, 1) * 2;
                var out1 = (along < 1 ? along : 2 - along) * MetroNetwork.OffMapCells / 2 * Grid.CellMeters;
                into.Add(new MetroTrainView
                {
                    X = line.X[t.Pos] + Dirs.Offsets[(int)side].X * out1, Z = line.Z[t.Pos] + Dirs.Offsets[(int)side].Y * out1,
                    Heading = (int)(along < 1 ? side : side.Opposite()) * MathF.PI / 2, Id = t.Id, Line = line.Id, Color = line.Color, Riders = t.Riders.Count,
                });
                continue;
            }
            // standing: face the next station; moving: somewhere between the last one and this one
            var hop = line.Track[t.Dwelling ? t.Pos : (t.Pos - 1 + len) % len];
            var f = t.Dwelling ? 0f : (float)Math.Clamp((now - t.DepartedAt) / Math.Max(1e-3, t.ArrivesAt - t.DepartedAt), 0, 1);
            var (at, way) = (hop.At(f), hop.Direction(f));
            into.Add(new MetroTrainView
            {
                X = at.X, Z = at.Y,
                Heading = MathF.Atan2(way.Y, way.X),
                Id = t.Id, Line = line.Id, Color = line.Color, Riders = t.Riders.Count, AtStation = t.Dwelling,
            });
        }
    }

    // ---- lines to the outside ----

    /// <summary>Lines that run to the outside.</summary>
    public int OutsideLines => Network.Lines.Count(l => PortalOf(l) >= 0);

    /// <summary>The portal a line runs to, or -1.</summary>
    public int PortalOf(MetroLine line) => _stations.IsPortal(line.Stations[0]) ? line.Stations[0] : _stations.IsPortal(line.Stations[^1]) ? line.Stations[^1] : -1;

    /// <summary>Adds the stations that trains from near this door go to.</summary>
    internal void RidesFrom(Doorsteps door, List<RideEnd> into)
    {
        foreach (var to in Network.Served)
        {
            if (_stations.Station(to) is not { } s || !_stations.IsOpen(to)) continue;
            var best = float.PositiveInfinity;
            foreach (var from in Network.Served)
                if (_stations.OnFoot(door, from)) best = Math.Min(best, Network.Plan(from, to, out _) + _onFoot.Seconds(door, _stations.Stop(from)!.Value));
            if (float.IsFinite(best)) into.Add(new(s.Cell, MetroNetwork.WalkRadiusCells, best));
        }
    }

    // ---- riders ----

    /// <summary>Best door-to-door physics seconds by metro, or +inf; also the stations to walk to and from.</summary>
    internal float Seconds(Doorsteps from, Doorsteps to, out RidePlan plan)
    {
        plan = RidePlan.ByMetro(-1, -1);
        if (Network.Lines.Count == 0) return float.PositiveInfinity;
        _nearFrom.Clear();
        _nearTo.Clear();
        foreach (var id in Network.Served)
        {
            if (_stations.OnFoot(from, id)) _nearFrom.Add(id);
            if (_stations.OnFoot(to, id)) _nearTo.Add(id);
        }
        var best = float.PositiveInfinity;
        foreach (var b in _nearTo)
        foreach (var a in _nearFrom)
        {
            if (a == b) continue;
            var total = Network.Plan(a, b, out _) + _onFoot.Seconds(from, _stations.Stop(a)!.Value) + _onFoot.Seconds(to, _stations.Stop(b)!.Value);
            if (total < best)
            {
                best = total;
                plan = RidePlan.ByMetro(a, b);
            }
        }
        return best;
    }

    /// <summary>A rider sets off on foot from <see cref="MetroRider.From"/>.</summary>
    internal void SetOut(MetroRider r, int station, double now)
    {
        var (walk, from, to) = _onFoot.SetOut(r.From, r.FromStop ? WalkEndKind.Stop : WalkEndKind.Door, _stations.Stop(station)!.Value, now);
        // while walking, Line holds the station being walked to
        _walkToStation.Enqueue(r with { Line = station, FootLeft = now, FootFrom = from, FootTo = to }, now + walk);
    }

    /// <summary>On foot at a station: walk out if this is the last one, otherwise join the platform for the next train.</summary>
    private void ArriveAtStation(MetroRider r, int station, double now)
    {
        if (_stations.Stop(station) is not { } s)
        {
            Strand(r, station);
            return;
        }
        if (station == r.DestStation)
        {
            if (r.Onward is { } plan)
            {
                _report(new ToBus(r.Token, station, DriveFrom(station, r), r.Dest, r.Start, plan, now));
                return;
            }
            var (walk, from, to) = _onFoot.SetOut(s, r.Dest, WalkEndKind.Door, now);
            Network.InTransit.Enqueue(new(r.Token, (float)(now + walk - r.Start), from, to, now), now + walk);
            return;
        }
        if (!float.IsFinite(Network.Plan(station, r.DestStation, out var leg)))
        {
            Strand(r, station);
            return;
        }
        (r.Line, r.BoardPos, r.AlightPos) = leg;
        r.WaitingSince = now;
        if (!Network.Platforms.TryGetValue(station, out var q)) Network.Platforms[station] = q = [];
        q.Add(r);
        Network.Line(r.Line)!.Waiting++;
    }

    /// <summary>Gave up on the metro: on from the station some other way, like a bus rider from the stop. The time already lost stays in the commute.</summary>
    private void Strand(MetroRider r, int station) => _report(new Stranded(r.Token, DriveFrom(station, r), r.Dest.Cell, r.Start));

    private void StrandAt(int accessCell, MetroRider r) => _report(new Stranded(r.Token, DoorOr(accessCell, r), r.Dest.Cell, r.Start));

    private int DriveFrom(int station, MetroRider r) => DoorOr(_stations.Station(station)?.AccessCell ?? -1, r);

    /// <summary>The station's road access, or where the trip began when the station has none.</summary>
    private int DoorOr(int accessCell, MetroRider r) => accessCell >= 0 && _roads.Lanes[accessCell] > 0 ? accessCell : r.From.Cell;

    // ---- per tick / per minute / per day ----

    public void Step(double now)
    {
        while (_walkToStation.TryPeek(out var r, out var at) && at <= now)
        {
            _walkToStation.Dequeue();
            ArriveAtStation(r, r.Line, now);
        }
        while (Network.InTransit.TryPeek(out var done, out var at) && at <= now)
        {
            Network.InTransit.Dequeue();
            _report(new RideArrived(done.Token, done.Travel));
        }
        while (_trainEvents.TryPeek(out var id, out var at) && at <= now)
        {
            _trainEvents.Dequeue();
            if (!_trains.TryGetValue(id, out var t)) continue;
            if (t.Away) TrainBoard(t, now);
            else if (t.Dwelling) TrainDepart(t, now);
            else TrainArrive(t, now);
        }
    }

    private void TrainDepart(MetroTrain t, double now)
    {
        var line = Network.Line(t.Line)!;
        if (t.Retire)
        {
            _trains.Remove(t.Id);
            foreach (var r in t.Riders) ArriveAtStation(r, line.Route[t.Pos], now);
            return;
        }
        var from = t.Pos;
        line.LastDeparture[from] = now;
        t.Pos = (from + 1) % line.Route.Length;
        t.Dwelling = false;
        t.DepartedAt = now;
        t.ArrivesAt = now + line.SegSeconds[from];
        _trainEvents.Enqueue(t.Id, t.ArrivesAt);
    }

    private void TrainArrive(MetroTrain t, double now)
    {
        var line = Network.Line(t.Line)!;
        var station = line.Route[t.Pos];
        var moved = 0;
        for (var i = t.Riders.Count - 1; i >= 0; i--)
        {
            var r = t.Riders[i];
            if (r.AlightPos != t.Pos && !t.Retire) continue;
            t.Riders.RemoveAt(i);
            moved++;
            ArriveAtStation(r, station, now);
        }
        if (t.Retire)
        {
            _trains.Remove(t.Id);
            return;
        }
        t.Moved = moved;
        if (!_stations.IsPortal(station))
        {
            TrainBoard(t, now);
            return;
        }
        // on beyond the edge and back; those who wait at the portal board when it returns
        t.Away = true;
        t.DepartedAt = now;
        _trainEvents.Enqueue(t.Id, now + MetroNetwork.OffMapSeconds);
    }

    private void TrainBoard(MetroTrain t, double now)
    {
        var line = Network.Line(t.Line)!;
        var station = line.Route[t.Pos];
        var moved = t.Moved;
        t.Away = false;
        if (Network.Platforms.TryGetValue(station, out var q) && q.Count > 0)
        {
            var keep = 0;
            for (var i = 0; i < q.Count; i++)
            {
                var r = q[i];
                if (r.Line == line.Id && r.BoardPos == t.Pos && t.Riders.Count < MetroNetwork.TrainCapacity)
                {
                    if (!r.Paid)
                    {
                        Network.RidersToday++;
                        line.FaresToday++;
                    }
                    r.Paid = true;
                    t.Riders.Add(r);
                    line.RidersToday++;
                    line.Waiting--;
                    moved++;
                    if (_boardings.TryGetValue(station, out var s)) s.BoardedToday++;
                }
                else q[keep++] = r;
            }
            q.RemoveRange(keep, q.Count - keep);
        }
        var load = t.Riders.Count / (float)MetroNetwork.TrainCapacity;
        line.PeakLoadToday = Math.Max(line.PeakLoadToday, load);
        line.LoadSumToday += load;
        line.LoadCountToday++;
        t.Dwelling = true;
        var ready = now + MetroNetwork.DwellSeconds + MetroNetwork.BoardSeconds * moved;
        // a train that has caught up with the one ahead holds, so the line stays evenly spaced
        var spacing = LeastGap * line.CycleSeconds / line.Trains;
        ready = Math.Max(ready, Math.Min(line.LastDeparture[t.Pos] + spacing, now + MetroNetwork.MaxHoldSeconds));
        _trainEvents.Enqueue(t.Id, ready);
    }

    public void Minute(double now)
    {
        FillLines(now);
        if (Network.Platforms.Count == 0) return;
        foreach (var (station, q) in Network.Platforms)
        {
            var keep = 0;
            for (var i = 0; i < q.Count; i++)
            {
                if (now - q[i].WaitingSince > MetroNetwork.MaxWaitSeconds)
                {
                    RidersGaveUp++;
                    if (Network.Line(q[i].Line) is { } l) l.Waiting--;
                    Strand(q[i], station);
                }
                else q[keep++] = q[i];
            }
            q.RemoveRange(keep, q.Count - keep);
        }
    }

    public TransitDay CloseDay()
    {
        var day = new TransitDay((long)Network.RidersToday * MetroNetwork.Fare,
            (long)Network.TotalTrains * MetroNetwork.TrainUpkeep + (long)Network.TunnelCells * MetroNetwork.TunnelUpkeepPerCell);
        Network.RidersYesterday = Network.RidersToday;
        Network.RidersToday = 0;
        foreach (var l in Network.Lines)
        {
            l.RidersYesterday = l.RidersToday;
            l.RidersToday = 0;
            l.IncomeYesterday = (long)l.FaresToday * MetroNetwork.Fare;
            l.FaresToday = 0;
            l.CostYesterday = Network.DailyCost(l);
            l.PeakLoadYesterday = l.PeakLoadToday;
            l.PeakLoadToday = 0;
            l.AvgLoadYesterday = l.AvgLoadToday;
            l.LoadSumToday = 0;
            l.LoadCountToday = 0;
        }
        foreach (var b in _boardings.Values)
        {
            b.BoardedYesterday = b.BoardedToday;
            b.BoardedToday = 0;
        }
        Network.Bump();
        return day;
    }
}
