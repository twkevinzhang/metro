namespace OpenCity.Sim;

/// <summary>What to do about the demands an adviser speaks of.</summary>
public enum WantTip : byte
{
    None,
    /// <summary>Zone more of it.</summary>
    Zone,
    /// <summary>There is land set aside for it already that nobody has built on.</summary>
    EmptyLand,
    /// <summary>There is enough of it.</summary>
    Enough,
    /// <summary>Homes: nobody comes without work. Shops: nobody lives here yet.</summary>
    MoreJobs, MoreHomes,
    Commute, Freight, Staff,
    /// <summary>Its goods have nowhere to go: build logistics.</summary>
    Unshipped,
    Schools, LandValue,
    /// <summary>Homes would grow taller if only more people came by.</summary>
    Bustle,
}

/// <param name="About">What it is about.</param>
/// <param name="Cells">For <see cref="WantTip.EmptyLand"/>: how many are left.</param>
public readonly record struct WantAdvice(WantTip Tip, Want About, int Cells = 0);

/// <summary>Why the city wants what it wants, for the advisers to tell.</summary>
public sealed partial class SimWorld
{
    /// <summary>A demand from here on is worth zoning for; below that there is enough.</summary>
    private const float WorthZoning = LandSpecs.DemandNeeded;
    /// <summary>What a trouble has to cost a kind of industry before it comes before everything else.</summary>
    private const float TroubleCounts = 0.1f;
    /// <summary>Fewer empty cells than this are left-overs.</summary>
    private const int EmptyCells = FirmSpecs.IdleBlockCells;

    private readonly Wants _wants = new();
    private readonly IndustryBlock[] _wantBlocks = new IndustryBlock[FirmSpecs.Kinds];
    private readonly int[] _emptyLand = new int[Wants.Count];
    private readonly bool[] _anyLand = new bool[FirmSpecs.Kinds];
    private int _landLookedAt = -1;

    /// <summary>The demands this adviser speaks of; none for most of them.</summary>
    public static Want[] WantsOf(Adviser who) => who switch
    {
        Adviser.Homes => [Want.Homes],
        Adviser.Shops => [Want.Shops, Want.Malls],
        Adviser.Industry => [Want.Manufacturing, Want.Logistics, Want.Electronics, Want.Headquarters],
        _ => [],
    };

    /// <summary>Why this demand is what it is. Where firms would come but for something in their way, that.</summary>
    public WantNote Explain(Want w)
    {
        var note = _wants.Explain(w);
        if (note is { Cause: WantCause.Freight, Turn: WantTurn.Low or WantTurn.Fell } && Unshipped(Wants.KindOf(w))) note = note with { Cause = WantCause.Unshipped };
        return note.Now >= WorthZoning && KeptOffBy(w) is { } cause ? note with { Cause = cause, Turn = WantTurn.Low, Figure = 0 } : note;
    }

    /// <summary>Whether firms of this kind are held up more by nobody taking their goods than by the roads.</summary>
    private bool Unshipped(IndustryKind k)
    {
        var (roads, yard) = (0f, 0f);
        foreach (var b in Buildings)
        {
            if (b is not { Zone: ZoneType.Industrial, Abandoned: false } || b.Industry != k) continue;
            var held = b.LastDay.HeldUp;
            roads += held.Roads;
            yard += held.Yard;
        }
        return yard > roads;
    }

    private WantCause? KeptOffBy(Want w)
    {
        var k = Wants.KindOf(w);
        if (k == IndustryKind.None) return null;
        LookAtLand();
        return _wantBlocks[(int)k] switch
        {
            IndustryBlock.Education => WantCause.Education,
            _ when !_anyLand[(int)k] => WantCause.NoLand,
            IndustryBlock.LandValue => WantCause.LandValue,
            _ => null,
        };
    }

    /// <summary>What the player had better do first about the demands this adviser speaks of.</summary>
    public WantAdvice TipFrom(Adviser who)
    {
        switch (who)
        {
            case Adviser.Homes:
                return DemandR >= WorthZoning ? ZoneFor(Want.Homes) is { Tip: WantTip.EmptyLand } land ? land : ManyHomesTooQuiet ? new(WantTip.Bustle, Want.Homes) : new(WantTip.Zone, Want.Homes) : new(DemandR <= 0 ? WantTip.MoreJobs : WantTip.Enough, Want.Homes);
            case Adviser.Shops:
                if (Population == 0) return new(WantTip.MoreHomes, Want.Shops);
                var keener = DemandC > DemandCorner ? Want.Malls : Want.Shops;
                return Math.Max(DemandC, DemandCorner) >= WorthZoning ? ZoneFor(keener) : new(WantTip.Enough, keener);
            case Adviser.Industry:
                var (trouble, lost, whose) = (WantCause.Nobody, 0f, Want.Manufacturing);
                foreach (var k in FirmSpecs.All)
                    if (_wants.WorstTrouble(k) is var t && t.Lost > lost) (trouble, lost, whose) = (t.Cause, t.Lost, Wants.Of(k));
                if (lost >= TroubleCounts)
                    return new(trouble switch { WantCause.Commute => WantTip.Commute, WantCause.Freight => Unshipped(Wants.KindOf(whose)) ? WantTip.Unshipped : WantTip.Freight, _ => WantTip.Staff }, whose);
                // the keenest that could come, or else what stands in the way of the keenest
                WantAdvice blocked = default;
                foreach (var w in WantsOf(who).OrderByDescending(w => IndustryDemand(Wants.KindOf(w))))
                {
                    if (IndustryDemand(Wants.KindOf(w)) < WorthZoning) break;
                    if (KeptOffBy(w) is null or WantCause.NoLand) return ZoneFor(w);
                    if (blocked.Tip == WantTip.None) blocked = new(KeptOffBy(w) switch { WantCause.Education => WantTip.Schools, _ => WantTip.LandValue }, w);
                }
                return blocked.Tip != WantTip.None ? blocked : new(WantTip.Enough, Want.Manufacturing);
            default:
                return default;
        }
    }

    private WantAdvice ZoneFor(Want w)
    {
        LookAtLand();
        return _emptyLand[(int)w] is var n and >= EmptyCells ? new(WantTip.EmptyLand, w, n) : new(WantTip.Zone, w);
    }

    /// <summary>Counts the land set aside for each kind of building that nobody has built on. Once for every change of the city.</summary>
    private void LookAtLand()
    {
        if (_landLookedAt == CityVersion) return;
        _landLookedAt = CityVersion;
        Array.Clear(_emptyLand);
        Array.Clear(_anyLand);
        var blocks = IndustryBlocks();
        foreach (var k in FirmSpecs.All) _wantBlocks[(int)k] = _industryLand.KindBlock(k, Hireable(k), blocks);
        for (var i = 0; i < Grid.CellCount; i++)
        {
            var z = Zones[i];
            if (z == ZoneType.None) continue;
            if (z == ZoneType.Industrial) _anyLand[(int)Industry[i]] = true;
            if (BuildingAt[i] >= 0 || Roads.Lanes[i] > 0 || Water[i] || IsBesideHighway(Grid.FromIndex(i))) continue;
            _emptyLand[(int)(z switch { ZoneType.Residential => Want.Homes, ZoneType.Commercial => LowDensity[i] ? Want.Shops : Want.Malls, _ => Wants.Of(Industry[i]) })]++;
        }
    }
}
