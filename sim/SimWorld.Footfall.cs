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

    // ---- how many customers a place can count on ----

    /// <summary>Blocks people live in, with how many; and by block the pull of all malls on people with a car, then without. Counted every city step.</summary>
    private readonly List<(int block, int people)> _homeBlocks = [];
    private readonly float[] _mallPull = new float[BlockCount * 2];
    /// <summary>By block and car like <see cref="_mallPull"/>: people who stayed at home because every mall in reach was full.</summary>
    private int[] _turnedToday = new int[BlockCount * 2], _turnedYesterday = new int[BlockCount * 2];
    /// <summary>Estimates already worked out since the last count, by level and block; NaN where not.</summary>
    private readonly float[] _estimates = new float[BlockCount * 3];

    /// <summary>Counts afresh who lives where and what the malls draw.</summary>
    internal void CountFootfall()
    {
        Span<int> people = stackalloc int[BlockCount];
        people.Clear();
        foreach (var b in Buildings)
            if (b is { Zone: ZoneType.Residential, Abandoned: false, Occupants: > 0, AccessCell: >= 0 }) people[BlockOf(b.AccessCell)] += b.Occupants;
        _homeBlocks.Clear();
        for (var i = 0; i < people.Length; i++)
            if (people[i] > 0) _homeBlocks.Add((i, people[i]));
        Array.Clear(_mallPull);
        Array.Fill(_estimates, float.NaN);
        foreach (var id in _malls) MallResized(Buildings[id]!, 0);
    }

    /// <summary>A mall opened (from level 0), grew or shrank: it counts at once, so that the next one in line sees what is left.</summary>
    private void MallResized(Building mall, int fromLevel)
    {
        if (mall.AccessCell < 0) return;
        var block = BlockOf(mall.AccessCell);
        var before = fromLevel == 0 ? 0 : Specs.Capacity(ZoneType.Commercial, fromLevel);
        foreach (var (home, _) in _homeBlocks)
            for (var k = 0; k < 2; k++)
            {
                var minutes = ShopMinutes(home, block, k == 1);
                _mallPull[home + k * BlockCount] += CommerceSpecs.Pull(mall.Capacity, minutes) - CommerceSpecs.Pull(before, minutes);
            }
        Array.Fill(_estimates, float.NaN);
    }

    /// <summary>A mall opened or went up a level. Those turned away elsewhere whom it now has room for are no longer waiting for the next one.</summary>
    private void MallGrew(Building mall)
    {
        mall.Stock = CommerceSpecs.StockCap(mall.Level);
        MallResized(mall, mall.Level - 1);
        if (mall.AccessCell < 0) return;
        var block = BlockOf(mall.AccessCell);
        var room = CommerceSpecs.CustomersNeeded(mall.Level) - (mall.Level > 1 ? CommerceSpecs.CustomersNeeded(mall.Level - 1) : 0);
        foreach (var (home, _) in _homeBlocks)
            for (var k = 0; k < 2 && room > 0; k++)
            {
                ref var waiting = ref _turnedYesterday[home + k * BlockCount];
                if (waiting == 0 || CommerceSpecs.Pull(mall.Capacity, ShopMinutes(home, block, k == 1)) <= 0) continue;
                var taken = Math.Min(waiting, room);
                waiting -= taken;
                room -= taken;
            }
    }

    /// <summary>Customers a day that a mall of this level on this cell could count on, with all the malls there are. 0 where nobody can get to or nothing is known yet.</summary>
    /// <param name="instead">A mall that this one would take the place of, as when it grows.</param>
    public float ExpectedCustomers(int cell, int level, Building? instead = null)
    {
        var road = instead is { AccessCell: >= 0 } && Grid.Index(instead.Cell) == cell ? instead.AccessCell : AdjacentRoad(cell);
        if (road < 0) return 0;
        var block = BlockOf(road);
        float customers;
        if (instead is not null) customers = Estimate(block, level, instead);
        else
        {
            ref var known = ref _estimates[(level - 1) * BlockCount + block];
            if (float.IsNaN(known)) known = Estimate(block, level, null);
            customers = known;
        }
        return customers * Math.Max(0, 1 - TaxRules.Pressure(Budget.TaxC));
    }

    private float Estimate(int block, int level, Building? instead)
    {
        var capacity = Specs.Capacity(ZoneType.Commercial, level);
        var old = instead is { AccessCell: >= 0 } ? BlockOf(instead.AccessCell) : -1;
        float sum = 0;
        foreach (var (home, people) in _homeBlocks)
            for (var k = 0; k < 2; k++)
            {
                var mine = CommerceSpecs.Pull(capacity, ShopMinutes(home, block, k == 1));
                if (mine <= 0) continue;
                var shoppers = people * CommerceSpecs.ShopperShare * (k == 1 ? Residents.CarFreePercent : 100 - Residents.CarFreePercent) / 100;
                // those who found every mall full yesterday would come to a new one whatever the others offer
                var turned = Math.Min(shoppers, _turnedYesterday[home + k * BlockCount]);
                var rivals = _mallPull[home + k * BlockCount] - (old < 0 ? 0 : CommerceSpecs.Pull(instead!.Capacity, ShopMinutes(home, old, k == 1)));
                sum += (shoppers - turned) * mine / (mine + Math.Max(0, rivals)) + turned;
            }
        return sum;
    }

    /// <summary>The largest mall this cell has customers for, 0 = not even the smallest; -1 = no street beside it, or its travel times are not known yet.</summary>
    public int MallLevelAt(int cell)
    {
        var here = BuildingAt[cell] >= 0 && Buildings[BuildingAt[cell]] is { IsMall: true, Abandoned: false } b ? b : null;
        var road = here?.AccessCell ?? AdjacentRoad(cell);
        if (road < 0 || !_shopTimes.Known(BlockOf(road))) return -1;
        for (var level = 3; level > 0; level--)
            if (ExpectedCustomers(cell, level, here) >= CommerceSpecs.CustomersNeeded(level)) return level;
        return 0;
    }
}
