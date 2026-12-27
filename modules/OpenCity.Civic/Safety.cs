namespace OpenCity.Sim;

/// <summary>A crime in progress at a building. <see cref="Kind"/>: 0 theft, 1 burglary, 2 vandalism, 3 arson.</summary>
public readonly record struct CrimeEvent(Int2 Cell, byte Kind, int StartTick)
{
    public const byte Theft = 0, Burglary = 1, Vandalism = 2, Arson = 3;
    /// <summary>Whether something is taken.</summary>
    public bool Steals => Kind is Theft or Burglary;
}

/// <summary>Crime at buildings, crimes in progress and the patrol cars that drive around to stop them.</summary>
public sealed class Safety
{
    /// <summary>Patrol cars are looked up on the road this often.</summary>
    public const int PatrolSampleTicks = 25;
    private const int CrimeTicks = CivicSpecs.CrimeMinutes * SimClock.TicksPerGameMinute;
    private const int PatrolFadeTicks = CivicSpecs.PatrolFadeMinutes * SimClock.TicksPerGameMinute;
    private const int MaxCrimes = 80;

    private sealed class PatrolCar
    {
        public int Id;
        public int Station;
        /// <summary>Road cell the car was last seen on.</summary>
        public int Cell;
        public int Dest;
        /// <summary>The building it is at or bound for, its own station included; -1 while it only cruises the streets.</summary>
        public int Lot;
        public bool Driving;
        /// <summary>Heading for a crime rather than cruising.</summary>
        public bool Chasing;
        /// <summary>The last trip failed: cruise somewhere else before chasing again.</summary>
        public bool Failed;
    }

    private readonly CityMap _map;
    private readonly IReadOnlyList<CivicState?> _states;
    private readonly SimClock _clock;
    private readonly Random _rng;
    private readonly Action<ServiceOrder> _send;
    private readonly List<PatrolCar> _patrols = [];
    private int _nextPatrolId;
    private readonly List<CrimeEvent> _crimes = [];
    /// <summary>Tick a patrol last came by each cell.</summary>
    private readonly long[] _patrolSeen = NeverSeen();
    /// <summary>Patrol presence summed over today's ticks, and yesterday's average of it (0..1).</summary>
    private readonly float[] _patrolSum = new float[Grid.CellCount];
    private readonly float[] _patrolAvg = new float[Grid.CellCount];
    private long _patrolSumFrom;
    private readonly float[] _blight = new float[Grid.CellCount];
    /// <summary>Buildings where crimes happen, with the running total of their weights for a weighted draw.</summary>
    private readonly List<int> _crimeIds = [];
    private readonly List<float> _crimeCum = [];
    private float _crimeWeight;

    internal Safety(CityMap map, IReadOnlyList<CivicState?> states, SimClock clock, Random rng, Action<ServiceOrder> send)
    {
        _map = map;
        _states = states;
        _clock = clock;
        _rng = rng;
        _send = send;
    }

    /// <summary>Crimes in progress right now.</summary>
    public IReadOnlyList<CrimeEvent> Crimes => _crimes;
    public int CrimesToday { get; private set; }
    public int CaughtToday { get; private set; }
    public int CrimesYesterday { get; private set; }
    public int CaughtYesterday { get; private set; }
    /// <summary>Occupant-weighted average crime of all zoned buildings, 0..1.</summary>
    public float CrimeRate { get; private set; }
    /// <summary>Patrol cars on duty.</summary>
    public int CarsOut => _patrols.Count;

    /// <summary>By cell: how much derelict buildings around drag the place down (1 and more: as bad as it gets). Kept up only in a town.</summary>
    public ReadOnlySpan<float> Blight => _blight;

    /// <summary>How recently a patrol car came within <see cref="CivicSpecs.PatrolSight"/> cells: 1 = just now, 0 = not for three game hours.</summary>
    public float PatrolAt(Int2 c) => Grid.InBounds(c) ? Presence(_clock.Tick - _patrolSeen[Grid.Index(c)]) : 0;

    private static float Presence(long ticksAgo) => ticksAgo >= PatrolFadeTicks ? 0 : 1 - ticksAgo / (float)PatrolFadeTicks;

    /// <summary>Presence summed over the first <paramref name="ticks"/> ticks after a visit.</summary>
    private static float PresenceOver(long ticks)
    {
        float x = Math.Min(ticks, PatrolFadeTicks);
        return x - x * x / (2f * PatrolFadeTicks);
    }

    /// <summary>Books a cell's presence since it was last booked, up to now.</summary>
    private void BookPresence(int i)
    {
        var seen = _patrolSeen[i];
        _patrolSum[i] += PresenceOver(_clock.Tick - seen) - PresenceOver(Math.Max(seen, _patrolSumFrom) - seen);
    }

    private static long[] NeverSeen()
    {
        var a = new long[Grid.CellCount];
        Array.Fill(a, long.MinValue / 2);
        return a;
    }

    // ---- crime level ----

    /// <summary>
    /// Crime of every zoned building: poor land, a jobless city, derelict neighbours and people without schooling raise it,
    /// police cover and streets that patrols really get to lower it. Villages have none.
    /// </summary>
    internal void Assess(in Headcount people, ReadOnlySpan<Conditions> conditions, ServiceReach police)
    {
        _crimeIds.Clear();
        _crimeCum.Clear();
        _crimeWeight = 0;
        var town = CivicServices.IsTown(people.Population);
        if (town) SpreadBlight();
        var workers = people.Employed + people.Unemployed;
        var jobless = workers > 0 ? Math.Min(CivicSpecs.CrimeFromUnemploymentMax, CivicSpecs.CrimeFromUnemployment * people.Unemployed / workers) : 0;
        double sum = 0;
        var heads = 0;
        foreach (var b in _map.Lots())
        {
            if (b.Kind != BuildingKind.Zoned) continue;
            var state = _states[b.Id]!;
            if (!town)
            {
                state.Crime = 0;
                continue;
            }
            var i = Grid.Index(b.Cell);
            var occupants = _map.Buildings.Occupants(b.Id);
            var crime = CivicSpecs.CrimeBase + CivicSpecs.CrimeFromLowValue * (1 - conditions[b.Id].LandValue) + jobless
                + CivicSpecs.CrimeFromBlight * Math.Min(1f, _blight[i])
                + Math.Min(CivicSpecs.CrimeFromUnschooledMax, CivicSpecs.CrimePerHundredUnschooled * conditions[b.Id].Unschooled / 100)
                - CivicSpecs.CrimePoliceRelief * police.At(i)
                - CivicSpecs.CrimePatrolRelief * _patrolAvg[i]
                + state.CrimeHeat;
            state.Crime = Math.Clamp(crime, 0f, 1f);
            sum += state.Crime * occupants;
            heads += occupants;
            if (!_map.Alive(b.Id) || state.Crime <= CivicSpecs.CrimeQuiet) continue;
            _crimeWeight += state.Crime - CivicSpecs.CrimeQuiet;
            _crimeIds.Add(b.Id);
            _crimeCum.Add(_crimeWeight);
        }
        CrimeRate = heads > 0 ? (float)(sum / heads) : 0;
    }

    private void SpreadBlight()
    {
        const int r = CivicSpecs.BlightRadius;
        Array.Clear(_blight);
        foreach (var b in _map.Lots())
        {
            if (b.Kind != BuildingKind.Zoned || !_map.Buildings.Abandoned(b.Id)) continue;
            for (var dy = -r; dy <= r; dy++)
            for (var dx = -r; dx <= r; dx++)
            {
                var c = new Int2(b.Cell.X + dx, b.Cell.Y + dy);
                if (Grid.InBounds(c)) _blight[Grid.Index(c)] += CivicSpecs.BlightPerBuilding;
            }
        }
    }

    /// <summary>Closes the day's books: counters roll over, old crimes fade, yesterday's patrol presence is averaged.</summary>
    public void CloseDay()
    {
        CrimesYesterday = CrimesToday;
        CaughtYesterday = CaughtToday;
        CrimesToday = CaughtToday = 0;
        foreach (var b in _map.Lots())
            if (b.Kind == BuildingKind.Zoned) _states[b.Id]!.CrimeHeat *= CivicSpecs.CrimeHeatKeep;
        var span = Math.Max(1, _clock.Tick - _patrolSumFrom);
        for (var i = 0; i < Grid.CellCount; i++)
        {
            BookPresence(i);
            _patrolAvg[i] = Math.Min(1f, _patrolSum[i] / span);
            _patrolSum[i] = 0;
        }
        _patrolSumFrom = _clock.Tick;
    }

    // ---- crimes in progress ----

    public void Minute(int minute)
    {
        var tick = (int)_clock.Tick;
        for (var i = _crimes.Count - 1; i >= 0; i--)
        {
            if (tick - _crimes[i].StartTick < CrimeTicks) continue;
            Heat(_crimes[i].Cell, CivicSpecs.CrimeHeatStep);
            if (_map.On(_crimes[i].Cell) is { Kind: BuildingKind.Zoned } victim) _states[victim.Id]!.GotAway++;
            _crimes.RemoveAt(i);
        }
        if (minute % CivicSpecs.RefillMinutes == 0) EnsurePatrols();
        if (_crimeWeight <= 0) return;
        var due = _crimeWeight * CivicSpecs.CrimeEventRate;
        var n = (int)due;
        if (_rng.NextDouble() < due - n) n++;
        for (var k = 0; k < n && _crimes.Count < MaxCrimes; k++)
        {
            var at = _crimeCum.BinarySearch((float)(_rng.NextDouble() * _crimeWeight));
            if (at < 0) at = ~at;
            var kind = _rng.Next(100) switch
            {
                < CivicSpecs.TheftBelow => CrimeEvent.Theft,
                < CivicSpecs.BurglaryBelow => CrimeEvent.Burglary,
                < CivicSpecs.VandalismBelow => CrimeEvent.Vandalism,
                _ => CrimeEvent.Arson,
            };
            // all three dice are thrown before looking whether the place still counts
            if (at >= _crimeIds.Count || _map.Find(_crimeIds[at]) is not { Kind: BuildingKind.Zoned } b || !_map.Alive(b.Id)) continue;
            if (CrimeInProgress(b.Cell)) continue;
            _crimes.Add(new CrimeEvent(b.Cell, kind, tick));
            CrimesToday++;
        }
    }

    private bool CrimeInProgress(Int2 cell)
    {
        foreach (var e in _crimes)
            if (e.Cell == cell) return true;
        return false;
    }

    private void Heat(Int2 cell, float by)
    {
        if (_map.On(cell) is not { Kind: BuildingKind.Zoned } b) return;
        var state = _states[b.Id]!;
        state.CrimeHeat = Math.Clamp(state.CrimeHeat + by, CivicSpecs.CrimeHeatMin, CivicSpecs.CrimeHeatMax);
    }

    /// <summary>Starts a crime at a zoned building right now (what the dice do on their own through the day).</summary>
    public bool StartCrime(Int2 cell, byte kind)
    {
        if (_map.On(cell) is not { Kind: BuildingKind.Zoned } || CrimeInProgress(cell)) return false;
        _crimes.Add(new CrimeEvent(cell, kind, (int)_clock.Tick));
        CrimesToday++;
        return true;
    }

    // ---- patrol cars ----

    /// <summary>A patrol car is at this road cell: the streets around remember it and crimes in sight end as caught.</summary>
    private void PatrolPasses(int cell)
    {
        const int r = CivicSpecs.PatrolSight;
        var at = Grid.FromIndex(cell);
        var tick = _clock.Tick;
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
        {
            var c = new Int2(at.X + dx, at.Y + dy);
            if (!Grid.InBounds(c)) continue;
            var i = Grid.Index(c);
            BookPresence(i);
            _patrolSeen[i] = tick;
        }
        for (var i = _crimes.Count - 1; i >= 0; i--)
        {
            var e = _crimes[i];
            if (Math.Abs(e.Cell.X - at.X) > r || Math.Abs(e.Cell.Y - at.Y) > r) continue;
            Heat(e.Cell, -CivicSpecs.CrimeHeatStep);
            CaughtToday++;
            _crimes.RemoveAt(i);
        }
    }

    private PatrolCar? Patrol(int id)
    {
        foreach (var car in _patrols)
            if (car.Id == id) return car;
        return null;
    }

    private Lot? OpenStation(int id) => _map.Find(id) is { Kind: BuildingKind.PoliceStation, AccessCell: >= 0 } s ? s : null;

    /// <summary>Every open station has its full set of cars out; cars of a station that lost its road go home.</summary>
    private void EnsurePatrols()
    {
        for (var i = 0; i < _patrols.Count;)
        {
            if (OpenStation(_patrols[i].Station) is null) Recall(_patrols[i].Station);
            else i++;
        }
        foreach (var b in _map.Lots())
        {
            if (b is not { Kind: BuildingKind.PoliceStation, AccessCell: >= 0 }) continue;
            var out_ = 0;
            foreach (var car in _patrols)
                if (car.Station == b.Id) out_++;
            for (; out_ < CivicSpecs.PatrolCars; out_++)
                _patrols.Add(new PatrolCar { Id = _nextPatrolId++, Station = b.Id, Cell = b.AccessCell, Dest = b.AccessCell, Lot = b.Id });
        }
    }

    /// <summary>Every car looks around where it is, and those that stand still move on.</summary>
    /// <param name="onTheRoad">Cars that are driving, by number, with the road cell each is on.</param>
    public void StepPatrols(IReadOnlyList<(int Car, int Cell)> onTheRoad)
    {
        foreach (var (id, cell) in onTheRoad)
            if (Patrol(id) is { } seen) seen.Cell = cell;
        for (var i = 0; i < _patrols.Count; i++)
        {
            var car = _patrols[i];
            if (car.Cell >= 0 && _map.Roads.Lanes[car.Cell] > 0) PatrolPasses(car.Cell);
            if (!car.Driving) SendPatrol(car);
        }
    }

    private static TripOwner OwnerOf(PatrolCar car) => new(TripPurpose.Patrol, car.Id);

    /// <summary>Next stop: the nearest crime in the station's reach that no other car is after, else some street in reach.</summary>
    private void SendPatrol(PatrolCar car)
    {
        if (OpenStation(car.Station) is not { } station) return;
        var roads = _map.Roads;
        var stays = car.Cell >= 0 && roads.Lanes[car.Cell] > 0 && !roads.Highway[car.Cell];
        var (from, fromLot) = stays ? (car.Cell, car.Lot) : (station.AccessCell, station.Id);
        var here = Grid.FromIndex(from);
        int dest = -1, lot = -1;
        if (!car.Failed)
        {
            var best = int.MaxValue;
            foreach (var e in _crimes)
            {
                if (_map.On(e.Cell) is not { AccessCell: >= 0 } b || !_map.Meet(station, b)) continue;
                if (!Reach.Covers(station.Cell, station.Size, e.Cell, CivicSpecs.ServiceRadius) || Chased(b)) continue;
                var d = e.Cell.ManhattanTo(here);
                if (d < best) (best, dest, lot) = (d, b.AccessCell, b.Id);
            }
        }
        car.Chasing = dest >= 0;
        car.Failed = false;
        var side = station.Size + 2 * CivicSpecs.ServiceRadius;
        for (var k = 0; k < CivicSpecs.PatrolTries && dest < 0; k++)
        {
            var c = new Int2(station.Cell.X - CivicSpecs.ServiceRadius + _rng.Next(side), station.Cell.Y - CivicSpecs.ServiceRadius + _rng.Next(side));
            if (!Grid.InBounds(c) || !Reach.Covers(station.Cell, station.Size, c, CivicSpecs.ServiceRadius)) continue;
            var i = Grid.Index(c);
            if (i != from && roads.Lanes[i] > 0 && !roads.Highway[i] && Array.Exists(station.Doors, d => _map.ComponentOf(d.Cell) == _map.ComponentOf(i))) dest = i;
        }
        if (dest < 0) (dest, lot) = (station.AccessCell, station.Id);
        if (dest == from && !car.Chasing) return;
        // a crime on this very cell is reached within the order, so the car has to be on its way before
        car.Cell = from;
        car.Dest = dest;
        car.Lot = lot;
        car.Driving = true;
        _send(new ServiceOrder.Go(new TripRequest(OwnerOf(car), VehicleKinds.Police, from, dest, FromLot: fromLot, ToLot: lot)));
    }

    private bool Chased(in Lot building)
    {
        foreach (var car in _patrols)
            if (car.Driving && car.Chasing && building.Doors.At(car.Dest)) return true;
        return false;
    }

    /// <summary>Whether a car is on its way to a crime that still goes on.</summary>
    public bool Chases(int id)
    {
        if (Patrol(id) is not { Driving: true, Chasing: true } car) return false;
        foreach (var e in _crimes)
            if (_map.On(e.Cell) is { } b && b.Doors.At(car.Dest)) return true;
        return false;
    }

    public void Arrived(int id, bool failed)
    {
        if (Patrol(id) is not { } car) return;
        car.Driving = false;
        car.Failed = failed;
        if (failed)
        {
            // it stands in the street, not at the building it was sent to
            car.Lot = -1;
            return;
        }
        car.Cell = car.Dest;
        PatrolPasses(car.Cell);
    }

    /// <summary>Cars of a removed or closed station leave the road at once.</summary>
    public void Recall(int stationId)
    {
        var gone = new HashSet<TripOwner>();
        foreach (var car in _patrols)
            if (car.Station == stationId) gone.Add(OwnerOf(car));
        if (gone.Count == 0) return;
        _send(new ServiceOrder.Recall(gone));
        _patrols.RemoveAll(car => car.Station == stationId);
    }
}
