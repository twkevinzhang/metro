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
            // land beside the highway stays empty until it has a street
            if (IsBesideHighway(Grid.FromIndex(i))) continue;
            // shops ask who would come to this very spot, not for demand in the city at large
            var mall = z == ZoneType.Commercial && !LowDensity[i];
            var corner = z == ZoneType.Commercial && LowDensity[i];
            var demand = mall || corner ? 1 : z == ZoneType.Industrial ? IndustryDemand(Industry[i]) : Demand(z);
            if (demand <= 0) continue;
            if (AdjacentRoad(i) < 0) continue;
            // a firm the grid cannot supply would stand dark, take nothing, and leave the same gap for the next one
            var load = z == ZoneType.Industrial ? IndustrySpecs.LoadPerLevel(Industry[i]) : 1;
            if (!_grid.CanServe(StreetsBeside(i), load)) continue;
            if (Rng.NextDouble() > demand * LandSpecs.BuildChance) continue;
            if (z == ZoneType.Industrial && IndustryBlockAt(i) != IndustryBlock.None) continue;
            if (mall && ExpectedCustomers(i) < CommerceSpecs.CustomersNeeded(1)) continue;
            if (corner && _cornerShops.BlockAt(i) != IndustryBlock.None) continue;
            var b = Build(Grid.FromIndex(i));
            // whoever this firm is counting on is spoken for: the next one needs people of its own
            if (b.Industry != IndustryKind.None) _hireable[(int)b.Industry] = Math.Max(0, _hireable[(int)b.Industry] - b.Capacity);
            if (mall) _malls.Grew(b.Id);
            if (corner) _cornerShops.Plan(b.Lot);
        }
    }

    /// <summary>Puts the smallest building its zone allows on an empty cell beside a street.</summary>
    internal Building Build(Int2 cell)
    {
        var i = Grid.Index(cell);
        var b = NewBuilding(cell, BuildingKind.Zoned, Zones[i], 1);
        Occupy(i, b.Id);
        if (b.Zone == ZoneType.Industrial) b.Industry = Industry[i];
        else b.Low = b.Zone == ZoneType.Commercial && LowDensity[i];
        Dress(b, Clock.Day + 1);
        OpenDoors(b);
        _grid.Connect(b.UtilityState, b.Doors, b.LoadPerLevel);
        return b;
    }

    /// <summary>Whether a higher level is open to this building at all: a shop whose land was set aside for the other kind stays as it is.</summary>
    public bool CanGrow(Building b) => UpgradeRules.CanGrow(b.Lot, b.LandState, LowDensity[Grid.Index(b.Cell)]);

    /// <summary>Whether the people of a home are so happy that it grows to the last level without crowds around it.</summary>
    public bool HappyEnough(Building b) => b.Zone == ZoneType.Residential && b.Happiness.Value >= 0 && Happiness.Grows(b.Happiness.Value, Tuning.HappyEnough);

    /// <summary>What this building still lacks for its next level; none when it lacks nothing or cannot grow further.</summary>
    public UpgradeNeed UpgradeNeeds(Building b)
    {
        if (!CanGrow(b)) return UpgradeNeed.None;
        var cell = Grid.Index(b.Cell);
        var need = UpgradeRules.Lacks(b.LandState, b.Zone, b.Occupants, b.Capacity, _shopNear[cell]);
        if (b.IsMall)
        {
            if (ExpectedCustomers(cell, b) < CommerceSpecs.CustomersNeeded(b.Level + 1)) need |= UpgradeNeed.Customers;
        }
        else if (b.IsCornerShop)
        {
            if (_cornerShops.LacksHomes(b.Lot, b.Level)) need |= UpgradeNeed.Homes;
        }
        else need |= UpgradeRules.Lacks(b.Industry != IndustryKind.None ? IndustryDemand(b.Industry) : Demand(b.Zone));
        need |= _grid.Lacks(b.UtilityState, b.LoadPerLevel);
        if (b.TrashPile) need |= UpgradeNeed.Trash;
        need |= UpgradeRules.Lacks(b.Level, _bustle.Around(cell), Tuning.BustleNeeded, HappyEnough(b));
        return need;
    }

    /// <summary>
    /// Midnight: a day on which a building had all it needs to grow, and no trouble of its own, counts towards its next level;
    /// with enough of them in a row it may go up tonight.
    /// </summary>
    /// <param name="levelBefore">Its level before tonight's books: one that has just shrunk starts over.</param>
    private void CloseGoodDay(Building b, bool bad, int levelBefore)
    {
        var good = !bad && b.Level == levelBefore && CanGrow(b) && UpgradeNeeds(b) == UpgradeNeed.None && !(b.IsMall && b.WeakDays > 0);
        GrowthClock.CloseDay(b.LandState, good);
        if (!good || !GrowthClock.Grows(b.LandState, CommuteScoreOf(b.CommuteYesterday), Rng)) return;
        _grid.Reserve(b.LoadPerLevel);
        GrowthClock.Grew(b.LandState);
        if (b.IsMall) _malls.Grew(b.Id);
        (b.Grace, b.WeakDays) = (CommerceSpecs.GraceDays, 0);
        CityVersion++;
    }

    private void Abandon(Building b)
    {
        if (b.IsMall) VoidDeliveries(b.Id);
        EvictOccupants(b);
        _parks.Close(b.Id);
        DerelictClock.Abandon(b.LandState);
        b.LastDay.Clear();
        CityVersion++;
    }
}
