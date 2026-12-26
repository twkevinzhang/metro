namespace OpenCity.Sim;

/// <summary>What firms of one kind hear of the city before they make up their minds.</summary>
/// <param name="CommuteMinutes">Average commute to the kind's workplaces.</param>
/// <param name="FreightRatio">How much longer than on empty streets its lorries take.</param>
public readonly record struct KindOutlook(float CommuteMinutes, float FreightRatio);

/// <summary>What a kind's demand is made of.</summary>
/// <param name="Market">See <see cref="IndustryDemand.Market"/>.</param>
/// <param name="Vacancy">Share of the kind's jobs that nobody has.</param>
public readonly record struct KindFactors(float Market, float CommuteMinutes, float FreightRatio, float Vacancy);

/// <summary>How much each kind of industry wants to come or expand. Nothing here depends on how many people live in the city.</summary>
/// <param name="seed">The map's: it sets when each market booms.</param>
public sealed class IndustryDemand(int seed)
{
    private readonly float[] _demand = new float[FirmSpecs.Kinds];
    private readonly KindFactors[] _factors = new KindFactors[FirmSpecs.Kinds];

    /// <summary>-1..1.</summary>
    public float Of(IndustryKind k) => _demand[(int)k];

    /// <summary>What <see cref="Of"/> came from.</summary>
    public KindFactors FactorsOf(IndustryKind k) => _factors[(int)k];

    /// <summary>A kind's demand before it is capped.</summary>
    public static float Uncapped(IndustryKind k, in KindFactors f)
    {
        var w = FirmSpecs.CommuteWeight(k);
        var access = w * FirmRules.CommuteScore(f.CommuteMinutes) + (1 - w) * FirmRules.FreightScore(f.FreightRatio);
        var shortage = Math.Max(0, f.Vacancy - FirmSpecs.VacancyTolerated) * FirmSpecs.ShortageWeight;
        return f.Market * (FirmSpecs.AccessGain * access - FirmSpecs.NoAccess) - shortage;
    }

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
            _factors[i] = new(Market(k, day), o.CommuteMinutes, o.FreightRatio, jobs[i] > 0 ? (jobs[i] - staff[i]) / (float)jobs[i] : 0);
            _demand[i] = Math.Clamp(Uncapped(k, _factors[i]), -1f, 1f);
            if (open[i] || !anyOpen) Keenest = Math.Max(Keenest, _demand[i]);
        }
    }
}
