namespace OpenCity.Sim;

/// <summary>Corner shops, by the names the rest of the city knows them by; <see cref="CornerShops"/> does the work.</summary>
public sealed partial class SimWorld
{
    private readonly CornerShops _cornerShops;
    private readonly List<int> _cornerShopIds = [];
    private bool[] _shopNear => _cornerShops.Near;

    /// <summary>A corner shop with staff, power and water is near.</summary>
    public bool ShopNear(Int2 cell) => Grid.InBounds(cell) && _shopNear[Grid.Index(cell)];

    /// <summary>A corner shop stands near, even if it has not opened yet.</summary>
    public bool ShopPlanned(Int2 cell) => Grid.InBounds(cell) && _cornerShops.Planned[Grid.Index(cell)];

    /// <inheritdoc cref="CornerShops.ResidentsServed"/>
    public int ResidentsServed(Building cornerShop) => _cornerShops.ResidentsServed(cornerShop.Lot);

    /// <inheritdoc cref="CornerShops.Cover"/>
    private bool CoverHomes()
    {
        _cornerShopIds.Clear();
        foreach (var b in Buildings)
            if (b is { IsCornerShop: true }) _cornerShopIds.Add(b.Id);
        var changed = _cornerShops.Cover(_cornerShopIds);
        CountCornerDemand();
        return changed;
    }

    /// <inheritdoc cref="CornerShops.HomesWithoutShop"/>
    public void HomesWithoutShop(Int2 at, List<Int2> into) => _cornerShops.HomesWithoutShop(at, into);
}
