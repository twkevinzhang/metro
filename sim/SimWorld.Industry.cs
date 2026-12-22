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
            outlook[(int)k] = new(CommuteMinutes(k), FreightRatio(k), Budget.Tax(k), TaxRules.Pressure(Budget.Tax(k)));
        _industryDemand.Update(Clock.Day, View, Industry, IndustryBlocks(), outlook);
        DemandI = _industryDemand.Keenest;
    }

    /// <summary>Why a firm taxed at this rate would rather leave, the gravest reason first.</summary>
    internal static ExitReason ExitReasonOf(Building b, int tax) =>
        FirmRules.ExitReasonOf(new FirmDay(b.Industry, b.HasUtilities, tax, b.Occupants, b.Attendance, b.FreightRatio));

    /// <summary>A worker's trip in: every workplace keeps its own, and each kind of industry its total.</summary>
    private void CountJobCommute(Building job, float minutes)
    {
        minutes = Math.Min(minutes, Specs.CommuteFailMinutes);
        job.CommuteSumToday += minutes;
        job.CommuteCountToday++;
        _firmTraffic.CountCommute(job.Industry, minutes);
    }

    /// <summary>Turns the day's lorry trips and commutes into yesterday's figures.</summary>
    private void IndustryDaily()
    {
        _freight.CountStuck();
        _firmTraffic.CloseDay(View, FirmStates);
    }

    private StateView<FirmState> FirmStates => new(Buildings, b => b.FirmState);

    /// <inheritdoc cref="IndustryLand.HighwayDistance"/>
    public int HighwayDistance(int cell) => _industryLand.HighwayDistance(cell);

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
    public IndustryBlock IndustryBlockAt(int cell) =>
        _industryLand.BlockAt(cell, Education, FirmRules.JudgesLand(Industry[cell], Education) ? LandValueAt(cell) : 0);

    private IndustryBlock[] IndustryBlocks()
    {
        var blocks = new IndustryBlock[Grid.CellCount];
        for (var i = 0; i < blocks.Length; i++) blocks[i] = IndustryBlockAt(i);
        return blocks;
    }

    /// <inheritdoc cref="IndustryLand.KindBlock"/>
    public IndustryBlock KindBlock(IndustryKind k) => _industryLand.KindBlock(k, Education, IndustryBlocks());

    private void CountIdleLand() => _industryLand.CountIdleDay();

    /// <summary>The middle cell of every block of prepared land that has stood empty for too long and is big enough to matter.</summary>
    public List<Int2> IdleIndustryBlocks() => _industryLand.IdleBlocks(IndustryBlocks()).ConvertAll(MiddleOf);

    /// <summary>Headquarters start the day together, whatever hours their staff kept before.</summary>
    private void KeepOfficeHours(int r, int job)
    {
        if (Buildings[job]!.Industry != IndustryKind.Headquarters) return;
        var minute = (short)Rng.Next(IndustrySpecs.HeadquartersWorkFrom, IndustrySpecs.HeadquartersWorkTo + 1);
        if (People.WorkMinute[r] == minute) return;
        People.WorkMinute[r] = minute;
        _departWork[minute].Add(r);
    }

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
