namespace OpenCity.Sim;

/// <summary>Corner shops: which homes have one nearby, where another one would come, and what land is worth without.</summary>
public sealed partial class SimWorld
{
    /// <summary>By cell: a corner shop in business is near; and one is there at all, in business or not yet.</summary>
    private readonly bool[] _shopNear = new bool[Grid.CellCount], _shopPlanned = new bool[Grid.CellCount];
    private readonly bool[] _shopNearBefore = new bool[Grid.CellCount];

    /// <summary>A corner shop with staff, power and water is near.</summary>
    public bool ShopNear(Int2 cell) => Grid.InBounds(cell) && _shopNear[Grid.Index(cell)];

    /// <summary>A corner shop stands near, even if it has not opened yet.</summary>
    public bool ShopPlanned(Int2 cell) => Grid.InBounds(cell) && _shopPlanned[Grid.Index(cell)];

    /// <summary>People who live in reach of a corner shop.</summary>
    public int ResidentsServed(Building cornerShop) => ResidentsInReach(cornerShop, CommerceSpecs.CornerShopRadius);

    /// <summary>Finds out afresh which cells have a corner shop nearby; true when that changed for any shop in business.</summary>
    private bool CoverHomes()
    {
        _shopNear.CopyTo(_shopNearBefore, 0);
        Array.Clear(_shopNear);
        Array.Clear(_shopPlanned);
        foreach (var b in Buildings)
        {
            if (b is not { IsCornerShop: true, Abandoned: false }) continue;
            Reach.Mark(b.Cell, b.Size, CommerceSpecs.CornerShopRadius, _shopPlanned);
            if (IsOpen(b)) Reach.Mark(b.Cell, b.Size, CommerceSpecs.CornerShopRadius, _shopNear);
        }
        return !_shopNear.AsSpan().SequenceEqual(_shopNearBefore);
    }

    /// <summary>The homes that a corner shop on this cell would be the first to serve, by their top-left cell.</summary>
    public void HomesWithoutShop(Int2 at, List<Int2> into)
    {
        into.Clear();
        const int r = CommerceSpecs.CornerShopRadius;
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
        {
            var c = new Int2(at.X + dx, at.Y + dy);
            if (!Grid.InBounds(c) || dx * dx + dy * dy > (r + 1) * (r + 1)) continue;
            if (BuildingOn(c) is { Zone: ZoneType.Residential, Abandoned: false } home && home.Cell == c && !_shopPlanned[Grid.Index(c)]) into.Add(c);
        }
    }

    private float LandCeiling(ZoneType zone, int cell) => zone == ZoneType.Residential && !_shopNear[cell] ? CommerceSpecs.NoShopLandValue : 1;

    /// <summary>Why no corner shop would open on this cell: the homes around have one, or there are none. None when one would come.</summary>
    private IndustryBlock CornerShopBlockAt(int cell)
    {
        const int r = CommerceSpecs.CornerShopRadius;
        var at = Grid.FromIndex(cell);
        var why = IndustryBlock.Customers;
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
        {
            var c = new Int2(at.X + dx, at.Y + dy);
            if (!Grid.InBounds(c) || dx * dx + dy * dy > (r + 1) * (r + 1)) continue;
            if (BuildingOn(c) is not { Zone: ZoneType.Residential, Abandoned: false }) continue;
            if (!_shopPlanned[Grid.Index(c)]) return IndustryBlock.None;
            why = IndustryBlock.ShopNearby;
        }
        return why;
    }
}
