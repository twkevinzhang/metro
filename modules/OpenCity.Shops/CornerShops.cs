namespace OpenCity.Sim;

/// <summary>Corner shops: which homes have one nearby, and where another one would come.</summary>
/// <param name="buildingAt">By cell: the number of the building on it, or -1.</param>
public sealed class CornerShops(IBuildings buildings, IReadOnlyList<int> buildingAt)
{
    private readonly bool[] _near = new bool[Grid.CellCount], _planned = new bool[Grid.CellCount], _nearBefore = new bool[Grid.CellCount];

    /// <summary>By cell: a corner shop in business is near.</summary>
    public bool[] Near => _near;
    /// <summary>By cell: a corner shop stands near, in business or not yet.</summary>
    public bool[] Planned => _planned;

    /// <summary>Finds out afresh which cells have a corner shop nearby; true when that changed for any shop in business.</summary>
    /// <param name="shops">All corner shops; derelict ones do not count.</param>
    public bool Cover(IReadOnlyList<int> shops)
    {
        _near.CopyTo(_nearBefore, 0);
        Array.Clear(_near);
        Array.Clear(_planned);
        foreach (var id in shops)
        {
            if (buildings.Abandoned(id)) continue;
            var lot = buildings.Lot(id);
            Plan(lot);
            if (ShopRules.IsOpen(buildings, id)) Reach.Mark(lot.Cell, lot.Size, ShopSpecs.CornerShopRadius, _near);
        }
        return !_near.AsSpan().SequenceEqual(_nearBefore);
    }

    /// <summary>A corner shop went up: the next one has to look for other homes, even before this one opens.</summary>
    public void Plan(in Lot shop) => Reach.Mark(shop.Cell, shop.Size, ShopSpecs.CornerShopRadius, _planned);

    /// <summary>The home on a cell, null when there is none or it is derelict.</summary>
    private Lot? HomeOn(Int2 c) =>
        Grid.InBounds(c) && buildingAt[Grid.Index(c)] is var id and >= 0 && buildings.Lot(id) is { Zone: ZoneType.Residential } lot && !buildings.Abandoned(id) ? lot : null;

    /// <summary>People who live in reach of a corner shop.</summary>
    public int ResidentsServed(in Lot shop)
    {
        const int r = ShopSpecs.CornerShopRadius;
        var n = 0;
        for (var dy = -r; dy < shop.Size + r; dy++)
        for (var dx = -r; dx < shop.Size + r; dx++)
        {
            var c = new Int2(shop.Cell.X + dx, shop.Cell.Y + dy);
            if (Reach.Covers(shop.Cell, shop.Size, c, r) && HomeOn(c) is { } home) n += buildings.Occupants(home.Id);
        }
        return n;
    }

    /// <summary>Whether too few people live around a corner shop of this level for it to grow.</summary>
    public bool LacksHomes(in Lot shop, int level) => ResidentsServed(shop) < (level == 1 ? ShopSpecs.ResidentsForLevel2 : ShopSpecs.ResidentsForLevel3);

    /// <summary>The homes that a corner shop on this cell would be the first to serve, by their top-left cell.</summary>
    public void HomesWithoutShop(Int2 at, List<Int2> into)
    {
        into.Clear();
        const int r = ShopSpecs.CornerShopRadius;
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
        {
            var c = new Int2(at.X + dx, at.Y + dy);
            if (!Grid.InBounds(c) || dx * dx + dy * dy > (r + 1) * (r + 1)) continue;
            if (HomeOn(c) is { } home && home.Cell == c && !_planned[Grid.Index(c)]) into.Add(c);
        }
    }

    /// <summary>Why no corner shop would open on this cell: the homes around have one, or there are none. None when one would come.</summary>
    public IndustryBlock BlockAt(int cell)
    {
        const int r = ShopSpecs.CornerShopRadius;
        var at = Grid.FromIndex(cell);
        var why = IndustryBlock.Customers;
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
        {
            var c = new Int2(at.X + dx, at.Y + dy);
            if (!Grid.InBounds(c) || dx * dx + dy * dy > (r + 1) * (r + 1)) continue;
            if (HomeOn(c) is null) continue;
            if (!_planned[Grid.Index(c)]) return IndustryBlock.None;
            why = IndustryBlock.ShopNearby;
        }
        return why;
    }
}
