namespace OpenCity.Sim;

/// <summary>
/// Travel times between the blocks of the city for people going shopping. Each block is stood for by the street cell nearest its middle.
/// Every shop, estimate and map reads this one table, so they all agree; it is only ever filled in by the simulation itself.
/// </summary>
public sealed partial class SimWorld
{
    private const int BlocksPerSide = (Grid.Size + CommerceSpecs.BlockCells - 1) / CommerceSpecs.BlockCells, BlockCount = BlocksPerSide * BlocksPerSide;
    /// <summary>Rows brought up to date per city step after roads or lines changed: all at once would be a hitch in a large city.</summary>
    private const int StaleRowsPerStep = 8;

    /// <summary>The street cell that stands for each block, or -1.</summary>
    private readonly int[] _blockDoor = NewDoors();
    private readonly List<int> _roadBlocks = [];
    /// <summary>By block of the shop: minutes from each block for people with a car, then for people without.</summary>
    private readonly float[]?[] _shopMinutes = new float[BlockCount][];
    private readonly bool[] _staleRow = new bool[BlockCount];
    private (int roads, int metro, int bus) _timesFor = (-1, 0, 0);

    private static int[] NewDoors()
    {
        var doors = new int[BlockCount];
        Array.Fill(doors, -1);
        return doors;
    }

    internal static int BlockOf(int cell) => cell / Grid.Size / CommerceSpecs.BlockCells * BlocksPerSide + cell % Grid.Size / CommerceSpecs.BlockCells;

    /// <summary>Door to door in game minutes, or +inf when it cannot be reached or is not known yet.</summary>
    internal float ShopMinutes(int homeBlock, int roadBlock, bool carFree) =>
        _shopMinutes[roadBlock] is { } row ? row[carFree ? homeBlock + BlockCount : homeBlock] : float.PositiveInfinity;

    /// <summary>Notices new streets and lines, and fills in what is missing or out of date.</summary>
    private void KeepShopTimes()
    {
        var now = (Roads.Version, Metro.StopsVersion, Buses.StopsVersion);
        if (_timesFor != now)
        {
            if (_timesFor.roads != Roads.Version) FindBlockDoors();
            _timesFor = now;
            foreach (var b in _roadBlocks) _staleRow[b] = true;
        }
        var budget = StaleRowsPerStep;
        foreach (var b in _roadBlocks)
        {
            if (_shopMinutes[b] is not null && (!_staleRow[b] || budget-- <= 0)) continue;
            FillShopTimes(b);
        }
    }

    /// <summary>While the shops are open every block is measured once, spread evenly over the hours, so the times are those of a shopping day.</summary>
    private void ShopTimesMinute(int minute)
    {
        const int span = CommerceSpecs.ShopToMinute - CommerceSpecs.ShopFromMinute;
        var k = minute - CommerceSpecs.ShopFromMinute;
        if (k is < 0 or >= span) return;
        for (var i = k * _roadBlocks.Count / span; i < (k + 1) * _roadBlocks.Count / span; i++) FillShopTimes(_roadBlocks[i]);
    }

    private void FindBlockDoors()
    {
        _roadBlocks.Clear();
        for (var b = 0; b < BlockCount; b++)
        {
            int x0 = b % BlocksPerSide * CommerceSpecs.BlockCells, y0 = b / BlocksPerSide * CommerceSpecs.BlockCells;
            var mid = new Int2(x0 + CommerceSpecs.BlockCells / 2, y0 + CommerceSpecs.BlockCells / 2);
            var door = -1;
            for (var y = y0; y < Math.Min(Grid.Size, y0 + CommerceSpecs.BlockCells); y++)
            for (var x = x0; x < Math.Min(Grid.Size, x0 + CommerceSpecs.BlockCells); x++)
            {
                var c = Grid.Index(x, y);
                if (Roads.Lanes[c] == 0 || Roads.Highway[c]) continue;
                if (door < 0 || Grid.FromIndex(c).ManhattanTo(mid) < Grid.FromIndex(door).ManhattanTo(mid)) door = c;
            }
            if (door != _blockDoor[b]) _shopMinutes[b] = null;
            _blockDoor[b] = door;
            if (door >= 0) _roadBlocks.Add(b);
        }
    }

    private void FillShopTimes(int shopBlock)
    {
        _staleRow[shopBlock] = false;
        if (_shopMinutes[shopBlock] is not { } row) _shopMinutes[shopBlock] = row = new float[BlockCount * 2];
        Array.Fill(row, float.PositiveInfinity);
        var to = _blockDoor[shopBlock];
        foreach (var home in _roadBlocks)
        {
            var from = _blockDoor[home];
            var drive = Traffic.Paths.TravelSeconds(from, to);
            var transit = Transit.Quote(from, to);
            row[home] = Minutes(Choose(transit, from, to, false, drive, CommerceSpecs.ShopParkingSeconds));
            row[home + BlockCount] = Minutes(Choose(transit, from, to, true, drive, CommerceSpecs.ShopParkingSeconds));
        }

        static float Minutes(TripChoice t) => t.Seconds * (float)SimClock.CalendarPerPhysics / 60;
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
        if (road < 0 || _shopMinutes[BlockOf(road)] is null) return -1;
        for (var level = 3; level > 0; level--)
            if (ExpectedCustomers(cell, level, here) >= CommerceSpecs.CustomersNeeded(level)) return level;
        return 0;
    }
}
