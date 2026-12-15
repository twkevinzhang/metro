namespace OpenCity.Sim;

/// <summary>A building on fire. <see cref="Attended"/>: an engine is at it and the fire will be out shortly.</summary>
public readonly record struct FireEvent(Int2 Cell, int StartTick, bool Attended);

/// <summary>Someone at a home waiting for an ambulance.</summary>
public readonly record struct SickCall(Int2 Cell, int StartTick);

/// <summary>Fire risk and fires, health and emergency calls, and the engines and ambulances that drive out to them.</summary>
public sealed partial class SimWorld
{
    /// <summary>Vehicle owners from here down to the visitors' range are fire engines, then ambulances (owner = base - vehicle id).</summary>
    internal const int FireOwnerBase = -700_000_000, AmbulanceOwnerBase = -750_000_000;
    private const int FireFightTicks = Specs.FireFightMinutes * SimClock.TicksPerGameMinute;
    private const int FireBurnTicks = Specs.FireBurnMinutes * SimClock.TicksPerGameMinute;
    private const int TreatTicks = Specs.TreatMinutes * SimClock.TicksPerGameMinute;
    private const int CallWaitTicks = Specs.CallWaitMinutes * SimClock.TicksPerGameMinute;
    private const int MaxFires = 40, MaxCalls = 80, ResponderIdWrap = 50_000_000;

    private enum Duty : byte { AtStation, ToScene, OnScene, Returning }

    private sealed class Responder
    {
        public int Id;
        public int Station;
        /// <summary><see cref="KindFireEngine"/> or <see cref="KindAmbulance"/>.</summary>
        public byte Kind;
        public Duty Duty;
        /// <summary>Building it was sent to, and the road cell next to it.</summary>
        public Int2 Scene;
        public int Dest;
        /// <summary>Tick its work on the scene is done.</summary>
        public long Until;
    }

    private readonly List<Responder> _responders = [];
    private int _nextResponderId;
    private readonly List<FireEvent> _fires = [];
    private readonly List<SickCall> _calls = [];
    /// <summary>Buildings that can catch fire and homes that can call, with running totals of their weights for a weighted draw.</summary>
    private readonly List<int> _fireIds = [], _callIds = [];
    private readonly List<float> _fireCum = [], _callCum = [];
    private float _fireWeight, _callWeight;
    private readonly float[] _industryNear = new float[Grid.CellCount];
    private float[] _fireMinutes = Unreached(), _ambulanceMinutes = Unreached();
    private float _fireResponseSum, _ambulanceResponseSum;
    private int _fireResponses, _ambulanceResponses;
    private Random? _emergencyRng;

    /// <summary>Own random stream, so fires and calls do not reshuffle crimes or how the city grows.</summary>
    private Random EmergencyRng => _emergencyRng ??= new Random(Seed * 31 + 11);

    /// <summary>Buildings burning right now.</summary>
    public IReadOnlyList<FireEvent> Fires => _fires;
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
    public int FireEnginesOut => Out(KindFireEngine);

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
    public int AmbulancesOut => Out(KindAmbulance);
    /// <summary>Occupant-weighted average health of all homes, 0..1.</summary>
    public float HealthRate { get; private set; }

    /// <summary>Fire risk of the building on a cell, 0..1 (0 where there is none).</summary>
    public float FireRiskAt(Int2 c) => BuildingOn(c) is { Kind: BuildingKind.Zoned } b ? b.FireRisk : 0;

    /// <summary>Health of the home on a cell, 0..1 (0 where there is none).</summary>
    public float HealthAt(Int2 c) => BuildingOn(c) is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential } b ? b.Health : 0;

    /// <summary>Estimated game minutes an engine needs from the nearest open fire station to the road at a cell, as traffic is now.</summary>
    public float FireMinutesAt(Int2 cell) => MinutesAt(_fireMinutes, cell);

    /// <summary>Estimated game minutes an ambulance needs from the nearest open clinic to the road at a cell, as traffic is now.</summary>
    public float AmbulanceMinutesAt(Int2 cell) => MinutesAt(_ambulanceMinutes, cell);

    private int Out(byte kind)
    {
        var n = 0;
        foreach (var r in _responders)
            if (r.Kind == kind && r.Duty != Duty.AtStation) n++;
        return n;
    }

    // ---- risk and health ----

    /// <summary>
    /// Fire risk of every zoned building (industry, tall buildings and derelict neighbours raise it, a fire station in
    /// reach lowers it; villages have none) and health of every home (trash, missing water or sewer and industry
    /// nearby hurt, a clinic in reach and parks help; a village does not miss its clinic).
    /// </summary>
    private void RecomputeEmergency()
    {
        _fireIds.Clear();
        _fireCum.Clear();
        _callIds.Clear();
        _callCum.Clear();
        _fireWeight = _callWeight = 0;
        var town = NeedsServices;
        Array.Clear(_industryNear);
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.Zoned, Zone: ZoneType.Industrial, Abandoned: false }) continue;
            var dirt = IndustrySpecs.Pollution(b.Industry) / 4f;
            if (dirt <= 0) continue;
            for (var dy = -3; dy <= 3; dy++)
            for (var dx = -3; dx <= 3; dx++)
            {
                var c = new Int2(b.Cell.X + dx, b.Cell.Y + dy);
                if (Grid.InBounds(c)) _industryNear[Grid.Index(c)] += dirt;
            }
        }
        double sum = 0;
        var people = 0;
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.Zoned }) continue;
            var i = Grid.Index(b.Cell);
            var live = !b.Abandoned && b.Occupants > 0;
            b.FireRisk = 0;
            if (town)
            {
                // _blight is RecomputeCrime's, from the last time the services were looked at
                var risk = Specs.FireRiskBase + Specs.FireRiskPerLevel * (b.Level - 1)
                    + (b.Zone == ZoneType.Industrial ? Specs.FireRiskIndustry : b.Zone == ZoneType.Commercial ? Specs.FireRiskCommerce : 0)
                    + Specs.FireRiskFromBlight * Math.Min(1f, _blight[i])
                    - Specs.FireStationRelief * (_fireNear[i] ? FireCover : 0);
                b.FireRisk = Math.Clamp(risk, 0f, 1f);
                if (live && b.FireRisk > 0)
                {
                    _fireWeight += b.FireRisk;
                    _fireIds.Add(b.Id);
                    _fireCum.Add(_fireWeight);
                }
            }
            if (b.Zone != ZoneType.Residential) continue;
            var health = Specs.HealthBase + Specs.HealthFromClinic * (!town ? 1 : _clinicNear[i] ? ClinicCover : 0)
                + Math.Min(Specs.HealthFromParkMax, _parkBonus[i])
                - (b.TrashPile ? Specs.HealthFromTrash : 0) - (b.Watered ? 0 : Specs.HealthNoWater) - (b.Sewered ? 0 : Specs.HealthNoSewer)
                - Specs.HealthFromIndustry * Math.Min(1f, _industryNear[i]);
            b.Health = Math.Clamp(health, 0f, 1f);
            sum += b.Health * b.Occupants;
            people += b.Occupants;
            if (!town || !live || b.Health >= 1) continue;
            _callWeight += 1 - b.Health;
            _callIds.Add(b.Id);
            _callCum.Add(_callWeight);
        }
        HealthRate = people > 0 ? (float)(sum / people) : 0;
        RefreshResponseMaps();
    }

    private void EmergencyDaily()
    {
        (FiresYesterday, FiresOutYesterday, BurnedYesterday, FireResponseYesterday) = (FiresToday, FiresOutToday, BurnedToday, FireResponseToday);
        (CallsYesterday, TreatedYesterday, MissedYesterday, AmbulanceResponseYesterday) = (CallsToday, TreatedToday, MissedToday, AmbulanceResponseToday);
        FiresToday = FiresOutToday = BurnedToday = CallsToday = TreatedToday = MissedToday = 0;
        _fireResponseSum = _ambulanceResponseSum = 0;
        _fireResponses = _ambulanceResponses = 0;
    }

    // ---- fires and calls ----

    private void EmergencyMinute(int minute)
    {
        var tick = (int)Clock.Tick;
        // hourly, so new buildings count and the response maps follow the traffic
        if (minute % 60 == 0) RecomputeEmergency();
        if (minute % 5 == 0) EnsureResponders();
        for (var i = 0; i < _responders.Count; i++)
        {
            var r = _responders[i];
            if (r.Duty != Duty.OnScene || Clock.Tick < r.Until) continue;
            if (r.Kind == KindFireEngine && FireIndex(r.Scene) is >= 0 and var at)
            {
                _fires.RemoveAt(at);
                FiresOutToday++;
            }
            SendHome(r);
        }
        for (var i = _fires.Count - 1; i >= 0; i--)
        {
            var e = _fires[i];
            if (BuildingOn(e.Cell) is not { Kind: BuildingKind.Zoned } b) _fires.RemoveAt(i);
            else if (!e.Attended && tick - e.StartTick >= FireBurnTicks)
            {
                // burnt to the ground: the lot stays zoned and builds anew
                _fires.RemoveAt(i);
                BurnedToday++;
                Demolish(b.Id);
            }
        }
        for (var i = _calls.Count - 1; i >= 0; i--)
        {
            var e = _calls[i];
            if (BuildingOn(e.Cell) is not { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false }) _calls.RemoveAt(i);
            else if (tick - e.StartTick >= CallWaitTicks)
            {
                _calls.RemoveAt(i);
                MissedToday++;
            }
        }
        var rng = EmergencyRng;
        for (var n = Due(_fireWeight * Specs.FireEventRate, rng); n > 0 && _fires.Count < MaxFires; n--)
            if (Pick(_fireIds, _fireCum, _fireWeight, rng) is { } b) StartFire(b.Cell);
        for (var n = Due(_callWeight * Specs.CallRate, rng); n > 0 && _calls.Count < MaxCalls; n--)
            if (Pick(_callIds, _callCum, _callWeight, rng) is { Zone: ZoneType.Residential } b) StartCall(b.Cell);
        // oldest first, each to the free vehicle that gets there soonest
        for (var i = 0; i < _fires.Count; i++)
            if (!_fires[i].Attended && !Assigned(KindFireEngine, _fires[i].Cell)) Dispatch(KindFireEngine, _fires[i].Cell);
        for (var i = 0; i < _calls.Count; i++)
            if (!Assigned(KindAmbulance, _calls[i].Cell)) Dispatch(KindAmbulance, _calls[i].Cell);
    }

    private static int Due(float expected, Random rng)
    {
        if (expected <= 0) return 0;
        var n = (int)expected;
        return rng.NextDouble() < expected - n ? n + 1 : n;
    }

    private Building? Pick(List<int> ids, List<float> cum, float weight, Random rng)
    {
        var at = cum.BinarySearch((float)(rng.NextDouble() * weight));
        if (at < 0) at = ~at;
        return at < ids.Count && Buildings.ElementAtOrDefault(ids[at]) is { Kind: BuildingKind.Zoned, Abandoned: false, Occupants: > 0 } b ? b : null;
    }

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

    /// <summary>Sets a zoned building on fire right now (what the dice do on their own through the day).</summary>
    public bool StartFire(Int2 cell)
    {
        if (BuildingOn(cell) is not { Kind: BuildingKind.Zoned } b || FireIndex(b.Cell) >= 0) return false;
        _fires.Add(new FireEvent(b.Cell, (int)Clock.Tick, false));
        FiresToday++;
        return true;
    }

    /// <summary>Starts an emergency call at a home right now (what the dice do on their own through the day).</summary>
    public bool StartCall(Int2 cell)
    {
        if (BuildingOn(cell) is not { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false } b || CallIndex(b.Cell) >= 0) return false;
        _calls.Add(new SickCall(b.Cell, (int)Clock.Tick));
        CallsToday++;
        return true;
    }

    // ---- engines and ambulances ----

    private static int OwnerOf(Responder r) => (r.Kind == KindFireEngine ? FireOwnerBase : AmbulanceOwnerBase) - r.Id;

    private Building? OpenBase(int id, byte kind) =>
        Buildings.ElementAtOrDefault(id) is { AccessCell: >= 0 } s && s.Kind == (kind == KindFireEngine ? BuildingKind.FireStation : BuildingKind.Clinic) ? s : null;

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
            if (OpenBase(_responders[i].Station, _responders[i].Kind) is null) RecallResponders(_responders[i].Station);
            else i++;
        }
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.FireStation or BuildingKind.Clinic, AccessCell: >= 0 }) continue;
            var (kind, want) = b.Kind == BuildingKind.FireStation ? (KindFireEngine, Specs.FireEngines) : (KindAmbulance, Specs.Ambulances);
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
    private void Dispatch(byte kind, Int2 scene)
    {
        if (BuildingOn(scene) is not { AccessCell: >= 0 } b) return;
        var comp = ComponentOf(b.AccessCell);
        Responder? best = null;
        var bestSeconds = float.PositiveInfinity;
        foreach (var r in _responders)
        {
            if (r.Kind != kind || r.Duty != Duty.AtStation || OpenBase(r.Station, kind) is not { } s || ComponentOf(s.AccessCell) != comp) continue;
            var seconds = Traffic.Paths.TravelSeconds(s.AccessCell, b.AccessCell);
            if (seconds < bestSeconds) (best, bestSeconds) = (r, seconds);
        }
        if (best is null) return;
        best.Duty = Duty.ToScene;
        best.Scene = scene;
        best.Dest = b.AccessCell;
        Traffic.Spawn(OpenBase(best.Station, kind)!.AccessCell, best.Dest, OwnerOf(best), kind, Clock.PhysicsSeconds);
    }

    private void SendHome(Responder r)
    {
        if (OpenBase(r.Station, r.Kind) is not { } s)
        {
            r.Duty = Duty.AtStation;
            return;
        }
        r.Duty = Duty.Returning;
        Traffic.Spawn(r.Dest, s.AccessCell, OwnerOf(r), r.Kind, Clock.PhysicsSeconds);
    }

    private void OnResponderArrive(int owner, bool failed)
    {
        var kind = owner <= AmbulanceOwnerBase ? KindAmbulance : KindFireEngine;
        var id = (kind == KindFireEngine ? FireOwnerBase : AmbulanceOwnerBase) - owner;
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
        var tick = (int)Clock.Tick;
        if (kind == KindFireEngine)
        {
            if (FireIndex(r.Scene) is not (>= 0 and var at)) { SendHome(r); return; }
            var e = _fires[at];
            _fires[at] = e with { Attended = true };
            _fireResponseSum += (tick - e.StartTick) / (float)SimClock.TicksPerGameMinute;
            _fireResponses++;
            r.Until = Clock.Tick + FireFightTicks;
        }
        else
        {
            if (CallIndex(r.Scene) is not (>= 0 and var at)) { SendHome(r); return; }
            _ambulanceResponseSum += (tick - _calls[at].StartTick) / (float)SimClock.TicksPerGameMinute;
            _ambulanceResponses++;
            _calls.RemoveAt(at);
            TreatedToday++;
            r.Until = Clock.Tick + TreatTicks;
        }
        r.Duty = Duty.OnScene;
    }

    /// <summary>Vehicles of a removed or closed station leave the road at once; a fire one of them was fighting burns on.</summary>
    private void RecallResponders(int stationId)
    {
        var gone = new HashSet<int>();
        foreach (var r in _responders)
        {
            if (r.Station != stationId) continue;
            gone.Add(OwnerOf(r));
            if (r.Kind == KindFireEngine && r.Duty == Duty.OnScene && FireIndex(r.Scene) is >= 0 and var at)
                _fires[at] = _fires[at] with { Attended = false };
        }
        if (gone.Count == 0) return;
        Traffic.RemoveOwners(gone.Contains);
        _responders.RemoveAll(r => r.Station == stationId);
    }

    // ---- response-time maps ----

    private static float[] Unreached()
    {
        var a = new float[Grid.CellCount];
        Array.Fill(a, float.PositiveInfinity);
        return a;
    }

    private float MinutesAt(float[] map, Int2 c)
    {
        if (!Grid.InBounds(c)) return float.PositiveInfinity;
        var i = Grid.Index(c);
        if (Roads.Lanes[i] > 0) return map[i];
        if (BuildingAt[i] >= 0 && Buildings[BuildingAt[i]] is { AccessCell: >= 0 } b) return map[b.AccessCell];
        var best = float.PositiveInfinity;
        for (var d = 0; d < 4; d++)
            if (Grid.Neighbor(i, d) is >= 0 and var n && Roads.Lanes[n] > 0) best = Math.Min(best, map[n]);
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
        foreach (var b in Buildings)
        {
            if (b is null || b.Kind != kind || b.AccessCell < 0 || dist[b.AccessCell] == 0) continue;
            dist[b.AccessCell] = 0;
            pq.Enqueue(b.AccessCell, 0);
        }
        // link costs are physics seconds
        const float minutes = (float)(SimClock.CalendarPerPhysics / 60);
        while (pq.TryDequeue(out var cell, out var at))
        {
            if (at > dist[cell]) continue;
            for (var d = 0; d < 4; d++)
            {
                var link = RoadNetwork.LinkId(cell, d);
                if (!Roads.LinkExists(link)) continue;
                var to = RoadNetwork.LinkTo(link);
                var next = at + Traffic.Paths.LinkCost(link) * minutes;
                if (next >= dist[to]) continue;
                dist[to] = next;
                pq.Enqueue(to, next);
            }
        }
        return dist;
    }
}
