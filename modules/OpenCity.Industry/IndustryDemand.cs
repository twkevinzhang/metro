namespace OpenCity.Sim;

/// <summary>What firms of one kind hear of the city before they make up their minds.</summary>
/// <param name="CommuteMinutes">Average commute to the kind's workplaces.</param>
/// <param name="FreightRatio">How much longer than on empty streets its lorries take.</param>
/// <param name="TaxRate">In percent; past what the kind tolerates nobody comes.</param>
/// <param name="TaxPressure">What that rate takes off the demand.</param>
public readonly record struct KindOutlook(float CommuteMinutes, float FreightRatio, int TaxRate, float TaxPressure);

/// <summary>How much each kind of industry wants to come or expand. Nothing here depends on how many people live in the city.</summary>
/// <param name="seed">The map's: it sets when each market booms.</param>
public sealed class IndustryDemand(int seed)
{
    private readonly float[] _demand = new float[FirmSpecs.Kinds];

    /// <summary>-1..1.</summary>
    public float Of(IndustryKind k) => _demand[(int)k];

    /// <summary>
    /// The city's figure. It speaks for the land that is there to be built on: a kind without any has no traffic
    /// and no vacancies, so it always looks keen. With no land at all it tells whether anyone would come.
    /// </summary>
    public float Keenest { get; private set; }

    /// <summary>State of a kind's market beyond the city, 0.6..1: a slow wave.</summary>
    public float Market(IndustryKind k, int day)
    {
        var period = FirmSpecs.MarketPeriodDays(k);
        var phase = (int)(((long)seed * 31 + (int)k * 7) % period);
        return FirmSpecs.MarketMiddle + FirmSpecs.MarketSwing * MathF.Sin(MathF.Tau * (day + phase) / period);
    }

    /// <param name="land">By cell: the kind it is set aside for.</param>
    /// <param name="blocks">By cell: what keeps firms off it.</param>
    /// <param name="outlook">By <see cref="IndustryKind"/>.</param>
    public void Update(int day, IBuildings buildings, ReadOnlySpan<IndustryKind> land, ReadOnlySpan<IndustryBlock> blocks, ReadOnlySpan<KindOutlook> outlook)
    {
        Span<int> jobs = stackalloc int[FirmSpecs.Kinds], staff = stackalloc int[FirmSpecs.Kinds];
        for (var id = 0; id < buildings.Count; id++)
        {
            if (!buildings.Exists(id) || buildings.Abandoned(id) || buildings.Lot(id).Industry is var kind && kind == IndustryKind.None) continue;
            jobs[(int)kind] += buildings.Capacity(id);
            staff[(int)kind] += buildings.Occupants(id);
        }
        Span<bool> open = stackalloc bool[FirmSpecs.Kinds];
        var anyOpen = false;
        for (var c = 0; c < land.Length; c++)
            if (land[c] != IndustryKind.None && blocks[c] == IndustryBlock.None) open[(int)land[c]] = anyOpen = true;

        Keenest = -1;
        foreach (var k in FirmSpecs.All)
        {
            var i = (int)k;
            var o = outlook[i];
            var w = FirmSpecs.CommuteWeight(k);
            var access = w * FirmRules.CommuteScore(o.CommuteMinutes) + (1 - w) * FirmRules.FreightScore(o.FreightRatio);
            var vacancy = jobs[i] > 0 ? (jobs[i] - staff[i]) / (float)jobs[i] : 0;
            var shortage = Math.Max(0, vacancy - FirmSpecs.VacancyTolerated) * FirmSpecs.ShortageWeight;
            _demand[i] = Math.Clamp(Market(k, day) * (FirmSpecs.AccessGain * access - FirmSpecs.NoAccess) - o.TaxPressure - shortage, -1f, 1f);
            if (o.TaxRate > FirmSpecs.TaxTolerance(k)) _demand[i] = Math.Min(_demand[i], 0);
            if (open[i] || !anyOpen) Keenest = Math.Max(Keenest, _demand[i]);
        }
    }
}
