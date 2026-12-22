namespace OpenCity.Sim;

/// <summary>Metro stations, lines and the trains that run them; riders wait on platforms and board in order.</summary>
public sealed partial class SimWorld
{
    private sealed class MetroTrain
    {
        public int Id, Line, Color;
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

    private readonly Dictionary<int, MetroTrain> _trains = [];
    private readonly PriorityQueue<int, double> _trainEvents = new();
    private readonly PriorityQueue<MetroRider, double> _walkToStation = new();
    private readonly List<int> _nearFromStations = [], _nearToStations = [];
    private int _nextTrainId, _nextMetroLineId;

    public int TrainsOut => _trains.Count;
    public int MaxTrainLoad => _trains.Count == 0 ? 0 : _trains.Values.Max(t => t.Riders.Count);
    /// <summary>Riders walking to or from a station, waiting, or on board.</summary>
    public int MetroTripsInProgress => _walkToStation.Count + Metro.InTransit.Count + Metro.WaitingTotal + _trains.Values.Sum(t => t.Riders.Count);
    /// <summary>Riders who gave up waiting and drove instead (running total).</summary>
    public int MetroRidersGaveUp { get; private set; }

    // ---- player actions ----

    /// <summary>Pays for metro works in cash or with a bond; false (and the player is told) when that is not possible.</summary>
    internal bool Pay(long cost, bool bond)
    {
        if (cost <= 0 || (bond ? Budget.IssueBond(cost) : Budget.TrySpend(cost))) return true;
        Emit(SimEvent.NotEnoughMoney);
        return false;
    }

    /// <summary>Whether a station may stand here, money aside.</summary>
    public bool CanPlaceStation(Int2 cell) =>
        CanPlace(cell, BuildingKind.MetroStation);

    /// <summary>Lines whose track passes under this cell.</summary>
    public List<int> MetroLinesUnder(Int2 cell) => Metro.Lines.Where(l => HopUnder(l, cell) >= 0).Select(l => l.Id).ToList();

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

    /// <summary>Puts a station that stands on the track of other lines between the two stops it lies between. The tunnel is there already, so nothing is paid.</summary>
    private void JoinLinesUnder(Building station)
    {
        var joining = Metro.Lines.Where(l => !l.Stations.Contains(station.Id)).Select(l => (line: l, hop: HopUnder(l, station.Cell))).Where(j => j.hop >= 0).ToList();
        if (joining.Count == 0) return;
        var stranded = new List<(MetroRider, int)>();
        foreach (var (line, hop) in joining)
        {
            stranded.AddRange(ScrapTrains(line));
            line.Stations.Insert(hop + 1, station.Id);
            line.Rebuild(Buildings);
            SpawnTrains(line, 0);
        }
        TouchMetro();
        ResettleRiders(stranded);
    }

    public bool PlaceStation(Int2 cell, bool bond = false)
    {
        if (!CanPlaceStation(cell))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Pay(MetroNetwork.StationCost, bond)) return false;
        var station = PutStop(cell, BuildingKind.MetroStation);
        TouchMetro();
        JoinLinesUnder(station);
        Emit(SimEvent.Built);
        return true;
    }

    private Building PutStop(Int2 cell, BuildingKind kind)
    {
        var i = Grid.Index(cell);
        if (BuildingAt[i] >= 0) Demolish(BuildingAt[i]);
        Zones[i] = ZoneType.None;
        LowDensity[i] = false;
        Industry[i] = IndustryKind.None;
        var b = NewBuilding(cell, kind, ZoneType.None, 1);
        BuildingAt[i] = b.Id;
        b.AccessCell = FindAccess(b);
        return b;
    }

    /// <summary>Price of a new line: each station-to-station hop that no line tunnels yet, by its length in cells, the portals it needs, and the first trains. 0 when the line is not valid.</summary>
    public long QuoteMetroLine(Int2[] stations, bool loop) =>
        MetroStations(stations, ref loop) is { } ids ? MetroLineCost(ids, loop) : 0;

    /// <summary>What a new line would add to the daily expenses. 0 when the line is not valid.</summary>
    public long QuoteMetroLineDaily(Int2[] stations, bool loop) =>
        MetroStations(stations, ref loop) is { } ids ? NewTunnelCells(ids, loop) * MetroNetwork.TunnelUpkeepPerCell + MetroNetwork.DefaultTrains * MetroNetwork.TrainUpkeep
            + ids.Count(id => id < 0) * (long)MetroNetwork.StationUpkeep : 0;

    /// <summary>Riders a day whose fares would carry a new line together with its stations that no line serves yet. 0 when the line is not valid.</summary>
    public int QuoteMetroLineBreakEven(Int2[] stations, bool loop)
    {
        var asked = loop;
        if (MetroStations(stations, ref asked) is not { } ids) return 0;
        var idle = ids.Distinct().Count(id => id >= 0 && !Metro.Served.Contains(id));
        return (int)Math.Ceiling((QuoteMetroLineDaily(stations, loop) + (long)idle * MetroNetwork.StationUpkeep) / (double)MetroNetwork.Fare);
    }

    /// <summary>New line through existing stations, in order; a free cell on the edge of the map as its first or last stop becomes a portal. A loop carries on from the last station to the first; otherwise trains turn round at the ends.</summary>
    public bool CreateMetroLine(Int2[] stations, bool loop, bool bond = false)
    {
        if (MetroStations(stations, ref loop) is not { } ids || Metro.Lines.Count >= MetroNetwork.MaxLines)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Pay(MetroLineCost(ids, loop), bond)) return false;
        BuildPortals(ids);
        AddMetroLine(ids, loop, MetroNetwork.DefaultTrains, Metro.FreeColorOrDefault());
        TouchMetro();
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>Lines that stop short at this station and can be drawn on from it.</summary>
    public List<int> LinesEndingAt(Int2 cell) =>
        BuildingOn(cell) is { Kind: BuildingKind.MetroStation } s
            ? Metro.Lines.Where(l => !l.Loop && (l.Stations[0] == s.Id || l.Stations[^1] == s.Id)).Select(l => l.Id).ToList() : [];

    /// <summary>
    /// The stops of a line drawn on through these stations, the first being the end it goes on from; null when that is
    /// not possible. It may not call twice at a station, except that reaching its other end closes the loop.
    /// </summary>
    private List<int>? Extended(MetroLine line, Int2[] way, out bool loop)
    {
        loop = false;
        if (way.Length < 2 || !Array.TrueForAll(way, Grid.InBounds) || !LinesEndingAt(way[0]).Contains(line.Id)) return null;
        var old = line.Stations.Select(StopCell).ToList();
        if (old[^1] != way[0]) old.Reverse();
        var cells = old.Concat(way.Skip(1)).ToArray();
        loop = cells.Length > 3 && cells[0] == cells[^1];
        if (cells.Skip(loop ? 1 : 0).Distinct().Count() != cells.Length - (loop ? 1 : 0) || MetroStations(cells, ref loop) is not { } ids) return null;
        // keep the order the line had, so it goes on from either end
        if (line.Stations[^1] != ids[old.Count - 1] && !loop) ids.Reverse();
        return ids;
    }

    /// <summary>What drawing a line on would cost: the new tunnels and portal, no trains. Null when it cannot be done.</summary>
    public MetroWorks? QuoteMetroExtension(int lineId, Int2[] way)
    {
        if (Metro.Line(lineId) is not { } line || Extended(line, way, out var loop) is not { } ids) return null;
        var (cells, portals) = (NewTunnelCells(ids, loop), ids.Count(id => id < 0));
        var daily = cells * MetroNetwork.TunnelUpkeepPerCell + portals * (long)MetroNetwork.StationUpkeep;
        var idle = ids.Count(id => id >= 0 && !Metro.Served.Contains(id));
        return new MetroWorks(portals * (long)MetroNetwork.PortalCost + cells * MetroNetwork.LineCostPerCell, daily,
            (int)Math.Ceiling((daily + (long)idle * MetroNetwork.StationUpkeep) / (double)MetroNetwork.Fare));
    }

    /// <summary>Draws a line on from one of its ends; its colour and its trains stay, and only what is new is paid for.</summary>
    public bool ExtendMetroLine(int lineId, Int2[] way, bool bond = false)
    {
        if (QuoteMetroExtension(lineId, way) is not { } works || Metro.Line(lineId) is not { } line || Extended(line, way, out var loop) is not { } ids)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Pay(works.Cost, bond)) return false;
        var stranded = ScrapTrains(line);
        BuildPortals(ids);
        (line.Stations, line.Loop) = (ids, loop);
        line.Rebuild(Buildings);
        SpawnTrains(line, 0);
        TouchMetro();
        ResettleRiders(stranded);
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>Each train added is bought; taking trains away refunds nothing.</summary>
    public void SetMetroTrains(int lineId, int count, bool bond = false)
    {
        if (Metro.Line(lineId) is not { } line) return;
        count = Math.Clamp(count, MetroNetwork.MinTrains, MetroNetwork.MaxTrains);
        if (!Pay((long)(count - line.Trains) * MetroNetwork.TrainCost, bond)) return;
        line.Trains = count;
        var active = 0;
        foreach (var t in _trains.Values)
            if (t.Line == lineId && !t.Retire) active++;
        if (active < line.Trains) SpawnTrains(line, active);
        else
            foreach (var t in _trains.Values)
            {
                if (active <= line.Trains) break;
                if (t.Line != lineId || t.Retire) continue;
                t.Retire = true;
                active--;
            }
        TouchMetro();
    }

    /// <summary>What is lost when the line is deleted. 0 when there is no such line.</summary>
    public long MetroLineWorth(int lineId) => Metro.Line(lineId) is { } line ? Metro.Worth(line) : 0;

    public void DeleteMetroLine(int lineId)
    {
        if (Metro.Line(lineId) is not { } line) return;
        var stranded = ScrapTrains(line);
        Metro.Lines.Remove(line);
        TouchMetro();
        ResettleRiders(stranded);
    }

    /// <summary>A two-station back-and-forth line; fails when the two are already joined directly.</summary>
    public bool ConnectMetro(Int2 a, Int2 b)
    {
        if (BuildingOn(a) is not { Kind: BuildingKind.MetroStation } sa || BuildingOn(b) is not { Kind: BuildingKind.MetroStation } sb || sa.Id == sb.Id || Metro.Connected(sa.Id, sb.Id))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        return CreateMetroLine([a, b], false);
    }

    /// <summary>All trains for drawing, interpolated along their tunnels.</summary>
    public void SnapshotTrains(List<MetroTrainView> into)
    {
        into.Clear();
        var now = Clock.PhysicsSeconds;
        foreach (var t in _trains.Values)
        {
            if (Metro.Line(t.Line) is not { } line || t.Pos >= line.Route.Length) continue;
            var len = line.Route.Length;
            if (t.Away)
            {
                // half the time outward, half of it back
                var side = GateSide(Grid.Index(StopCell(line.Route[t.Pos])));
                var along = (float)Math.Clamp((now - t.DepartedAt) / MetroNetwork.OffMapSeconds, 0, 1) * 2;
                var out1 = (along < 1 ? along : 2 - along) * MetroNetwork.OffMapCells / 2 * Grid.CellMeters;
                into.Add(new MetroTrainView
                {
                    X = line.X[t.Pos] + Dirs.Offsets[(int)side].X * out1, Z = line.Z[t.Pos] + Dirs.Offsets[(int)side].Y * out1,
                    Heading = (int)(along < 1 ? side : side.Opposite()) * MathF.PI / 2, Line = line.Id, Color = line.Color, Riders = t.Riders.Count,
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
                Line = line.Id, Color = line.Color, Riders = t.Riders.Count, AtStation = t.Dwelling,
            });
        }
    }

    /// <summary>Lines or stations changed: plan routes afresh and spread the land value of the stations in use.</summary>
    private void TouchMetro()
    {
        Metro.Touch();
        RecomputeStationBonus();
        RevalueLand();
    }

    private void RecomputeStationBonus()
    {
        Array.Clear(_stationBonus);
        const int radius = MetroNetwork.WalkRadiusCells;
        foreach (var id in Metro.Served)
        {
            if (Station(id) is not { } s) continue;
            for (var dy = -radius; dy <= radius; dy++)
            for (var dx = -radius + Math.Abs(dy); dx <= radius - Math.Abs(dy); dx++)
                if (Grid.InBounds(new Int2(s.Cell.X + dx, s.Cell.Y + dy))) _stationBonus[Grid.Index(s.Cell.X + dx, s.Cell.Y + dy)] = MetroNetwork.StationLandBonus;
        }
    }

    // ---- lines and trains ----

    /// <summary>Stop ids under the clicked cells (see <see cref="PlannedPortal"/>), or null when that is not a line: off a station, fewer than two of them, or a portal in the wrong place.</summary>
    private List<int>? MetroStations(Int2[] cells, ref bool loop)
    {
        var ids = new List<int>();
        foreach (var c in cells)
        {
            if (!Grid.InBounds(c)) return null;
            int id;
            if (Stop(BuildingAt[Grid.Index(c)]) is { } s) id = s.Id;
            else if (CanPlacePortal(c)) id = PlannedPortal(c);
            else return null;
            if (ids.Count == 0 || ids[^1] != id) ids.Add(id);
        }
        if (ids.Count > 1 && ids[0] == ids[^1])
        {
            ids.RemoveAt(ids.Count - 1);
            loop = true;
        }
        if (ids.Count < 2) return null;
        if (ids.Count == 2) loop = false;
        return PortalsFit(ids, loop) ? ids : null;
    }

    private long MetroLineCost(List<int> ids, bool loop) =>
        ids.Count(id => id < 0) * (long)MetroNetwork.PortalCost + NewTunnelCells(ids, loop) * MetroNetwork.LineCostPerCell + MetroNetwork.DefaultTrains * MetroNetwork.TrainCost;

    private long NewTunnelCells(List<int> ids, bool loop)
    {
        var seen = new HashSet<(int, int)>();
        long cells = 0;
        for (var i = 0; i + 1 < ids.Count || (loop && i < ids.Count); i++)
        {
            int a = ids[i], b = ids[(i + 1) % ids.Count];
            if (!seen.Add((Math.Min(a, b), Math.Max(a, b))) || Metro.Connected(a, b)) continue;
            cells += StopCell(a).ManhattanTo(StopCell(b));
        }
        return cells;
    }

    private MetroLine AddMetroLine(List<int> ids, bool loop, int trains, int color)
    {
        var line = new MetroLine { Id = _nextMetroLineId++, Color = color, Stations = ids, Loop = loop, Trains = Math.Clamp(trains, MetroNetwork.MinTrains, MetroNetwork.MaxTrains) };
        line.Rebuild(Buildings);
        Metro.Lines.Add(line);
        SpawnTrains(line, 0);
        return line;
    }

    private void SpawnTrains(MetroLine line, int from)
    {
        var len = line.Route.Length;
        var now = Clock.PhysicsSeconds;
        for (var i = from; i < line.Trains; i++)
        {
            var along = i * len / (float)line.Trains;
            var pos = (int)along % len;
            var t = new MetroTrain { Id = _nextTrainId++, Line = line.Id, Color = line.Color, Pos = pos, Dwelling = true };
            _trains[t.Id] = t;
            _trainEvents.Enqueue(t.Id, now + 1 + (along - (int)along) * line.SegSeconds[pos]);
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

    /// <summary>After the network changed: everyone put off a train or standing on a platform finds a new way, or drives.</summary>
    private void ResettleRiders(List<(MetroRider rider, int station)> stranded)
    {
        var now = Clock.PhysicsSeconds;
        foreach (var l in Metro.Lines) l.Waiting = 0;
        foreach (var (station, q) in Metro.Platforms)
        {
            var keep = 0;
            for (var i = 0; i < q.Count; i++)
            {
                var r = q[i];
                if (!float.IsFinite(Metro.Plan(station, r.DestStation, out var leg)))
                {
                    MetroFallback(r, station);
                    continue;
                }
                (r.Line, r.BoardPos, r.AlightPos) = leg;
                Metro.Line(r.Line)!.Waiting++;
                q[keep++] = r;
            }
            q.RemoveRange(keep, q.Count - keep);
        }
        foreach (var (r, station) in stranded) ArriveAtStation(r, station, now);
    }

    /// <summary>A demolished station or portal leaves its lines; a line left with fewer than two stops, or none in the city, goes too.</summary>
    private void RemoveMetroStation(Building station)
    {
        var id = station.Id;
        var stranded = new List<(MetroRider, int)>();
        foreach (var line in Metro.Lines.Where(l => l.Stations.Contains(id)).ToList())
        {
            stranded.AddRange(ScrapTrains(line));
            line.Stations.RemoveAll(s => s == id);
            for (var i = line.Stations.Count - 1; i > 0; i--)
                if (line.Stations[i] == line.Stations[i - 1]) line.Stations.RemoveAt(i);
            if (line.Loop && line.Stations.Count > 1 && line.Stations[0] == line.Stations[^1]) line.Stations.RemoveAt(line.Stations.Count - 1);
            if (line.Stations.Count < 2 || line.Stations.TrueForAll(IsPortal))
            {
                Metro.Lines.Remove(line);
                continue;
            }
            if (line.Stations.Count == 2) line.Loop = false;
            line.Rebuild(Buildings);
            SpawnTrains(line, 0);
        }
        Metro.Platforms.Remove(id, out var platform);
        TouchMetro();
        ResettleRiders(stranded);
        // the station's own access road is where its stranded riders set off from
        foreach (var r in platform ?? []) DriveOn(r.Token, MetroDriveFrom(station, r), r.DestCell, r.Start);
    }

    // ---- riders ----

    private float WalkSeconds(int cell, Building station) =>
        cell == OffMap ? 0 : station.Cell.ManhattanTo(Grid.FromIndex(cell)) * Grid.CellMeters / MetroNetwork.WalkSpeed;

    private Building? Station(int id) => Buildings.ElementAtOrDefault(id) is { Kind: BuildingKind.MetroStation } s ? s : null;

    /// <summary>Best door-to-door physics seconds by metro, or +inf; also the stations to walk to and from.</summary>
    private float MetroSeconds(int from, int to, out int s1, out int s2)
    {
        s1 = s2 = -1;
        if (Metro.Lines.Count == 0) return float.PositiveInfinity;
        _nearFromStations.Clear();
        _nearToStations.Clear();
        foreach (var id in Metro.Served)
        {
            if (OnFoot(from, id)) _nearFromStations.Add(id);
            if (OnFoot(to, id)) _nearToStations.Add(id);
        }
        var best = float.PositiveInfinity;
        foreach (var b in _nearToStations)
        foreach (var a in _nearFromStations)
        {
            if (a == b) continue;
            var total = Metro.Plan(a, b, out _) + WalkSeconds(from, Buildings[a]!) + WalkSeconds(to, Buildings[b]!);
            if (total < best)
            {
                best = total;
                (s1, s2) = (a, b);
            }
        }
        return best;
    }

    /// <summary>Whether someone at this end of a trip can walk to the stop: from outside that is every portal, from within the city never one.</summary>
    private bool OnFoot(int cell, int stop) =>
        cell == OffMap ? IsPortal(stop)
            : Buildings[stop] is { Kind: BuildingKind.MetroStation } s && s.Cell.ManhattanTo(Grid.FromIndex(cell)) <= MetroNetwork.WalkRadiusCells;

    internal void StartMetroTrip(int token, int from, int to, int s1, int s2, double now, TransitPlan? onward = null)
    {
        var r = new MetroRider { Token = token, From = from, DestStation = s2, DestCell = to, Start = now, Onward = onward };
        // while walking, Line holds the station being walked to
        _walkToStation.Enqueue(r with { Line = s1 }, now + WalkSeconds(from, Buildings[s1]!));
    }

    /// <summary>On foot at a station: walk out if this is the last one, otherwise join the platform for the next train.</summary>
    private void ArriveAtStation(MetroRider r, int station, double now)
    {
        if (Stop(station) is not { } s)
        {
            MetroFallback(r, station);
            return;
        }
        if (station == r.DestStation)
        {
            if (r.Onward is { } plan)
            {
                ChangeToBus(r, s, plan, now);
                return;
            }
            var walk = WalkSeconds(r.DestCell, s);
            Metro.InTransit.Enqueue((r.Token, (float)(now + walk - r.Start)), now + walk);
            return;
        }
        if (!float.IsFinite(Metro.Plan(station, r.DestStation, out var leg)))
        {
            MetroFallback(r, station);
            return;
        }
        (r.Line, r.BoardPos, r.AlightPos) = leg;
        r.WaitingSince = now;
        if (!Metro.Platforms.TryGetValue(station, out var q)) Metro.Platforms[station] = q = [];
        q.Add(r);
        Metro.Line(r.Line)!.Waiting++;
    }

    /// <summary>Gave up on the metro: drive from the station, like a bus rider from the stop. The time already lost stays in the commute.</summary>
    private void MetroFallback(MetroRider r, int station) =>
        DriveOn(r.Token, MetroDriveFrom(Station(station), r), r.DestCell, r.Start);

    /// <summary>The station's road access, or where the trip began when the station has none.</summary>
    private int MetroDriveFrom(Building? station, MetroRider r) =>
        station is { AccessCell: >= 0 } && Roads.Lanes[station.AccessCell] > 0 ? station.AccessCell : r.From;

    // ---- per tick / per minute / per day ----

    private void StepMetro()
    {
        var now = Clock.PhysicsSeconds;
        while (_walkToStation.TryPeek(out var r, out var at) && at <= now)
        {
            _walkToStation.Dequeue();
            ArriveAtStation(r, r.Line, now);
        }
        while (Metro.InTransit.TryPeek(out var done, out var at) && at <= now)
        {
            Metro.InTransit.Dequeue();
            FinishTrip(done.owner, false, done.travel);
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
        var line = Metro.Line(t.Line)!;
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
        var line = Metro.Line(t.Line)!;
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
        if (!IsPortal(station))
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
        var line = Metro.Line(t.Line)!;
        var station = line.Route[t.Pos];
        var moved = t.Moved;
        t.Away = false;
        if (Metro.Platforms.TryGetValue(station, out var q) && q.Count > 0)
        {
            var keep = 0;
            for (var i = 0; i < q.Count; i++)
            {
                var r = q[i];
                if (r.Line == line.Id && r.BoardPos == t.Pos && t.Riders.Count < MetroNetwork.TrainCapacity)
                {
                    if (!r.Paid)
                    {
                        Metro.RidersToday++;
                        line.FaresToday++;
                    }
                    r.Paid = true;
                    t.Riders.Add(r);
                    line.RidersToday++;
                    line.Waiting--;
                    moved++;
                    if (Buildings[station] is { } s) s.BoardedToday++;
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
        var spacing = 0.8 * line.CycleSeconds / line.Trains;
        ready = Math.Max(ready, Math.Min(line.LastDeparture[t.Pos] + spacing, now + MetroNetwork.MaxHoldSeconds));
        _trainEvents.Enqueue(t.Id, ready);
    }

    private void MetroMinute()
    {
        if (Metro.Platforms.Count == 0) return;
        var now = Clock.PhysicsSeconds;
        foreach (var (station, q) in Metro.Platforms)
        {
            var keep = 0;
            for (var i = 0; i < q.Count; i++)
            {
                if (now - q[i].WaitingSince > MetroNetwork.MaxWaitSeconds)
                {
                    MetroRidersGaveUp++;
                    if (Metro.Line(q[i].Line) is { } l) l.Waiting--;
                    MetroFallback(q[i], station);
                }
                else q[keep++] = q[i];
            }
            q.RemoveRange(keep, q.Count - keep);
        }
    }

    private void MetroDaily(ref long income, ref long expense)
    {
        income += (long)Metro.RidersToday * MetroNetwork.Fare;
        expense += (long)Metro.TotalTrains * MetroNetwork.TrainUpkeep + (long)Metro.TunnelCells * MetroNetwork.TunnelUpkeepPerCell;
        Metro.RidersYesterday = Metro.RidersToday;
        Metro.RidersToday = 0;
        foreach (var l in Metro.Lines)
        {
            l.RidersYesterday = l.RidersToday;
            l.RidersToday = 0;
            l.IncomeYesterday = (long)l.FaresToday * MetroNetwork.Fare;
            l.FaresToday = 0;
            l.CostYesterday = Metro.DailyCost(l);
            l.PeakLoadYesterday = l.PeakLoadToday;
            l.PeakLoadToday = 0;
            l.AvgLoadYesterday = l.AvgLoadToday;
            l.LoadSumToday = 0;
            l.LoadCountToday = 0;
        }
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal }) continue;
            b.BoardedYesterday = b.BoardedToday;
            b.BoardedToday = 0;
        }
        Metro.Bump();
    }
}
