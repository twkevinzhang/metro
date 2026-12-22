namespace OpenCity.Sim;

/// <summary>What counts as a shop, and when a business is open.</summary>
public static class ShopRules
{
    /// <summary>A large shop that lives off the customers who travel to it.</summary>
    public static bool IsMall(in Lot lot) => lot is { Kind: BuildingKind.Zoned, Zone: ZoneType.Commercial, Low: false };

    /// <summary>Open for business: supplied, staffed and on a street. Goes for the parks that malls order from as well.</summary>
    public static bool IsOpen(IBuildings buildings, int id) =>
        !buildings.Abandoned(id) && buildings.HasUtilities(id) && buildings.Occupants(id) > 0 && buildings.Lot(id).AccessCell >= 0;
}
