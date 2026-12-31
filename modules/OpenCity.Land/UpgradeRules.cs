namespace OpenCity.Sim;

/// <summary>What every building needs to grow a level, whatever its zone; customers, neighbours and supplies are for others to judge.</summary>
public static class UpgradeRules
{
    /// <summary>Whether a higher level is open to a building at all: a shop whose land was set aside for the other kind stays as it is.</summary>
    /// <param name="lowLand">Whether the land is set aside for corner shops now. Of no matter to industry.</param>
    public static bool CanGrow(in Lot lot, LandState building, bool lowLand) =>
        lot.Kind == BuildingKind.Zoned && !building.Abandoned && building.Level < LandSpecs.MaxLevel && (lot.Industry != IndustryKind.None || lot.Low == lowLand);

    /// <summary>Chance that a building with enough good days behind it grows tonight: the better the commute, the sooner.</summary>
    /// <param name="commute">How good the commute of its people is, 0..1.</param>
    public static double Chance(float commute) => LandSpecs.SlowestUpgrade + (1 - LandSpecs.SlowestUpgrade) * Math.Clamp(commute, 0f, 1f);

    /// <summary>What a building lacks of people, and a home of shops: the tallest of them stand only where there is one nearby.</summary>
    /// <param name="shopNear">Whether an open corner shop serves the place. Of no matter to workplaces.</param>
    public static UpgradeNeed Lacks(LandState building, ZoneType zone, int occupants, int capacity, bool shopNear)
    {
        var need = UpgradeNeed.None;
        if (occupants < capacity * LandSpecs.FullEnough) need |= UpgradeNeed.Full;
        if (zone == ZoneType.Residential && !shopNear && building.Level == LandSpecs.MaxLevel - 1) need |= UpgradeNeed.Shop;
        return need;
    }

    /// <summary>The same for how many people come to work and to shop around in a day. Only the last level asks for them.</summary>
    /// <param name="needed">See <see cref="LandSpecs.BustleNeeded"/>.</param>
    /// <param name="happy">Whether the people who live there are happy enough to do without. Never so for workplaces.</param>
    public static UpgradeNeed Lacks(int level, int bustle, int needed, bool happy = false) => level == LandSpecs.MaxLevel - 1 && bustle < needed && !happy ? UpgradeNeed.Bustle : UpgradeNeed.None;

    /// <summary>The same for how much the city wants of its kind; malls and corner shops go by who lives around instead.</summary>
    public static UpgradeNeed Lacks(float demand) => demand < LandSpecs.DemandNeeded ? UpgradeNeed.Demand : UpgradeNeed.None;
}
