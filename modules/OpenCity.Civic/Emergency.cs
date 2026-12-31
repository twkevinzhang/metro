namespace OpenCity.Sim;

/// <summary>A building on fire. <see cref="Attended"/>: an engine is at it and the fire will be out shortly.</summary>
public readonly record struct FireEvent(Int2 Cell, int StartTick, bool Attended);

/// <summary>Someone at a home, a shop or a firm waiting for an ambulance.</summary>
public readonly record struct SickCall(Int2 Cell, int StartTick);

/// <summary>Fire risk and fires, health and emergency calls, and the engines and ambulances that drive out to them.</summary>
public sealed class Emergency
{
    /// <summary>Risk and health are assessed again this often, so that new buildings count and the response maps follow the traffic.</summary>
    public const int AssessMinutes = 60;
    private const int FireFightTicks = CivicSpecs.FireFightMinutes * SimClock.TicksPerGameMinute;
    private const int FireBurnTicks = CivicSpecs.FireBurnMinutes * SimClock.TicksPerGameMinute;
    private const int FireSpreadTicks = CivicSpecs.FireSpreadMinutes * SimClock.TicksPerGameMinute;
    private const int TreatTicks = CivicSpecs.TreatMinutes * SimClock.TicksPerGameMinute;
    private const int CallWaitTicks = CivicSpecs.CallWaitMinutes * SimClock.TicksPerGameMinute;
    private const int MaxFires = 40, MaxCalls = 80, ResponderIdWrap = 50_000_000;

    private enum Duty : byte { AtStation, ToScene, OnScene, Returning }

    private sealed class Responder
    {
        public int Id;
        public int Station;
        /// <summary><see cref="VehicleKinds.FireEngine"/> or <see cref="VehicleKinds.Ambulance"/>.</summary>
        public byte Kind;
        public Duty Duty;
        /// <summary>Building it was sent to, and the road cell next to it.</summary>
        public Int2 Scene;
        public int Dest;
        /// <summary>Tick its work on the scene is done.</summary>
        public long Until;
    }

    private readonly CityMap _map;
    private readonly IReadOnlyList<CivicState?> _states;
    private readonly ITravelTimes _drives;
    private readonly SimClock _clock;
    private readonly Random _rng;
    private readonly Action<ServiceOrder> _send;
    private readonly List<Responder> _responders = [];
    private int _nextResponderId;
    private readonly List<FireEvent> _fires = [];
    /// <summary>For each building on fire the cells of all that caught it one from the other, in that order; and those that have had their chance to spread it.</summary>
    private readonly Dictionary<Int2, List<Int2>> _blazeOf = [];
    private readonly HashSet<Int2> _spread = [];
    private readonly List<SickCall> _calls = [];
    /// <summary>Buildings that can catch fire and those that can call, with running totals of their weights for a weighted draw.</summary>
    private readonly List<int> _fireIds = [], _callIds = [];
    private readonly List<float> _fireCum = [], _callCum = [];
    private float _fireWeight, _callWeight;
    private readonly float[] _dirtNear = new float[Grid.CellCount];
    private float[] _fireMinutes = Unreached(), _ambulanceMinutes = Unreached();
    private float _fireResponseSum, _ambulanceResponseSum;
    private int _fireResponses, _ambulanceResponses;

    internal Emergency(CityMap map, IReadOnlyList<CivicState?> states, ITravelTimes drives, SimClock clock, Random rng, Action<ServiceOrder> send)
    {
        _map = map;
        _states = states;
        _drives = drives;
        _clock = clock;
        _rng = rng;
        _send = send;
    }

    /// <summary>Buildings burning right now.</summary>
    public IReadOnlyList<FireEvent> Fires => _fires;
    /// <summary>The same, with buildings that caught fire from each other taken together.</summary>
    public IEnumerable<IReadOnlyList<Int2>> Blazes => _fires.GroupBy(f => _blazeOf[f.Cell], f => f.Cell).Select(g => g.ToArray());
    public int FiresToday { get; private set; }
    public int FiresOutToday { get; private set; }
    /// <summary>Buildings lost to a fire no engine reached in time.</summary>
    public int BurnedToday { get; private set; }
    public int FiresYesterday { get; private set; }
    public int FiresOutYesterday { get; private set; }
    public int BurnedYesterday { get; private set; }
    /// <summary>Average game minutes from a fire starting to an engine arriving (0 if none arrived).</summary>
    public float FireResponseToday => _fireResponses > 0 ? _fireResponseSum / _fireResponses : 0;
    public float FireResponseYesterday { get; private set; }
    /// <summary>Fire engines away from their station.</summary>
    public int FireEnginesOut => Out(VehicleKinds.FireEngine);

    /// <summary>Emergency calls waiting for an ambulance right now.</summary>
    public IReadOnlyList<SickCall> Calls => _calls;
    public int CallsToday { get; private set; }
    public int TreatedToday { get; private set; }
    /// <summary>Calls no ambulance reached in time.</summary>
    public int MissedToday { get; private set; }
    public int CallsYesterday { get; private set; }
    public int TreatedYesterday { get; private set; }
    public int MissedYesterday { get; private set; }
    /// <summary>Average game minutes from a call to the ambulance arriving (0 if none arrived).</summary>
    public float AmbulanceResponseToday => _ambulanceResponses > 0 ? _ambulanceResponseSum / _ambulanceResponses : 0;
    public float AmbulanceResponseYesterday { get; private set; }
    /// <summary>Ambulances away from their clinic.</summary>
    public int AmbulancesOut => Out(VehicleKinds.Ambulance);
    /// <summary>Occupant-weighted average health of all homes, 0..1.</summary>
    public float HealthRate { get; private set; }

    /// <summary>Estimated game minutes an engine needs from the nearest open fire station to the road at a cell, as traffic is now.</summary>
    public float FireMinutesAt(Int2 cell) => MinutesAt(_fireMinutes, cell);

    /// <summary>Estimated game minutes an ambulance needs from the nearest open clinic to the road at a cell, as traffic is now.</summary>
    public float AmbulanceMinutesAt(Int2 cell) => MinutesAt(_ambulanceMinutes, cell);

    /// <summary>Whether a vehicle is on its way to where it is needed, rather than back.</summary>
    public bool Answers(byte kind, int id)
    {
        foreach (var r in _responders)
            if (r.Id == id && r.Kind == kind) return r.Duty == Duty.ToScene;
        return false;
    }

    private int Out(byte kind)
    {
        var n = 0;
        foreach (var r in _responders)
            if (r.Kind == kind && r.Duty != Duty.AtStation) n++;
        return n;
    }

    // ---- risk and health ----

    /// <summary>
    /// Fire risk of every zoned building (industry, tall buildings, people without schooling, standing derelict and derelict neighbours raise it, a fire station in
    /// reach lowers it; villages have none) and health of every home (trash, missing water or sewer, industry, plants and dumps
    /// nearby and never getting out hurt, a clinic in reach and parks help; a village misses neither its clinic nor its outings). Everybody calls an ambulance by how many without schooling are there, homes by how poor their health is as well.
    /// </summary>
    /// <param name="blight">By cell, from the last time crime was looked at.</param>
    internal void Assess(bool town, ReadOnlySpan<Conditions> conditions, ReadOnlySpan<float> blight, ReadOnlySpan<float> parkBonus, ServiceReach fire, ServiceReach clinic)
    {
        _fireIds.Clear();
        _fireCum.Clear();
        _callIds.Clear();
        _callCum.Clear();
        _fireWeight = _callWeight = 0;
        SpreadDirt(conditions);
        double sum = 0;
        var people = 0;
        foreach (var b in _map.Lots())
        {
            if (b.Kind != BuildingKind.Zoned) continue;
            var i = Grid.Index(b.Cell);
            var state = _states[b.Id]!;
            var live = _map.Alive(b.Id);
            state.FireRisk = 0;
            var unschooled = conditions[b.Id].Unschooled;
            var calls = CivicSpecs.CallsPerHundredUnschooled * unschooled / 100;
            if (town)
            {
                var risk = CivicSpecs.FireRiskBase + CivicSpecs.FireRiskPerLevel * (_map.Buildings.Level(b.Id) - 1)
                    + (b.Zone == ZoneType.Industrial ? CivicSpecs.FireRiskIndustry : b.Zone == ZoneType.Commercial ? CivicSpecs.FireRiskCommerce : 0)
                    + CivicSpecs.FireRiskFromBlight * Math.Min(1f, blight[i])
                    + (_map.Buildings.Abandoned(b.Id) ? CivicSpecs.FireRiskDerelict : 0)
                    + Math.Min(CivicSpecs.FireFromUnschooledMax, CivicSpecs.FirePerHundredUnschooled * unschooled / 100)
                    - CivicSpecs.FireStationRelief * fire.At(i);
                state.FireRisk = Math.Clamp(risk, 0f, 1f);
                if (CanBurn(b.Id) && state.FireRisk > 0)
                {
                    _fireWeight += state.FireRisk;
                    _fireIds.Add(b.Id);
                    _fireCum.Add(_fireWeight);
                }
            }
            if (b.Zone != ZoneType.Residential)
            {
                if (town && live) MayCall(b.Id, calls);
                continue;
            }
            var c = conditions[b.Id];
            var health = CivicSpecs.HealthBase + CivicSpecs.HealthFromClinic * (!town ? 1 : clinic.At(i))
                + Math.Min(CivicSpecs.HealthFromParkMax, parkBonus[i])
                - (town ? CivicSpecs.HealthFromStayingIn * (1 - state.Leisure) : 0)
                - (c.TrashPile ? CivicSpecs.HealthFromTrash : 0) - (c.Watered ? 0 : CivicSpecs.HealthNoWater) - (c.Sewered ? 0 : CivicSpecs.HealthNoSewer)
                - CivicSpecs.HealthFromIndustry * Math.Min(1f, _dirtNear[i]);
            state.Health = Math.Clamp(health, 0f, 1f);
            var occupants = _map.Buildings.Occupants(b.Id);
            sum += state.Health * occupants;
            people += occupants;
            if (town && live) MayCall(b.Id, 1 - state.Health + calls);
        }
        HealthRate = people > 0 ? (float)(sum / people) : 0;
        RefreshResponseMaps();

        void MayCall(int id, float weight)
        {
            if (weight <= 0) return;
            _callWeight += weight;
            _callIds.Add(id);
            _callCum.Add(_callWeight);
        }
    }

    private void SpreadDirt(ReadOnlySpan<Conditions> conditions)
    {
        const int r = CivicSpecs.DirtRadius;
        Array.Clear(_dirtNear);
        foreach (var b in _map.Lots())
        {
            var plant = CivicSpecs.IsDirty(b.Kind);
            var dirt = plant ? 1
                : b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Industrial } && !_map.Buildings.Abandoned(b.Id) ? conditions[b.Id].Pollution / CivicSpecs.DirtyPlants : 0;
            if (dirt <= 0) continue;
            for (var dy = -r; dy < b.Size + r; dy++)
            for (var dx = -r; dx < b.Size + r; dx++)
            {
                var c = new Int2(b.Cell.X + dx, b.Cell.Y + dy);
                if (Grid.InBounds(c) && (!plant || Reach.Beside(b.Cell, b.Size, c, r))) _dirtNear[Grid.Index(c)] += dirt;
            }
        }
    }

    public void CloseDay()
    {
        (FiresYesterday, FiresOutYesterday, BurnedYesterday, FireResponseYesterday) = (FiresToday, FiresOutToday, BurnedToday, FireResponseToday);
        (CallsYesterday, TreatedYesterday, MissedYesterday, AmbulanceResponseYesterday) = (CallsToday, TreatedToday, MissedToday, AmbulanceResponseToday);
        FiresToday = FiresOutToday = BurnedToday = CallsToday = TreatedToday = MissedToday = 0;
        _fireResponseSum = _ambulanceResponseSum = 0;
        _fireResponses = _ambulanceResponses = 0;
    }

    // ---- fires and calls ----

    public void Minute(int minute)
    {
        var tick = (int)_clock.Tick;
        if (minute % CivicSpecs.RefillMinutes == 0) EnsureResponders();
        for (var i = 0; i < _responders.Count; i++)
        {
            var r = _responders[i];
            if (r.Duty != Duty.OnScene || _clock.Tick < r.Until) continue;
            if (r.Kind == VehicleKinds.FireEngine && FireIndex(r.Scene) is >= 0 and var at)
            {
                Out(at);
                FiresOutToday++;
            }
            SendHome(r);
        }
        for (var i = _fires.Count - 1; i >= 0; i--)
        {
            var e = _fires[i];
            if (_map.On(e.Cell) is not { Kind: BuildingKind.Zoned } b) Out(i);
            else if (!e.Attended && tick - e.StartTick >= FireBurnTicks)
            {
                // burnt to the ground: the lot stays zoned and builds anew
                Out(i);
                BurnedToday++;
                _send(new ServiceOrder.BurnedDown(b.Id));
            }
            else if (!e.Attended && tick - e.StartTick >= FireSpreadTicks && _spread.Add(e.Cell)) Spread(b);
        }
        for (var i = _calls.Count - 1; i >= 0; i--)
        {
            var e = _calls[i];
            if (CallerOn(e.Cell) is not { } caller) _calls.RemoveAt(i);
            else if (tick - e.StartTick >= CallWaitTicks)
            {
                _calls.RemoveAt(i);
                MissedToday++;
                _states[caller.Id]!.Unsaved++;
            }
        }
        for (var n = Due(_fireWeight * CivicSpecs.FireEventRate); n > 0 && _fires.Count < MaxFires; n--)
            if (Pick(_fireIds, _fireCum, _fireWeight) is { } b && CanBurn(b.Id)) StartFire(b.Cell);
        for (var n = Due(_callWeight * CivicSpecs.CallRate); n > 0 && _calls.Count < MaxCalls; n--)
            if (Pick(_callIds, _callCum, _callWeight) is { } b && _map.Alive(b.Id)) StartCall(b.Cell);
        // oldest first, each to the free vehicle that gets there soonest
        for (var i = 0; i < _fires.Count; i++)
            if (!_fires[i].Attended && !Assigned(VehicleKinds.FireEngine, _fires[i].Cell)) SendOut(VehicleKinds.FireEngine, _fires[i].Cell);
        for (var i = 0; i < _calls.Count; i++)
            if (!Assigned(VehicleKinds.Ambulance, _calls[i].Cell)) SendOut(VehicleKinds.Ambulance, _calls[i].Cell);
    }

    private int Due(float expected)
    {
        if (expected <= 0) return 0;
        var n = (int)expected;
        return _rng.NextDouble() < expected - n ? n + 1 : n;
    }

    private Lot? Pick(List<int> ids, List<float> cum, float weight)
    {
        var at = cum.BinarySearch((float)(_rng.NextDouble() * weight));
        if (at < 0) at = ~at;
        return at < ids.Count && _map.Find(ids[at]) is { Kind: BuildingKind.Zoned } b ? b : null;
    }

    /// <summary>Whether a building catches fire by itself: where people are, and where they have given it up; not where they have yet to move in.</summary>
    private bool CanBurn(int id) => _map.Alive(id) || _map.Buildings.Abandoned(id);

    private int FireIndex(Int2 cell)
    {
        for (var i = 0; i < _fires.Count; i++)
            if (_fires[i].Cell == cell) return i;
        return -1;
    }

    private int CallIndex(Int2 cell)
    {
        for (var i = 0; i < _calls.Count; i++)
            if (_calls[i].Cell == cell) return i;
        return -1;
    }

    /// <summary>The home, shop or firm on a cell that has not been given up, empty or not.</summary>
    private Lot? CallerOn(Int2 cell) =>
        _map.On(cell) is { Kind: BuildingKind.Zoned } b && !_map.Buildings.Abandoned(b.Id) ? b : null;

    /// <summary>Sets a zoned building on fire right now (what the dice do on their own through the day).</summary>
    public bool StartFire(Int2 cell)
    {
        if (_map.On(cell) is not { Kind: BuildingKind.Zoned } b || FireIndex(b.Cell) >= 0) return false;
        Ignite(b.Cell, []);
        return true;
    }

    private void Ignite(Int2 cell, List<Int2> blaze)
    {
        blaze.Add(cell);
        _blazeOf[cell] = blaze;
        _fires.Add(new FireEvent(cell, (int)_clock.Tick, false));
        FiresToday++;
    }

    private void Out(int at)
    {
        _blazeOf.Remove(_fires[at].Cell);
        _spread.Remove(_fires[at].Cell);
        _fires.RemoveAt(at);
    }

    /// <summary>Sets the zoned building wall to wall with this one on fire that is most at risk. Streets, open land and public buildings keep a fire in.</summary>
    private void Spread(Lot from)
    {
        var blaze = _blazeOf[from.Cell];
        if (blaze.Count >= CivicSpecs.FireSpreadMax || _fires.Count >= MaxFires) return;
        Lot? next = null;
        for (var k = 0; k < from.Size; k++)
            foreach (var c in new Int2[] { new(from.Cell.X + k, from.Cell.Y - 1), new(from.Cell.X + from.Size, from.Cell.Y + k), new(from.Cell.X + k, from.Cell.Y + from.Size), new(from.Cell.X - 1, from.Cell.Y + k) })
                // what has been built anew where it burned already is spared
                if (_map.On(c) is { Kind: BuildingKind.Zoned } b && _fires.TrueForAll(f => f.Cell != b.Cell) && !blaze.Contains(b.Cell)
                    && (next is not { } best || _states[b.Id]!.FireRisk > _states[best.Id]!.FireRisk)) next = b;
        if (next is { } caught) Ignite(caught.Cell, blaze);
    }

    /// <summary>Starts an emergency call at a zoned building right now (what the dice do on their own through the day).</summary>
    public bool StartCall(Int2 cell)
    {
        if (CallerOn(cell) is not { } b || CallIndex(b.Cell) >= 0) return false;
        _calls.Add(new SickCall(b.Cell, (int)_clock.Tick));
        CallsToday++;
        return true;
    }

    // ---- engines and ambulances ----

    private static TripOwner OwnerOf(Responder r) => new(r.Kind == VehicleKinds.FireEngine ? TripPurpose.Fire : TripPurpose.Ambulance, r.Id);

    private Lot? OpenBase(int id, byte kind) =>
        _map.Find(id) is { } s && _map.Open(s) && s.Kind == (kind == VehicleKinds.FireEngine ? BuildingKind.FireStation : BuildingKind.Clinic) ? s : null;

    private bool Assigned(byte kind, Int2 scene)
    {
        foreach (var r in _responders)
            if (r.Kind == kind && r.Scene == scene && r.Duty is Duty.ToScene or Duty.OnScene) return true;
        return false;
    }

    /// <summary>Every open fire station and clinic has its full set of vehicles; those of a station that lost its road are gone.</summary>
    private void EnsureResponders()
    {
        for (var i = 0; i < _responders.Count;)
        {
            if (OpenBase(_responders[i].Station, _responders[i].Kind) is null) Recall(_responders[i].Station);
            else i++;
        }
        foreach (var b in _map.Lots())
        {
            if (b.Kind is not (BuildingKind.FireStation or BuildingKind.Clinic) || !_map.Open(b)) continue;
            var (kind, want) = b.Kind == BuildingKind.FireStation ? (VehicleKinds.FireEngine, CivicSpecs.FireEngines) : (VehicleKinds.Ambulance, CivicSpecs.Ambulances);
            var have = 0;
            foreach (var r in _responders)
                if (r.Station == b.Id) have++;
            for (; have < want; have++)
            {
                _responders.Add(new Responder { Id = _nextResponderId, Station = b.Id, Kind = kind, Dest = b.AccessCell });
                _nextResponderId = (_nextResponderId + 1) % ResponderIdWrap;
            }
        }
    }

    /// <summary>Sends the waiting vehicle that can drive there soonest, from any station in the city.</summary>
    private void SendOut(byte kind, Int2 scene)
    {
        if (_map.On(scene) is not { AccessCell: >= 0 } b) return;
        Responder? best = null;
        var bestSeconds = float.PositiveInfinity;
        foreach (var r in _responders)
        {
            if (r.Kind != kind || r.Duty != Duty.AtStation || OpenBase(r.Station, kind) is not { } s || !_map.Meet(s, b)) continue;
            var seconds = _drives.Seconds(Doors.ForDuty(s.Doors), Doors.ForDuty(b.Doors));
            if (seconds < bestSeconds) (best, bestSeconds) = (r, seconds);
        }
        if (best is null) return;
        best.Duty = Duty.ToScene;
        best.Scene = scene;
        best.Dest = b.AccessCell;
        var home = OpenBase(best.Station, kind)!.Value;
        Go(best, home.AccessCell, best.Dest, home.Id, b.Id);
    }

    private void SendHome(Responder r)
    {
        if (OpenBase(r.Station, r.Kind) is not { } s)
        {
            r.Duty = Duty.AtStation;
            return;
        }
        r.Duty = Duty.Returning;
        Go(r, r.Dest, s.AccessCell, _map.On(r.Scene)?.Id ?? -1, s.Id);
    }

    /// <summary>The vehicle may be there before this returns, so its new duty has to be set by now.</summary>
    private void Go(Responder r, int from, int to, int fromLot, int toLot) => _send(new ServiceOrder.Go(new TripRequest(OwnerOf(r), r.Kind, from, to, FromLot: fromLot, ToLot: toLot)));

    /// <param name="kind"><see cref="VehicleKinds.FireEngine"/> or <see cref="VehicleKinds.Ambulance"/>.</param>
    public void Arrived(byte kind, int id, bool failed)
    {
        Responder? r = null;
        foreach (var x in _responders)
            if (x.Id == id && x.Kind == kind) r = x;
        if (r is null) return;
        // a trip that failed ends back at the station; the fire or call is handed out again next minute
        if (r.Duty != Duty.ToScene || failed)
        {
            r.Duty = Duty.AtStation;
            return;
        }
        var tick = (int)_clock.Tick;
        if (kind == VehicleKinds.FireEngine)
        {
            if (FireIndex(r.Scene) is not (>= 0 and var at)) { SendHome(r); return; }
            var e = _fires[at];
            _fires[at] = e with { Attended = true };
            _fireResponseSum += (tick - e.StartTick) / (float)SimClock.TicksPerGameMinute;
            _fireResponses++;
            r.Until = _clock.Tick + FireFightTicks;
        }
        else
        {
            if (CallIndex(r.Scene) is not (>= 0 and var at)) { SendHome(r); return; }
            _ambulanceResponseSum += (tick - _calls[at].StartTick) / (float)SimClock.TicksPerGameMinute;
            _ambulanceResponses++;
            _calls.RemoveAt(at);
            TreatedToday++;
            r.Until = _clock.Tick + TreatTicks;
        }
        r.Duty = Duty.OnScene;
    }

    /// <summary>Vehicles of a removed or closed station leave the road at once; a fire one of them was fighting burns on.</summary>
    public void Recall(int stationId)
    {
        var gone = new HashSet<TripOwner>();
        foreach (var r in _responders)
        {
            if (r.Station != stationId) continue;
            gone.Add(OwnerOf(r));
            if (r.Kind == VehicleKinds.FireEngine && r.Duty == Duty.OnScene && FireIndex(r.Scene) is >= 0 and var at)
                _fires[at] = _fires[at] with { Attended = false };
        }
        if (gone.Count == 0) return;
        _send(new ServiceOrder.Recall(gone));
        _responders.RemoveAll(r => r.Station == stationId);
    }

    // ---- response-time maps ----

    private static float[] Unreached()
    {
        var a = new float[RoadNetwork.NodeCount];
        Array.Fill(a, float.PositiveInfinity);
        return a;
    }

    private float MinutesAt(float[] map, Int2 c)
    {
        if (!Grid.InBounds(c)) return float.PositiveInfinity;
        var i = Grid.Index(c);
        if (_map.Roads.Lanes[i] > 0) return map[i];
        var best = float.PositiveInfinity;
        if (_map.On(c) is { AccessCell: >= 0 } b)
        {
            foreach (var d in b.Doors) best = Math.Min(best, map[d.Cell]);
            return best;
        }
        for (var d = 0; d < 4; d++)
            if (Grid.Neighbor(i, d) is >= 0 and var n && _map.Roads.Lanes[n] > 0) best = Math.Min(best, map[n]);
        return best;
    }

    /// <summary>Driving minutes from the nearest open station to every road cell, at the speeds traffic moves at now.</summary>
    private void RefreshResponseMaps()
    {
        _fireMinutes = ResponseMap(BuildingKind.FireStation);
        _ambulanceMinutes = ResponseMap(BuildingKind.Clinic);
    }

    private float[] ResponseMap(BuildingKind kind)
    {
        var dist = Unreached();
        var pq = new PriorityQueue<int, float>();
        foreach (var b in _map.Lots())
        {
            if (b.Kind != kind || !_map.Open(b)) continue;
            foreach (var door in Doors.ForDuty(b.Doors))
            {
                if (dist[door.Cell] == 0) continue;
                dist[door.Cell] = 0;
                pq.Enqueue(door.Cell, 0);
            }
        }
        // link costs are physics seconds
        const float minutes = (float)(SimClock.CalendarPerPhysics / 60);
        while (pq.TryDequeue(out var cell, out var at))
        {
            if (at > dist[cell]) continue;
            for (var d = 0; d < 4; d++)
            {
                var link = RoadNetwork.LinkId(cell, d);
                if (!_map.Roads.LinkExists(link)) continue;
                var to = _map.Roads.LinkTo(link);
                var next = at + _drives.LinkCost(link) * minutes;
                if (next >= dist[to]) continue;
                dist[to] = next;
                pq.Enqueue(to, next);
            }
        }
        return dist;
    }
}
