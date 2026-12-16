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
            var transit = FindTransit(from, to);
            row[home] = Minutes(Choose(transit, from, to, false, drive, CommerceSpecs.ShopParkingSeconds));
            row[home + BlockCount] = Minutes(Choose(transit, from, to, true, drive, CommerceSpecs.ShopParkingSeconds));
        }

        static float Minutes(TripChoice t) => t.Seconds * (float)SimClock.CalendarPerPhysics / 60;
    }
}
