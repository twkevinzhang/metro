namespace OpenCity.Sim;

/// <summary>What the city tells its industry and asks of it: which firms would come, why they stay away, and how their staff and lorries got through.</summary>
public sealed partial class SimWorld
{
    private readonly IndustryLand _industryLand;
    private readonly IndustryDemand _industryDemand;
    private readonly FirmTraffic _firmTraffic = new();

    /// <inheritdoc cref="FirmTraffic.CommuteMinutes"/>
    public float CommuteMinutes(IndustryKind k) => _firmTraffic.CommuteMinutes(k);
    /// <inheritdoc cref="FirmTraffic.FreightRatio"/>
    public float FreightRatio(IndustryKind k) => _firmTraffic.FreightRatio(k);
    public float CommuteScore(IndustryKind k) => CommuteScoreOf(CommuteMinutes(k));
    public float FreightScore(IndustryKind k) => FreightScoreOf(FreightRatio(k));
    /// <inheritdoc cref="FirmRules.CommuteScore"/>
    public static float CommuteScoreOf(float minutes) => FirmRules.CommuteScore(minutes);
    public static float FreightScoreOf(float ratio) => FirmRules.FreightScore(ratio);

    /// <summary>How much firms of this kind want to come or expand, -1..1.</summary>
    public float IndustryDemand(IndustryKind k) => _industryDemand.Of(k);

    /// <inheritdoc cref="OpenCity.Sim.IndustryDemand.Market"/>
    public float Market(IndustryKind k) => Market(k, Clock.Day);

    public float Market(IndustryKind k, int day) => _industryDemand.Market(k, day);

    private void UpdateIndustryDemand()
    {
        Span<KindOutlook> outlook = stackalloc KindOutlook[IndustrySpecs.Kinds];
        foreach (var k in IndustrySpecs.All)
            outlook[(int)k] = new(CommuteMinutes(k), FreightRatio(k));
        _industryDemand.Update(Clock.Day, View, Industry, IndustryBlocks(), outlook);
        DemandI = _industryDemand.Keenest;
    }

    /// <summary>Why whoever is in a building would rather move after today; see <see cref="MoveOut"/>.</summary>
    internal static ExitReason ExitReasonOf(Building b, float firmAttendance = MoveOut.FirmAttendance) =>
        MoveOut.ReasonOf(new DayAt(b.Zone, b.Industry, b.HasUtilities, b.Occupants, b.Attendance, b.FreightRatio, b.CommuteYesterday), firmAttendance);

    /// <summary>A worker's trip in: the workplace has counted it already, and each kind of industry keeps its total.</summary>
    private void CountJobCommute(Building job, float minutes)
    {
        _firmTraffic.CountCommute(job.Industry, minutes);
    }

    /// <summary>Turns the day's lorry trips and commutes into yesterday's figures.</summary>
    private void IndustryDaily()
    {
        _freight.CountStuck();
        ReadLastHour();
        _firmTraffic.CloseDay(View, FirmStates);
    }

    private StateView<FirmState> FirmStates => new(Buildings, b => b.FirmState);

    /// <inheritdoc cref="IndustryLand.HighwayDistance"/>
    public int HighwayDistance(int cell) => _industryLand.HighwayDistance(cell);

    /// <summary>By kind: see <see cref="Hireable"/>. Counted at each city step, and brought down by every firm that moves in meanwhile.</summary>
    private readonly int[] _hireable = new int[FirmSpecs.Kinds];

    /// <summary>
    /// People schooled enough for a kind that it could still win over: those who hold no post asking for as much, less
    /// the posts of this kind that stand open already. The same people do not bring one firm after another.
    /// </summary>
    public int Hireable(IndustryKind k) => _hireable[(int)k];

    private void CountHireable()
    {
        foreach (var k in FirmSpecs.All)
        {
            var need = Shared.SchoolingNeeded(k);
            if (need == Schooling.None) continue;
            var open = 0;
            foreach (var b in Buildings)
                if (b is { Abandoned: false } && b.Industry == k) open += Math.Max(0, b.Capacity - b.Occupants);
            _hireable[(int)k] = Math.Max(0, Life.Hireable(need) - open);
        }
    }

    /// <summary>For tests: everybody who lives here has finished this stage of school.</summary>
    internal void TeachEveryone(Schooling level)
    {
        for (var r = 0; r < People.Capacity; r++)
            if (People.Alive[r] && People.Home[r] >= 0) Life.Grant(r, level);
        CountHireable();
        RecomputeCivic();
    }

    /// <summary>What keeps firms of the cell's kind from moving in, or None when they would come.</summary>
    public IndustryBlock IndustryBlockAt(int cell) =>
        _industryLand.BlockAt(cell, Hireable(Industry[cell]), FirmRules.JudgesLand(Industry[cell], Hireable(Industry[cell])) ? LandValueAt(cell) : 0);

    private IndustryBlock[] IndustryBlocks()
    {
        var blocks = new IndustryBlock[Grid.CellCount];
        for (var i = 0; i < blocks.Length; i++) blocks[i] = IndustryBlockAt(i);
        return blocks;
    }

    /// <inheritdoc cref="IndustryLand.KindBlock"/>
    public IndustryBlock KindBlock(IndustryKind k) => _industryLand.KindBlock(k, Hireable(k), IndustryBlocks());

    private void CountIdleLand() => _industryLand.CountIdleDay();

    /// <summary>The middle cell of every block of prepared land that has stood empty for too long and is big enough to matter.</summary>
    public List<Int2> IdleIndustryBlocks() => _industryLand.IdleBlocks(IndustryBlocks()).ConvertAll(MiddleOf);

    internal SaveGame.IndustryData CaptureIndustry()
    {
        var t = _firmTraffic.Capture();
        return new() { CommuteYesterday = t.CommuteYesterday, FreightYesterday = t.FreightYesterday, CommuteSum = t.CommuteSum, CommuteCount = t.CommuteCount };
    }

    private void RestoreIndustry(SaveGame.IndustryData? d)
    {
        if (d is not null) _firmTraffic.Restore(new(d.CommuteYesterday, d.FreightYesterday, d.CommuteSum, d.CommuteCount));
    }
}
