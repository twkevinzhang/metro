namespace OpenCity.Sim;

/// <summary>What every building needs to grow a level, whatever its zone; customers, neighbours and supplies are for others to judge.</summary>
public static class UpgradeRules
{
    /// <summary>Whether a higher level is open to a building at all: a shop whose land was set aside for the other kind stays as it is.</summary>
    /// <param name="lowLand">Whether the land is set aside for corner shops now. Of no matter to industry.</param>
    public static bool CanGrow(in Lot lot, LandState building, bool lowLand) =>
        lot.Kind == BuildingKind.Zoned && !building.Abandoned && building.Level < LandSpecs.MaxLevel && (lot.Industry != IndustryKind.None || lot.Low == lowLand);

    /// <summary>Land value a building of this level needs to go up one.</summary>
    public static float ValueNeeded(int level) => LandSpecs.UpgradeValueBase + LandSpecs.UpgradeValuePerLevel * level;

    /// <summary>Chance that a building with enough good days behind it grows tonight: the better its land and its commute, the sooner.</summary>
    /// <param name="commute">How good the commute of its people is, 0..1.</param>
    public static double Chance(LandState building, float commute) =>
        Pace((building.LandValue - ValueNeeded(building.Level)) / LandSpecs.UpgradeValueSpare) * Pace(commute);

    private static double Pace(float score) => LandSpecs.SlowestUpgrade + (1 - LandSpecs.SlowestUpgrade) * Math.Clamp(score, 0f, 1f);

    /// <summary>Whether people and land keep a building from growing.</summary>
    /// <param name="lift">What its surroundings do to its land.</param>
    public static UpgradeNeed Lacks(LandState building, ZoneType zone, int occupants, int capacity, float lift, bool shopNear)
    {
        var need = UpgradeNeed.None;
        if (occupants < capacity * LandSpecs.FullEnough) need |= UpgradeNeed.Full;
        var land = ValueNeeded(building.Level);
        if (building.LandValue < land)
            need |= zone == ZoneType.Residential && !shopNear && LandValue.Merit(building.OwnValue, lift) >= land ? UpgradeNeed.Shop : UpgradeNeed.LandValue;
        return need;
    }

    /// <summary>The same for how many people come to work and to shop around in a day. Only the last level asks for them.</summary>
    /// <param name="needed">See <see cref="LandSpecs.BustleNeeded"/>.</param>
    public static UpgradeNeed Lacks(int level, int bustle, int needed) => level == LandSpecs.MaxLevel - 1 && bustle < needed ? UpgradeNeed.Bustle : UpgradeNeed.None;

    /// <summary>The same for how much the city wants of its kind; malls and corner shops go by who lives around instead.</summary>
    public static UpgradeNeed Lacks(float demand) => demand < LandSpecs.DemandNeeded ? UpgradeNeed.Demand : UpgradeNeed.None;
}
