namespace OpenCity.Sim;

/// <summary>What may stand on a plot, why land set aside for building stays empty, and what a building on it pays.</summary>
public sealed partial class SimWorld
{
    private readonly ZoneMap _land = new();
    private readonly StateView<LandState> _landStates;

    /// <summary>What land is worth with or without a building on it: what the buildings around earn on average, plus what its own surroundings do for it.</summary>
    public float LandValueAt(int cell) => LandValue.At(cell, Zones[cell], LandLift(cell), _shopNear[cell], View, _landStates, BuildingAt);

    /// <summary>Whether this building may stand there, money aside: free land, and a street beside it unless it is a park.</summary>
    public bool CanPlace(Int2 cell, BuildingKind kind)
    {
        foreach (var c in Lot(cell, Specs.Size(kind)))
            if (!CanBuildOn(c)) return false;
        return HasStreet(cell, kind);
    }

    /// <summary>Whether the lot opens onto a street, or is for a kind that needs none.</summary>
    public bool HasStreet(Int2 cell, BuildingKind kind) => Specs.IsPark(kind) || kind == BuildingKind.MetroPortal || AccessFor(cell, Specs.Size(kind)) >= 0;

    /// <summary>What keeps everybody away from an empty cell set aside for building, or None when they would come or it is not such a cell.</summary>
    public IndustryBlock LandBlockAt(int cell)
    {
        if (Zones[cell] == ZoneType.None || BuildingAt[cell] >= 0 || Roads.Lanes[cell] > 0 || Water[cell]) return IndustryBlock.None;
        if (Industry[cell] != IndustryKind.None && IndustryBlockAt(cell) is var why and not IndustryBlock.None) return why;
        if (AdjacentRoad(cell) < 0) return IndustryBlock.Road;
        if (Zones[cell] != ZoneType.Commercial) return IndustryBlock.None;
        return LowDensity[cell] ? _cornerShops.BlockAt(cell) : MallLevelAt(cell) == 0 ? IndustryBlock.Customers : IndustryBlock.None;
    }

    /// <summary>Which supplies a building put on this cell could get from the street beside it.</summary>
    public (bool Power, bool Water, bool Sewage) SuppliesAt(Int2 cell) =>
        Grid.InBounds(cell) && AdjacentRoad(Grid.Index(cell)) is >= 0 and var road ? (PowerReaches(road), WaterReaches(road), SewerReaches(road)) : default;

    /// <summary>The middle cell of every stretch of empty land that nobody can move onto for one and the same reason.</summary>
    public List<(Int2 Cell, IndustryBlock Why)> BlockedLand()
    {
        var found = new List<(Int2, IndustryBlock)>();
        var why = new IndustryBlock[Grid.CellCount];
        for (var i = 0; i < why.Length; i++) why[i] = LandBlockAt(i);
        var stretch = new List<int>();
        for (var i = 0; i < why.Length; i++)
        {
            if (why[i] == IndustryBlock.None) continue;
            var reason = why[i];
            stretch.Clear();
            stretch.Add(i);
            why[i] = IndustryBlock.None;
            for (var at = 0; at < stretch.Count; at++)
                for (var d = 0; d < 4; d++)
                    if (Grid.Neighbor(stretch[at], d) is >= 0 and var n && why[n] == reason)
                    {
                        why[n] = IndustryBlock.None;
                        stretch.Add(n);
                    }
            found.Add((MiddleOf(stretch), reason));
        }
        return found;
    }

    /// <summary>The cell of a stretch of land nearest to its centre.</summary>
    private static Int2 MiddleOf(List<int> cells)
    {
        int sx = 0, sy = 0;
        foreach (var i in cells)
        {
            sx += Grid.FromIndex(i).X;
            sy += Grid.FromIndex(i).Y;
        }
        var mid = new Int2(sx / cells.Count, sy / cells.Count);
        return Grid.FromIndex(cells.MinBy(i => Grid.FromIndex(i).ManhattanTo(mid)));
    }

    /// <summary>What a zoned building pays for the day so far; the rule is <see cref="Budget.TaxOf"/>.</summary>
    public long TaxOf(Building b)
    {
        var trade = b.IsMall ? Math.Min(CustomerRate(b), CommerceSpecs.FullRate) : 1;
        return Budget.TaxOf(new TaxBase(b.Zone, b.Industry, b.Low, b.Occupants, b.ArrivalsToday, Specs.LandTier(b.LandValue),
            b.Zone == ZoneType.Residential ? b.Education : Education, IndustrySpecs.TaxFactor(b.Industry), trade));
    }
}
