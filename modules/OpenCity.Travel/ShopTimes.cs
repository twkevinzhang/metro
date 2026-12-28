namespace OpenCity.Sim;

/// <summary>
/// Travel times between the blocks of the city for people going shopping. Each block is stood for by the street cell nearest its middle.
/// Every shop, estimate and map reads this one table, so they all agree; it is only ever filled in by the simulation itself.
/// It says which rows are due, and whoever asked has to get the quotes and <see cref="Fill"/> them in.
/// </summary>
public sealed class ShopTimes
{
    /// <summary>Side of the square blocks that the times are kept for.</summary>
    public const int BlockCells = 5;
    public const int BlocksPerSide = (Grid.Size + BlockCells - 1) / BlockCells, BlockCount = BlocksPerSide * BlocksPerSide;
    /// <summary>Rows brought up to date per city step after roads or lines changed: all at once would be a hitch in a large city.</summary>
    private const int StaleRowsPerStep = 8;

    private readonly RoadNetwork _roads;
    /// <summary>The street cell that stands for each block, or -1.</summary>
    private readonly int[] _blockDoor = new int[BlockCount];
    private readonly List<int> _roadBlocks = [];
    /// <summary>By block of the shop: minutes from each block for people with a car, then for people without.</summary>
    private readonly float[]?[] _shopMinutes = new float[BlockCount][];
    private readonly bool[] _staleRow = new bool[BlockCount];
    private (int roads, int metro, int bus) _timesFor = (-1, 0, 0);
    private readonly List<int> _due = [];

    public ShopTimes(RoadNetwork roads)
    {
        _roads = roads;
        Array.Fill(_blockDoor, -1);
    }

    public static int BlockOf(int cell) => cell / Grid.Size / BlockCells * BlocksPerSide + cell % Grid.Size / BlockCells;

    /// <summary>Blocks with a street in them.</summary>
    public IReadOnlyList<int> RoadBlocks => _roadBlocks;

    /// <summary>The street cell that stands for a block, or -1.</summary>
    public int DoorOf(int block) => _blockDoor[block];

    /// <summary>Whether the times to the shops of this block have been worked out.</summary>
    public bool Known(int shopBlock) => _shopMinutes[shopBlock] is not null;

    /// <summary>Door to door in game minutes, or +inf when it cannot be reached or is not known yet.</summary>
    public float Minutes(int homeBlock, int shopBlock, bool carFree) =>
        _shopMinutes[shopBlock] is { } row ? row[carFree ? homeBlock + BlockCount : homeBlock] : float.PositiveInfinity;

    /// <summary>Notices new streets and lines. Returns the rows to fill in now, because they are missing or out of date; the list is good until the next call.</summary>
    /// <param name="metroVersion">Changes whenever the stops of the metro do; <paramref name="busVersion"/> likewise.</param>
    public IReadOnlyList<int> DueNow(int metroVersion, int busVersion)
    {
        var now = (_roads.Version, metroVersion, busVersion);
        if (_timesFor != now)
        {
            if (_timesFor.roads != _roads.Version) FindBlockDoors();
            _timesFor = now;
            foreach (var b in _roadBlocks) _staleRow[b] = true;
        }
        var budget = StaleRowsPerStep;
        _due.Clear();
        foreach (var b in _roadBlocks)
        {
            if (_shopMinutes[b] is not null && (!_staleRow[b] || budget-- <= 0)) continue;
            _due.Add(b);
        }
        return _due;
    }

    /// <summary>While the shops are open every block is measured once, spread evenly over the hours, so the times are those of a shopping day. Returns the rows to fill in this minute; the list is good until the next call.</summary>
    public IReadOnlyList<int> DueAt(int minute)
    {
        const int span = Shared.ShopToMinute - Shared.ShopFromMinute;
        var k = minute - Shared.ShopFromMinute;
        _due.Clear();
        if (k is < 0 or >= span) return _due;
        for (var i = k * _roadBlocks.Count / span; i < (k + 1) * _roadBlocks.Count / span; i++) _due.Add(_roadBlocks[i]);
        return _due;
    }

    private void FindBlockDoors()
    {
        _roadBlocks.Clear();
        for (var b = 0; b < BlockCount; b++)
        {
            int x0 = b % BlocksPerSide * BlockCells, y0 = b / BlocksPerSide * BlockCells;
            var mid = new Int2(x0 + BlockCells / 2, y0 + BlockCells / 2);
            var door = -1;
            for (var y = y0; y < Math.Min(Grid.Size, y0 + BlockCells); y++)
            for (var x = x0; x < Math.Min(Grid.Size, x0 + BlockCells); x++)
            {
                var c = Grid.Index(x, y);
                if (_roads.Lanes[c] == 0 || _roads.Highway[c]) continue;
                if (door < 0 || Grid.FromIndex(c).ManhattanTo(mid) < Grid.FromIndex(door).ManhattanTo(mid)) door = c;
            }
            if (door != _blockDoor[b]) _shopMinutes[b] = null;
            _blockDoor[b] = door;
            if (door >= 0) _roadBlocks.Add(b);
        }
    }

    /// <summary>Works out the times to the shops of one block.</summary>
    /// <param name="fromEach">What the trip there takes from the door of each of the <see cref="RoadBlocks"/>, in their order.</param>
    public void Fill(int shopBlock, ReadOnlySpan<TripQuote> fromEach, TripPrices prices = default)
    {
        _staleRow[shopBlock] = false;
        if (_shopMinutes[shopBlock] is not { } row) _shopMinutes[shopBlock] = row = new float[BlockCount * 2];
        Array.Fill(row, float.PositiveInfinity);
        var to = _blockDoor[shopBlock];
        for (var i = 0; i < _roadBlocks.Count; i++)
        {
            var home = _roadBlocks[i];
            var from = _blockDoor[home];
            row[home] = InMinutes(TripChooser.Choose(fromEach[i].Ride, from, to, false, fromEach[i].Drive, TripChooser.ShopParkingSeconds, prices: prices));
            row[home + BlockCount] = InMinutes(TripChooser.Choose(fromEach[i].Ride, from, to, true, fromEach[i].Drive, TripChooser.ShopParkingSeconds, prices: prices));
        }

        static float InMinutes(TripChoice t) => t.Seconds * (float)SimClock.CalendarPerPhysics / 60;
    }
}
