namespace OpenCity.Sim;

/// <summary>Buildings go up, grow a level and are given up.</summary>
public sealed partial class SimWorld
{
    private void Grow()
    {
        for (var i = 0; i < Grid.CellCount; i++)
        {
            var z = Zones[i];
            if (z == ZoneType.None || BuildingAt[i] >= 0 || Roads.Lanes[i] > 0 || Water[i]) continue;
            // shops ask who would come to this very spot, not for demand in the city at large
            var mall = z == ZoneType.Commercial && !LowDensity[i];
            var corner = z == ZoneType.Commercial && LowDensity[i];
            var demand = mall || corner ? 1 : z == ZoneType.Industrial ? IndustryDemand(Industry[i]) : Demand(z);
            if (demand <= 0) continue;
            var road = AdjacentRoad(i);
            if (road < 0 || !_powerReach[road] || !_waterReach[road]) continue;
            // a firm the grid cannot supply would stand dark, take nothing, and leave the same gap for the next one
            var load = z == ZoneType.Industrial ? IndustrySpecs.LoadPerLevel(Industry[i]) : 1;
            if (_powerSpare < load || _waterSpare < load) continue;
            if (Rng.NextDouble() > demand * 0.12 * GrowthPace) continue;
            if (z == ZoneType.Industrial && IndustryBlockAt(i) != IndustryBlock.None) continue;
            if (mall && ExpectedCustomers(i, 1) < CommerceSpecs.CustomersNeeded(1)) continue;
            if (corner && CornerShopBlockAt(i) != IndustryBlock.None) continue;
            var b = Build(Grid.FromIndex(i));
            if (mall) MallGrew(b);
            if (corner) Reach.Mark(b.Cell, b.Size, CommerceSpecs.CornerShopRadius, _shopPlanned);
        }

        foreach (var b in Buildings)
        {
            if (b is null || !CanGrow(b) || UpgradeNeeds(b) != UpgradeNeed.None || Rng.NextDouble() > 0.03 * GrowthPace) continue;
            var extra = b.LoadPerLevel;
            _powerSpare -= extra;
            _waterSpare -= extra;
            _sewerSpare -= extra;
            b.Level++;
            if (b.IsMall) MallGrew(b);
            (b.Grace, b.WeakDays) = (CommerceSpecs.GraceDays, 0);
            CityVersion++;
        }
    }

    /// <summary>Puts the smallest building its zone allows on an empty cell beside a street.</summary>
    internal Building Build(Int2 cell)
    {
        var i = Grid.Index(cell);
        var b = NewBuilding(cell, BuildingKind.Zoned, Zones[i], 1);
        BuildingAt[i] = b.Id;
        if (b.Zone == ZoneType.Industrial) b.Industry = Industry[i];
        else b.Low = LowDensity[i];
        Revalue(b);
        var road = b.AccessCell = AdjacentRoad(i);
        var load = b.LoadPerLevel;
        _powerSpare -= load;
        _waterSpare -= load;
        b.Powered = b.Watered = true;
        if (road >= 0 && _sewerReach[road] && _sewerSpare >= load)
        {
            _sewerSpare -= load;
            b.Sewered = true;
        }
        return b;
    }

    /// <summary>Whether a higher level is open to this building at all: one whose land was repainted to the other density stays as it is.</summary>
    public bool CanGrow(Building b) =>
        b is { Kind: BuildingKind.Zoned, Abandoned: false, Level: < 3 } && (b.Industry != IndustryKind.None || b.Low == LowDensity[Grid.Index(b.Cell)]);

    /// <summary>What this building still lacks for its next level; none when it lacks nothing or cannot grow further.</summary>
    public UpgradeNeed UpgradeNeeds(Building b)
    {
        if (!CanGrow(b)) return UpgradeNeed.None;
        var need = UpgradeNeed.None;
        var extra = b.LoadPerLevel;
        if (b.Occupants < b.Capacity * 0.9f) need |= UpgradeNeed.Full;
        if (b.IsMall)
        {
            if (ExpectedCustomers(Grid.Index(b.Cell), b.Level + 1, b) < CommerceSpecs.CustomersNeeded(b.Level + 1)) need |= UpgradeNeed.Customers;
        }
        else if (b.IsCornerShop)
        {
            if (ResidentsServed(b) < (b.Level == 1 ? CommerceSpecs.ResidentsForLevel2 : CommerceSpecs.ResidentsForLevel3)) need |= UpgradeNeed.Homes;
        }
        else if ((b.Industry != IndustryKind.None ? IndustryDemand(b.Industry) : Demand(b.Zone)) < 0.25f) need |= UpgradeNeed.Demand;
        var land = 0.45f + 0.15f * b.Level;
        if (b.LandValue < land) need |= b.Zone == ZoneType.Residential && !_shopNear[Grid.Index(b.Cell)] && MeritOf(b) >= land ? UpgradeNeed.Shop : UpgradeNeed.LandValue;
        if (!b.Powered || _powerSpare < extra) need |= UpgradeNeed.Power;
        if (!b.Watered || _waterSpare < extra) need |= UpgradeNeed.Water;
        if (!b.Sewered || _sewerSpare < extra) need |= UpgradeNeed.Sewage;
        if (b.TrashPile) need |= UpgradeNeed.Trash;
        return need;
    }

    /// <summary>One day on the sky clock reads as a month (§21), so the city grows this many times faster than it once did each day.</summary>
    public const int GrowthPace = 3;

    private void Abandon(Building b)
    {
        if (b.IsMall) VoidDeliveries(b.Id);
        EvictOccupants(b);
        b.Abandoned = true;
        b.AbandonedDays = 0;
        CityVersion++;
    }
}
