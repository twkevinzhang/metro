namespace OpenCity.Sim;

/// <summary>How long people take to the shops, as kept by <see cref="ShopTimes"/>, and how many customers a place can count on.</summary>
public sealed partial class SimWorld
{
    private const int BlockCount = ShopTimes.BlockCount;

    private readonly ShopTimes _shopTimes;
    private TripQuote[] _fromEach = [];

    internal static int BlockOf(int cell) => ShopTimes.BlockOf(cell);

    /// <inheritdoc cref="ShopTimes.Minutes"/>
    internal float ShopMinutes(int homeBlock, int roadBlock, bool carFree) => _shopTimes.Minutes(homeBlock, roadBlock, carFree);

    private void KeepShopTimes()
    {
        foreach (var block in _shopTimes.DueNow(Metro.StopsVersion, Buses.StopsVersion)) FillShopTimes(block);
    }

    private void ShopTimesMinute(int minute)
    {
        foreach (var block in _shopTimes.DueAt(minute)) FillShopTimes(block);
    }

    /// <summary>Asks what the trip to this block takes from every other, in the order of the blocks: asking settles the drives until the next refresh.</summary>
    private void FillShopTimes(int shopBlock)
    {
        var homes = _shopTimes.RoadBlocks;
        if (_fromEach.Length < homes.Count) _fromEach = new TripQuote[homes.Count];
        var to = _shopTimes.DoorOf(shopBlock);
        for (var i = 0; i < homes.Count; i++)
        {
            var from = _shopTimes.DoorOf(homes[i]);
            _fromEach[i] = new(Drive: Traffic.Paths.TravelSeconds(from, to), Ride: RideBetween(from, to));
        }
        _shopTimes.Fill(shopBlock, _fromEach.AsSpan(0, homes.Count));
    }

    /// <summary>The blocks of <see cref="ShopTimes"/> as the malls see them: the times are looked up in the table itself, so they are always those it holds now.</summary>
    private static ShopMap MapOf(ShopTimes times) => new(BlockCount, [.. Enumerable.Range(0, Grid.CellCount).Select(BlockOf)], new ShopTimesList(times));

    // ---- how many customers a place can count on ----

    /// <summary>Counts afresh who lives where and what the malls draw.</summary>
    internal void CountFootfall()
    {
        Span<int> people = stackalloc int[BlockCount];
        people.Clear();
        foreach (var b in Buildings)
            if (b is { Zone: ZoneType.Residential, Abandoned: false, Occupants: > 0, AccessCell: >= 0 }) people[BlockOf(b.AccessCell)] += b.Occupants;
        _malls.CountFootfall(people);
    }

    /// <summary>Customers a day that a mall of this level on this cell could count on, with all the malls there are. 0 where nobody can get to or nothing is known yet.</summary>
    /// <param name="instead">A mall that this one would take the place of, as when it grows.</param>
    public float ExpectedCustomers(int cell, int level, Building? instead = null)
    {
        var road = instead is { AccessCell: >= 0 } && Grid.Index(instead.Cell) == cell ? instead.AccessCell : AdjacentRoad(cell);
        return _malls.Expected(road, level, instead?.Id ?? -1, TaxRules.Pressure(Budget.TaxC));
    }

    /// <summary>The largest mall this cell has customers for, 0 = not even the smallest; -1 = no street beside it, or its travel times are not known yet.</summary>
    public int MallLevelAt(int cell)
    {
        var here = BuildingAt[cell] >= 0 && Buildings[BuildingAt[cell]] is { IsMall: true, Abandoned: false } b ? b : null;
        var road = here?.AccessCell ?? AdjacentRoad(cell);
        return road < 0 || !_shopTimes.Known(BlockOf(road)) ? -1 : _malls.LevelFor(road, here?.Id ?? -1, TaxRules.Pressure(Budget.TaxC));
    }
}
