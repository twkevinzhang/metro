namespace OpenCity.Sim;

/// <summary>A crime in progress at a building. <see cref="Kind"/>: 0 theft, 1 burglary, 2 vandalism, 3 arson.</summary>
public readonly record struct CrimeEvent(Int2 Cell, byte Kind, int StartTick)
{
    public const byte Theft = 0, Burglary = 1, Vandalism = 2, Arson = 3;
}

/// <summary>Crime at buildings, crimes in progress and the patrol cars that drive around to stop them.</summary>
public sealed partial class SimWorld
{
    /// <summary>Vehicle owners at or below this value are patrol cars (owner = base - car id).</summary>
    internal const int PoliceOwnerBase = -600_000_000;
    /// <summary>Patrol cars are looked up on the road this often.</summary>
    public const int PatrolSampleTicks = 25;
    private const int CrimeTicks = Specs.CrimeMinutes * SimClock.TicksPerGameMinute;
    private const int PatrolFadeTicks = Specs.PatrolFadeMinutes * SimClock.TicksPerGameMinute;
    private const int MaxCrimes = 80;

    private sealed class PatrolCar
    {
        public int Id;
        public int Station;
        /// <summary>Road cell the car was last seen on.</summary>
        public int Cell;
        public int Dest;
        public bool Driving;
        /// <summary>Heading for a crime rather than cruising.</summary>
        public bool Chasing;
        /// <summary>The last trip failed: cruise somewhere else before chasing again.</summary>
        public bool Failed;
    }

    private readonly List<PatrolCar> _patrols = [];
    private readonly List<(int owner, int cell)> _located = [];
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
    private Random? _civicRng;

    /// <summary>Own random stream, so crimes, patrols and park trips do not reshuffle how the city grows.</summary>
    private Random CivicRng => _civicRng ??= new Random(Seed * 31 + 7);

    /// <summary>Crimes in progress right now.</summary>
    public IReadOnlyList<CrimeEvent> Crimes => _crimes;
    public int CrimesToday { get; private set; }
    public int CaughtToday { get; private set; }
    public int CrimesYesterday { get; private set; }
    public int CaughtYesterday { get; private set; }
    /// <summary>Occupant-weighted average crime of all zoned buildings, 0..1.</summary>
    public float CrimeRate { get; private set; }
    /// <summary>Patrol cars on duty.</summary>
    public int PatrolCarsOut => _patrols.Count;

    /// <summary>Crime of the building on a cell, 0..1 (0 where there is none).</summary>
    public float CrimeAt(Int2 c) => BuildingOn(c) is { Kind: BuildingKind.Zoned } b ? b.Crime : 0;

    /// <summary>How recently a patrol car came within <see cref="Specs.PatrolSight"/> cells: 1 = just now, 0 = not for three game hours.</summary>
    public float PatrolAt(Int2 c) => Grid.InBounds(c) ? Presence(Clock.Tick - _patrolSeen[Grid.Index(c)]) : 0;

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
        _patrolSum[i] += PresenceOver(Clock.Tick - seen) - PresenceOver(Math.Max(seen, _patrolSumFrom) - seen);
    }

    private static long[] NeverSeen()
    {
        var a = new long[Grid.CellCount];
        Array.Fill(a, long.MinValue / 2);
        return a;
    }

    // ---- crime level ----

    /// <summary>
    /// Crime of every zoned building: poor land, a jobless city, unschooled homes and derelict neighbours raise it,
    /// police cover and streets that patrols really get to lower it. Villages have none.
    /// </summary>
    private void RecomputeCrime()
    {
        _crimeIds.Clear();
        _crimeCum.Clear();
        _crimeWeight = 0;
        var town = NeedsServices;
        if (town)
        {
            Array.Clear(_blight);
            foreach (var b in Buildings)
            {
                if (b is not { Kind: BuildingKind.Zoned, Abandoned: true }) continue;
                for (var dy = -3; dy <= 3; dy++)
                for (var dx = -3; dx <= 3; dx++)
                {
                    var c = new Int2(b.Cell.X + dx, b.Cell.Y + dy);
                    if (Grid.InBounds(c)) _blight[Grid.Index(c)] += 1 / 3f;
                }
            }
        }
        var workers = Employed + Unemployed;
        var jobless = workers > 0 ? Math.Min(Specs.CrimeFromUnemploymentMax, Specs.CrimeFromUnemployment * Unemployed / workers) : 0;
        double sum = 0;
        var people = 0;
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.Zoned }) continue;
            if (!town)
            {
                b.Crime = 0;
                continue;
            }
            var i = Grid.Index(b.Cell);
            var crime = Specs.CrimeBase + Specs.CrimeFromLowValue * (1 - b.LandValue) + jobless
                + Specs.CrimeFromBlight * Math.Min(1f, _blight[i])
                - Specs.CrimePoliceRelief * (_policeNear[i] ? PoliceCover : 0)
                - Specs.CrimePatrolRelief * _patrolAvg[i]
                + b.CrimeHeat;
            if (b.Zone == ZoneType.Residential) crime += Specs.CrimeFromNoSchool * (1 - b.Education);
            b.Crime = Math.Clamp(crime, 0f, 1f);
            sum += b.Crime * b.Occupants;
            people += b.Occupants;
            if (b.Abandoned || b.Occupants <= 0 || b.Crime <= Specs.CrimeQuiet) continue;
            _crimeWeight += b.Crime - Specs.CrimeQuiet;
            _crimeIds.Add(b.Id);
            _crimeCum.Add(_crimeWeight);
        }
        CrimeRate = people > 0 ? (float)(sum / people) : 0;
    }

    /// <summary>Closes the day's books: counters roll over, old crimes fade, yesterday's patrol presence is averaged.</summary>
    private void SafetyDaily()
    {
        CrimesYesterday = CrimesToday;
        CaughtYesterday = CaughtToday;
        CrimesToday = CaughtToday = 0;
        foreach (var b in Buildings)
            if (b is { Kind: BuildingKind.Zoned }) b.CrimeHeat *= Specs.CrimeHeatKeep;
        var span = Math.Max(1, Clock.Tick - _patrolSumFrom);
        for (var i = 0; i < Grid.CellCount; i++)
        {
            BookPresence(i);
            _patrolAvg[i] = Math.Min(1f, _patrolSum[i] / span);
            _patrolSum[i] = 0;
        }
        _patrolSumFrom = Clock.Tick;
    }

    // ---- crimes in progress ----

    private void SafetyMinute(int minute)
    {
        var tick = (int)Clock.Tick;
        for (var i = _crimes.Count - 1; i >= 0; i--)
        {
            if (tick - _crimes[i].StartTick < CrimeTicks) continue;
            Heat(_crimes[i].Cell, Specs.CrimeHeatStep);
            _crimes.RemoveAt(i);
        }
        if (minute % 5 == 0) EnsurePatrols();
        if (_crimeWeight <= 0) return;
        var rng = CivicRng;
        var due = _crimeWeight * Specs.CrimeEventRate;
        var n = (int)due;
        if (rng.NextDouble() < due - n) n++;
        for (var k = 0; k < n && _crimes.Count < MaxCrimes; k++)
        {
            var at = _crimeCum.BinarySearch((float)(rng.NextDouble() * _crimeWeight));
            if (at < 0) at = ~at;
            var kind = rng.Next(100) switch { < 45 => CrimeEvent.Theft, < 70 => CrimeEvent.Burglary, < 92 => CrimeEvent.Vandalism, _ => CrimeEvent.Arson };
            if (at >= _crimeIds.Count || Buildings.ElementAtOrDefault(_crimeIds[at]) is not { Kind: BuildingKind.Zoned, Abandoned: false, Occupants: > 0 } b) continue;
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
        if (BuildingOn(cell) is { Kind: BuildingKind.Zoned } b)
            b.CrimeHeat = Math.Clamp(b.CrimeHeat + by, Specs.CrimeHeatMin, Specs.CrimeHeatMax);
    }

    /// <summary>Starts a crime at a zoned building right now (what the dice do on their own through the day).</summary>
    public bool StartCrime(Int2 cell, byte kind)
    {
        if (BuildingOn(cell) is not { Kind: BuildingKind.Zoned } || CrimeInProgress(cell)) return false;
        _crimes.Add(new CrimeEvent(cell, kind, (int)Clock.Tick));
        CrimesToday++;
        return true;
    }

    // ---- patrol cars ----

    /// <summary>A patrol car is at this road cell: the streets around remember it and crimes in sight end as caught.</summary>
    private void PatrolPasses(int cell)
    {
        const int r = Specs.PatrolSight;
        var at = Grid.FromIndex(cell);
        var tick = Clock.Tick;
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
            Heat(e.Cell, -Specs.CrimeHeatStep);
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

    private Building? OpenStation(int id) =>
        Buildings.ElementAtOrDefault(id) is { Kind: BuildingKind.PoliceStation, AccessCell: >= 0 } s ? s : null;

    /// <summary>Every open station has its full set of cars out; cars of a station that lost its road go home.</summary>
    private void EnsurePatrols()
    {
        for (var i = 0; i < _patrols.Count;)
        {
            if (OpenStation(_patrols[i].Station) is null) RecallPatrols(_patrols[i].Station);
            else i++;
        }
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.PoliceStation, AccessCell: >= 0 }) continue;
            var out_ = 0;
            foreach (var car in _patrols)
                if (car.Station == b.Id) out_++;
            for (; out_ < Specs.PatrolCars; out_++)
                _patrols.Add(new PatrolCar { Id = _nextPatrolId++, Station = b.Id, Cell = b.AccessCell, Dest = b.AccessCell });
        }
    }

    private void StepPatrols()
    {
        if (_patrols.Count == 0) return;
        Traffic.Locate(KindPolice, _located);
        foreach (var (owner, cell) in _located)
            if (Patrol(PoliceOwnerBase - owner) is { } seen) seen.Cell = cell;
        for (var i = 0; i < _patrols.Count; i++)
        {
            var car = _patrols[i];
            if (car.Cell >= 0 && Roads.Lanes[car.Cell] > 0) PatrolPasses(car.Cell);
            if (!car.Driving) SendPatrol(car);
        }
    }

    /// <summary>Next stop: the nearest crime in the station's reach that no other car is after, else some street in reach.</summary>
    private void SendPatrol(PatrolCar car)
    {
        if (OpenStation(car.Station) is not { } station) return;
        var from = car.Cell >= 0 && Roads.Lanes[car.Cell] > 0 && !Roads.Highway[car.Cell] ? car.Cell : station.AccessCell;
        var comp = ComponentOf(station.AccessCell);
        var here = Grid.FromIndex(from);
        var dest = -1;
        if (!car.Failed)
        {
            var best = int.MaxValue;
            foreach (var e in _crimes)
            {
                if (BuildingOn(e.Cell) is not { AccessCell: >= 0 } b || ComponentOf(b.AccessCell) != comp) continue;
                if (!Reach.Covers(station.Cell, station.Size, e.Cell, Specs.ServiceRadius) || Chased(b.AccessCell)) continue;
                var d = e.Cell.ManhattanTo(here);
                if (d < best) { best = d; dest = b.AccessCell; }
            }
        }
        car.Chasing = dest >= 0;
        car.Failed = false;
        var rng = CivicRng;
        var side = station.Size + 2 * Specs.ServiceRadius;
        for (var k = 0; k < 16 && dest < 0; k++)
        {
            var c = new Int2(station.Cell.X - Specs.ServiceRadius + rng.Next(side), station.Cell.Y - Specs.ServiceRadius + rng.Next(side));
            if (!Grid.InBounds(c) || !Reach.Covers(station.Cell, station.Size, c, Specs.ServiceRadius)) continue;
            var i = Grid.Index(c);
            if (i != from && Roads.Lanes[i] > 0 && !Roads.Highway[i] && _components.Of(i) == comp) dest = i;
        }
        if (dest < 0) dest = station.AccessCell;
        if (dest == from && !car.Chasing) return;
        car.Cell = from;
        car.Dest = dest;
        car.Driving = true;
        Traffic.Spawn(from, dest, PoliceOwnerBase - car.Id, KindPolice, Clock.PhysicsSeconds);
    }

    private bool Chased(int accessCell)
    {
        foreach (var car in _patrols)
            if (car.Driving && car.Chasing && car.Dest == accessCell) return true;
        return false;
    }

    private void OnPatrolArrive(int id, bool failed)
    {
        if (Patrol(id) is not { } car) return;
        car.Driving = false;
        car.Failed = failed;
        if (failed) return;
        car.Cell = car.Dest;
        PatrolPasses(car.Cell);
    }

    /// <summary>Cars of a removed or closed station leave the road at once.</summary>
    private void RecallPatrols(int stationId)
    {
        var gone = new HashSet<int>();
        foreach (var car in _patrols)
            if (car.Station == stationId) gone.Add(PoliceOwnerBase - car.Id);
        if (gone.Count == 0) return;
        Traffic.RemoveOwners(gone.Contains);
        _patrols.RemoveAll(car => car.Station == stationId);
    }
}
