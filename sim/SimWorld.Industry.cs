namespace OpenCity.Sim;

/// <summary>Prepared industrial land: which firms would come, and why they stay away.</summary>
public sealed partial class SimWorld
{
    /// <summary>Owner id of a lorry: this minus the number of its round.</summary>
    internal const int FreightOwnerBase = -500_000_000;
    private const int RoundWrap = 90_000_000;
    /// <summary>Seconds to pull out, get over a junction and pull in again, on every leg.</summary>
    private const float LegSeconds = 12f;

    private sealed class Round
    {
        public required Building From;
        public int At;
        /// <summary>Seconds the round so far would have taken on empty streets, and did take.</summary>
        public float Free, Took;
        public double Started;
        public readonly Queue<int> Stops = new();
    }

    private readonly Dictionary<int, Round> _rounds = [];
    private int _nextRound;
    /// <summary>Lorries each firm has out.</summary>
    private readonly Dictionary<int, int> _lorryOut = [];

    internal int LorriesOut(int firm) => _lorryOut.GetValueOrDefault(firm);

    private void LorryBack(int firm)
    {
        if (LorriesOut(firm) <= 1) _lorryOut.Remove(firm);
        else _lorryOut[firm]--;
    }

    private int[]? _highwayDistance;
    private readonly float[] _commuteSum = new float[IndustrySpecs.Kinds], _commuteYesterday = new float[IndustrySpecs.Kinds], _freightYesterday = [1, 1, 1, 1, 1];
    private readonly int[] _commuteCount = new int[IndustrySpecs.Kinds];

    /// <summary>Average commute to this kind's workplaces over the last full day, in game minutes (0 = nobody commuted).</summary>
    public float CommuteMinutes(IndustryKind k) => _commuteYesterday[(int)k];
    /// <summary>How much longer than on empty streets this kind's lorries took over the last full day (1 = none went out).</summary>
    public float FreightRatio(IndustryKind k) => _freightYesterday[(int)k];
    public float CommuteScore(IndustryKind k) => CommuteScoreOf(CommuteMinutes(k));
    public float FreightScore(IndustryKind k) => FreightScoreOf(FreightRatio(k));
    /// <summary>1 while a commute is bearable, falling to 0 where nobody would take the job.</summary>
    public static float CommuteScoreOf(float minutes) => Math.Clamp(1 - (minutes - IndustrySpecs.CommuteGood) / (IndustrySpecs.CommuteAwful - IndustrySpecs.CommuteGood), 0f, 1f);
    public static float FreightScoreOf(float ratio) => Math.Clamp(1 - (ratio - IndustrySpecs.FreightGood) / (IndustrySpecs.FreightAwful - IndustrySpecs.FreightGood), 0f, 1f);

    private readonly float[] _industryDemand = new float[IndustrySpecs.Kinds];

    /// <summary>How much firms of this kind want to come or expand, -1..1. Nothing here depends on how many people live in the city.</summary>
    public float IndustryDemand(IndustryKind k) => _industryDemand[(int)k];

    /// <summary>State of this kind's market beyond the city, 0.6..1: a slow wave set by the map's seed.</summary>
    public float Market(IndustryKind k) => Market(k, Clock.Day);

    public float Market(IndustryKind k, int day)
    {
        var period = IndustrySpecs.MarketPeriodDays(k);
        var phase = (int)(((long)Seed * 31 + (int)k * 7) % period);
        return 0.8f + 0.2f * MathF.Sin(MathF.Tau * (day + phase) / period);
    }

    private void UpdateIndustryDemand()
    {
        Span<int> jobs = stackalloc int[IndustrySpecs.Kinds], staff = stackalloc int[IndustrySpecs.Kinds];
        foreach (var b in Buildings)
        {
            if (b is null || b.Abandoned || b.Industry == IndustryKind.None) continue;
            jobs[(int)b.Industry] += b.Capacity;
            staff[(int)b.Industry] += b.Occupants;
        }
        // the city's figure speaks for the land that is there to be built on: a kind without any has no traffic
        // and no vacancies, so it always looks keen. With no land at all it tells whether anyone would come.
        Span<bool> open = stackalloc bool[IndustrySpecs.Kinds];
        var anyOpen = false;
        for (var c = 0; c < Grid.CellCount; c++)
        {
            if (Industry[c] == IndustryKind.None || open[(int)Industry[c]] || IndustryBlockAt(c) != IndustryBlock.None) continue;
            open[(int)Industry[c]] = anyOpen = true;
        }
        DemandI = -1;
        foreach (var k in IndustrySpecs.All)
        {
            var i = (int)k;
            var w = IndustrySpecs.CommuteWeight(k);
            var access = w * CommuteScore(k) + (1 - w) * FreightScore(k);
            var vacancy = jobs[i] > 0 ? (jobs[i] - staff[i]) / (float)jobs[i] : 0;
            var shortage = Math.Max(0, vacancy - IndustrySpecs.VacancyTolerated) * 2;
            _industryDemand[i] = Math.Clamp(Market(k) * (1.4f * access - 0.4f) - 0.04f * (Budget.Tax(k) - 9) - shortage, -1f, 1f);
            if (Budget.Tax(k) > IndustrySpecs.TaxTolerance(k)) _industryDemand[i] = Math.Min(_industryDemand[i], 0);
            if (open[i] || !anyOpen) DemandI = Math.Max(DemandI, _industryDemand[i]);
        }
    }

    /// <summary>Why a firm taxed at this rate would rather leave, the gravest reason first.</summary>
    internal static ExitReason ExitReasonOf(Building b, int tax) =>
        !b.HasUtilities ? ExitReason.Utilities
        : tax > IndustrySpecs.TaxTolerance(b.Industry) ? ExitReason.Tax
        : b.Occupants > 0 && b.Attendance < IndustrySpecs.ExitAttendance ? ExitReason.Attendance
        : b.FreightRatio >= IndustrySpecs.FreightAwful ? ExitReason.Freight
        : ExitReason.None;

    /// <summary>Sends one of the firm's lorries to a logistics park or out of town (§20).</summary>
    private void SendLorry(Building b, int dest)
    {
        var round = new Round { From = b, At = b.AccessCell, Started = Clock.PhysicsSeconds };
        round.Stops.Enqueue(dest);
        var id = _nextRound;
        _nextRound = (_nextRound + 1) % RoundWrap;
        _rounds[id] = round;
        _lorryOut[b.Id] = LorriesOut(b.Id) + 1;
        DriveOn(id, round);
    }

    private void DriveOn(int id, Round round)
    {
        var dest = round.Stops.Dequeue();
        round.Free += Math.Max(1, Grid.FromIndex(round.At).ManhattanTo(Grid.FromIndex(dest))) * Grid.CellMeters / IndustrySpecs.FreeFlowSpeed + LegSeconds;
        var from = round.At;
        round.At = dest;
        Traffic.Spawn(from, dest, FreightOwnerBase - id, KindTruck, Clock.PhysicsSeconds);
    }

    private void OnLorryArrive(int id, bool failed, float travel)
    {
        if (!_rounds.Remove(id, out var round)) return;
        var b = round.From;
        if (Buildings.ElementAtOrDefault(b.Id) != b || b.Abandoned)
        {
            LorryBack(b.Id);
            return;
        }
        round.Took = failed ? round.Free * IndustrySpecs.FreightAwful : round.Took + travel;
        if (failed || round.Stops.Count == 0)
        {
            LorryBack(b.Id);
            CountRound(b, round.Free, round.Took);
            return;
        }
        _rounds[id] = round;
        DriveOn(id, round);
    }

    private static void CountRound(Building b, float free, float took)
    {
        NoteFreightSent(b, free);
        b.FreightTripsToday++;
        b.FreightActualToday += took;
    }

    /// <summary>A lorry sets out from a firm: what a trip like it takes on empty streets feeds the firm's average.</summary>
    private static void NoteFreightSent(Building firm, float free) =>
        firm.FreightMean = firm.FreightMean <= 0 ? free : firm.FreightMean + (free - firm.FreightMean) * 0.05f;

    /// <summary>A lorry of the firm has ended its trip; one that never got through counts as the worst a trip can be.</summary>
    private static void NoteFreightDone(Building firm, bool failed, float travel)
    {
        firm.FreightTripsToday++;
        firm.FreightActualToday += failed ? firm.FreightMean * IndustrySpecs.FreightAwful : travel;
    }

    /// <summary>A worker's trip in: every workplace keeps its own, and each kind of industry its total.</summary>
    private void CountJobCommute(Building job, float minutes)
    {
        minutes = Math.Min(minutes, Specs.CommuteFailMinutes);
        job.CommuteSumToday += minutes;
        job.CommuteCountToday++;
        if (job.Industry == IndustryKind.None) return;
        _commuteSum[(int)job.Industry] += minutes;
        _commuteCount[(int)job.Industry]++;
    }

    /// <summary>Turns the day's lorry trips and commutes into yesterday's figures.</summary>
    private void IndustryDaily()
    {
        // a lorry stuck out there since long ago counts against its firm every day
        foreach (var r in _rounds.Values)
            if (Clock.PhysicsSeconds - r.Started > r.Free * IndustrySpecs.FreightAwful) CountRound(r.From, r.Free, r.Free * IndustrySpecs.FreightAwful);
        Span<float> actual = stackalloc float[IndustrySpecs.Kinds], free = stackalloc float[IndustrySpecs.Kinds];
        foreach (var b in Buildings)
        {
            if (b is null || b.Industry == IndustryKind.None) continue;
            var expected = b.FreightTripsToday * b.FreightMean;
            b.FreightRatio = expected > 0 ? b.FreightActualToday / expected : 1f;
            actual[(int)b.Industry] += b.FreightActualToday;
            free[(int)b.Industry] += expected;
            b.FreightActualToday = 0;
            b.FreightTripsToday = 0;
        }
        for (var k = 0; k < IndustrySpecs.Kinds; k++)
        {
            _freightYesterday[k] = free[k] > 0 ? actual[k] / free[k] : 1f;
            _commuteYesterday[k] = _commuteCount[k] > 0 ? _commuteSum[k] / _commuteCount[k] : 0;
            _commuteSum[k] = 0;
            _commuteCount[k] = 0;
        }
    }

    /// <summary>Cells to the nearest highway cell, or <see cref="int.MaxValue"/> on a map without one.</summary>
    public int HighwayDistance(int cell)
    {
        if (_highwayDistance is null)
        {
            _highwayDistance = new int[Grid.CellCount];
            Array.Fill(_highwayDistance, int.MaxValue);
            var queue = new Queue<int>();
            for (var i = 0; i < Grid.CellCount; i++)
                if (Roads.Highway[i]) { _highwayDistance[i] = 0; queue.Enqueue(i); }
            while (queue.TryDequeue(out var u))
                for (var d = 0; d < 4; d++)
                    if (Grid.Neighbor(u, d) is >= 0 and var n && _highwayDistance[n] == int.MaxValue)
                    {
                        _highwayDistance[n] = _highwayDistance[u] + 1;
                        queue.Enqueue(n);
                    }
        }
        return _highwayDistance[cell];
    }

    /// <summary>What land is worth with or without a building on it: what the buildings around earn on average, plus what its own surroundings do for it.</summary>
    public float LandValueAt(int cell)
    {
        var c = Grid.FromIndex(cell);
        const int radius = IndustrySpecs.LandValueRadius;
        float sum = 0;
        var n = 0;
        for (var dy = -radius; dy <= radius; dy++)
        for (var dx = -radius + Math.Abs(dy); dx <= radius - Math.Abs(dy); dx++)
        {
            var o = new Int2(c.X + dx, c.Y + dy);
            if (!Grid.InBounds(o) || BuildingAt[Grid.Index(o)] < 0) continue;
            if (Buildings[BuildingAt[Grid.Index(o)]] is not { Kind: BuildingKind.Zoned, Abandoned: false } b) continue;
            sum += b.OwnValue;
            n++;
        }
        return Math.Min(Math.Clamp((n > 0 ? sum / n : IndustrySpecs.BareLandValue) + LandLift(cell), 0f, 1f), LandCeiling(Zones[cell], cell));
    }

    /// <summary>What keeps firms of the cell's kind from moving in, or None when they would come.</summary>
    public IndustryBlock IndustryBlockAt(int cell) => Industry[cell] switch
    {
        IndustryKind.None => IndustryBlock.NotIndustry,
        IndustryKind.Logistics when HighwayDistance(cell) > IndustrySpecs.LogisticsHighwayCells => IndustryBlock.Highway,
        var k when Education < IndustrySpecs.EducationNeeded(k) => IndustryBlock.Education,
        IndustryKind.Headquarters when LandValueAt(cell) < IndustrySpecs.HeadquartersLandValue => IndustryBlock.LandValue,
        _ => IndustryBlock.None,
    };

    /// <summary>What keeps this whole kind away: the city's schooling, or else a fault shared by every empty cell set aside for it.</summary>
    public IndustryBlock KindBlock(IndustryKind k)
    {
        if (Education < IndustrySpecs.EducationNeeded(k)) return IndustryBlock.Education;
        var found = IndustryBlock.None;
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (Industry[i] != k || BuildingAt[i] >= 0) continue;
            found = IndustryBlockAt(i);
            if (found == IndustryBlock.None) return found;
        }
        return found;
    }

    /// <summary>Days each prepared cell has stood empty (not saved: a loaded city starts counting again).</summary>
    private readonly byte[] _idleDays = new byte[Grid.CellCount];

    private void CountIdleLand()
    {
        for (var i = 0; i < Grid.CellCount; i++)
            _idleDays[i] = IsEmptyIndustry(i) ? (byte)Math.Min(_idleDays[i] + 1, 255) : (byte)0;
    }

    private bool IsEmptyIndustry(int i) => Industry[i] != IndustryKind.None && BuildingAt[i] < 0;

    /// <summary>The middle cell of every block of prepared land that has stood empty for too long and is big enough to matter.</summary>
    public List<Int2> IdleIndustryBlocks()
    {
        var blocks = new List<Int2>();
        var seen = new HashSet<int>();
        var block = new List<int>();
        bool Idle(int i) => IsEmptyIndustry(i) && _idleDays[i] > IndustrySpecs.IdleDays && IndustryBlockAt(i) == IndustryBlock.None;
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (!Idle(i) || !seen.Add(i)) continue;
            block.Clear();
            block.Add(i);
            for (var at = 0; at < block.Count; at++)
            {
                for (var d = 0; d < 4; d++)
                    if (Grid.Neighbor(block[at], d) is >= 0 and var n && Idle(n) && seen.Add(n)) block.Add(n);
            }
            if (block.Count < IndustrySpecs.IdleBlockCells) continue;
            blocks.Add(MiddleOf(block));
        }
        return blocks;
    }

    /// <summary>Headquarters start the day together, whatever hours their staff kept before.</summary>
    private void KeepOfficeHours(int r, int job)
    {
        if (Buildings[job]!.Industry != IndustryKind.Headquarters) return;
        var minute = (short)Rng.Next(IndustrySpecs.HeadquartersWorkFrom, IndustrySpecs.HeadquartersWorkTo + 1);
        if (People.WorkMinute[r] == minute) return;
        People.WorkMinute[r] = minute;
        _departWork[minute].Add(r);
    }

    internal SaveGame.IndustryData CaptureIndustry() => new()
    {
        CommuteYesterday = [.. _commuteYesterday], FreightYesterday = [.. _freightYesterday], CommuteSum = [.. _commuteSum], CommuteCount = [.. _commuteCount],
    };

    private void RestoreIndustry(SaveGame.IndustryData? d)
    {
        if (d is not { CommuteYesterday.Length: IndustrySpecs.Kinds, FreightYesterday.Length: IndustrySpecs.Kinds, CommuteSum.Length: IndustrySpecs.Kinds, CommuteCount.Length: IndustrySpecs.Kinds }) return;
        d.CommuteYesterday.CopyTo(_commuteYesterday, 0);
        d.FreightYesterday.CopyTo(_freightYesterday, 0);
        d.CommuteSum.CopyTo(_commuteSum, 0);
        d.CommuteCount.CopyTo(_commuteCount, 0);
    }
}
