namespace OpenCity.Sim;

/// <summary>Everything the city can want more of, each with a demand of its own.</summary>
public enum Want : byte { Homes, Shops, Malls, Manufacturing, Logistics, Electronics, Headquarters }

/// <summary>What a demand comes from. The last four keep firms away that would like to come.</summary>
public enum WantCause : byte
{
    /// <summary>Nobody lives here yet.</summary>
    Nobody,
    OpenJobs, Outsiders, OutsideJobs, Jobless, People,
    ShopNear, Shoppers, Malls,
    Market, Commute, Freight, Vacancies,
    /// <summary>What looks like slow lorries is goods that nobody takes.</summary>
    Unshipped,
    NoLand, Education, Highway, LandValue,
}

/// <summary>How a cause bears on the demand: as it stands it holds it up or down, or it is what moved it since yesterday.</summary>
public enum WantTurn : byte { High, Low, Rose, Fell }

/// <param name="Now">The demand, -1..1.</param>
/// <param name="Change">Percentage points since the end of yesterday; null while yesterday is not known.</param>
/// <param name="Figure">The number behind the cause: people, jobs, minutes, a ratio or a share.</param>
public readonly record struct WantNote(Want Of, float Now, int? Change, WantCause Cause, WantTurn Turn, float Figure);

/// <summary>What each demand is made of now and was at the end of yesterday, and so why it is what it is.</summary>
public sealed class Wants
{
    public const int Count = 7;

    /// <summary>What a demand is worked out from. Sign: whether more of it raises the demand.</summary>
    private static readonly (WantCause Cause, int Sign)[]
        HomeFactors = [(WantCause.OpenJobs, 1), (WantCause.Outsiders, 1), (WantCause.OutsideJobs, 1), (WantCause.Jobless, -1), (WantCause.People, -1)],
        ShopFactors = [(WantCause.ShopNear, 1)],
        MallFactors = [(WantCause.Shoppers, 1), (WantCause.Malls, -1)],
        FirmFactors = [(WantCause.Market, 1), (WantCause.Commute, -1), (WantCause.Freight, -1), (WantCause.Vacancies, -1)];

    /// <summary>A middling market, and lorries and staff that get through as if nobody else were on the road.</summary>
    private static readonly float[] Untroubled = [FirmSpecs.MarketMiddle, 0, 1, 0];

    private readonly float[]?[] _now = new float[Count][], _before = new float[Count][];
    private int _unserved, _housed;

    public static Want Of(IndustryKind k) => (Want)((int)Want.Manufacturing + (int)k - (int)IndustryKind.Manufacturing);
    public static IndustryKind KindOf(Want w) => w < Want.Manufacturing ? IndustryKind.None : (IndustryKind)((int)w - (int)Want.Manufacturing + (int)IndustryKind.Manufacturing);

    public void Homes(in JobMarket m) => _now[(int)Want.Homes] = [m.Vacant, m.External, m.OutsideLeft, m.Unemployed, m.Population];
    /// <param name="unserved">Residents without a corner shop nearby, of the <paramref name="housed"/>.</param>
    public void Shops(int unserved, int housed)
    {
        (_unserved, _housed) = (unserved, housed);
        _now[(int)Want.Shops] = [housed > 0 ? unserved / (float)housed : 0];
    }
    public void Malls(int population, int customersNeeded) => _now[(int)Want.Malls] = [population, customersNeeded];
    public void Industry(IndustryKind k, in KindFactors f) => _now[(int)Of(k)] = [f.Market, f.CommuteMinutes, f.FreightRatio, f.Vacancy];

    /// <summary>What there is now becomes yesterday's.</summary>
    public void CloseDay()
    {
        for (var i = 0; i < Count; i++) _before[i] = _now[i];
    }

    private static (WantCause Cause, int Sign)[] FactorsOf(Want w) => w switch { Want.Homes => HomeFactors, Want.Shops => ShopFactors, Want.Malls => MallFactors, _ => FirmFactors };

    private static float Uncapped(Want w, float[] f) => w switch
    {
        Want.Homes => HomeDemand.Uncapped(new JobMarket((int)f[0], (int)f[1], (int)f[2], (int)f[3], (int)f[4])),
        Want.Shops => f[0],
        Want.Malls => Sim.Malls.UncappedDemand((int)f[0], (int)f[1]),
        _ => IndustryDemand.Uncapped(KindOf(w), new KindFactors(f[0], f[1], f[2], f[3])),
    };

    /// <summary>What one factor does to the demand, against what it would be with another value of it.</summary>
    private static float Effect(Want w, float[] f, int factor, float instead)
    {
        var other = (float[])f.Clone();
        other[factor] = instead;
        return Uncapped(w, f) - Uncapped(w, other);
    }

    private static float Demand(Want w, float[] f) => Math.Clamp(Uncapped(w, f), -1, 1);
    /// <summary>The way the player sees it.</summary>
    private static int Points(float demand) => (int)MathF.Round(demand * 100, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Why this demand is what it is: what moved it most since yesterday, or where nothing did, what weighs most as things stand.
    /// </summary>
    public WantNote Explain(Want w)
    {
        if (_now[(int)w] is not { } now) return new(w, 0, null, WantCause.Nobody, WantTurn.Low, 0);
        var demand = Demand(w, now);
        var before = _before[(int)w];
        int? change = before is null ? null : Points(demand) - Points(Demand(w, before));
        if (w == Want.Shops && _housed == 0 || w == Want.Malls && now[0] <= 0) return new(w, demand, change, WantCause.Nobody, WantTurn.Low, 0);
        if (change is not null and not 0 && Mover(w, now, before!, Math.Sign(change.Value)) is var moved and >= 0)
            return new(w, demand, change, FactorsOf(w)[moved].Cause, change > 0 ? WantTurn.Rose : WantTurn.Fell, now[moved]);
        var (cause, high, figure) = Standing(w, now);
        return new(w, demand, change, cause, high ? WantTurn.High : WantTurn.Low, figure);
    }

    /// <summary>The factor that did most to move the demand this way, or -1. It has to have moved that way itself, or the words would be untrue.</summary>
    private static int Mover(Want w, float[] now, float[] before, int way)
    {
        var factors = FactorsOf(w);
        var (best, most) = (-1, 0f);
        for (var i = 0; i < factors.Length; i++)
        {
            if (Math.Sign(now[i] - before[i]) * factors[i].Sign != way) continue;
            var effect = Effect(w, now, i, before[i]) * way;
            if (effect > most) (best, most) = (i, effect);
        }
        return best;
    }

    private (WantCause, bool high, float figure) Standing(Want w, float[] now)
    {
        switch (w)
        {
            case Want.Homes:
                if (Uncapped(w, now) <= 0) return now[3] > 0 ? (WantCause.Jobless, false, now[3]) : (WantCause.OpenJobs, false, Math.Max(0, now[0]));
                var most = 0;
                for (var i = 1; i < 3; i++) if (now[i] > now[most]) most = i;
                return (HomeFactors[most].Cause, true, now[most]);
            case Want.Shops:
                return (WantCause.ShopNear, _unserved > 0, _unserved);
            case Want.Malls:
                var spare = now[0] * ShopSpecs.ShopperShare - now[1];
                return (WantCause.Shoppers, spare > 0, Math.Abs(spare));
            default:
                var (best, effect) = (0, Effect(w, now, 0, Untroubled[0]));
                for (var i = 1; i < FirmFactors.Length; i++)
                    if (Effect(w, now, i, Untroubled[i]) is var e && Math.Abs(e) > Math.Abs(effect)) (best, effect) = (i, e);
                return (FirmFactors[best].Cause, effect >= 0, now[best]);
        }
    }

    /// <summary>What costs a kind of industry most of its demand right now, apart from the market.</summary>
    public (WantCause Cause, float Lost) WorstTrouble(IndustryKind k)
    {
        var w = Of(k);
        if (_now[(int)w] is not { } now) return default;
        (WantCause, float) worst = default;
        for (var i = 1; i < FirmFactors.Length; i++)
            if (-Effect(w, now, i, Untroubled[i]) is var lost && lost > worst.Item2) worst = (FirmFactors[i].Cause, lost);
        return worst;
    }
}
