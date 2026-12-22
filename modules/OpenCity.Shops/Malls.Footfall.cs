namespace OpenCity.Sim;

/// <summary>How many customers a place can count on.</summary>
public sealed partial class Malls
{
    /// <summary>Blocks people live in, with how many; and by block the pull of all malls on people with a car, then without. Counted every city step.</summary>
    private readonly List<(int Block, int People)> _homeBlocks = [];
    private readonly float[] _mallPull = new float[map.Blocks * 2];
    /// <summary>By block and car like <see cref="_mallPull"/>: people who stayed at home because every mall in reach was full.</summary>
    private int[] _turnedToday = new int[map.Blocks * 2], _turnedYesterday = new int[map.Blocks * 2];
    /// <summary>Estimates already worked out since the last count, by level and block; NaN where not.</summary>
    private readonly float[] _estimates = new float[map.Blocks * 3];

    /// <summary>A new day for those who find every mall full; whoever did so far counts as of yesterday.</summary>
    public void StartDay()
    {
        (_turnedToday, _turnedYesterday) = (_turnedYesterday, _turnedToday);
        Array.Clear(_turnedToday);
    }

    /// <summary>People turned away today so far from the homes of a block, because every mall in reach was full.</summary>
    internal int TurnedAway(int homeBlock, bool carFree) => _turnedToday[carFree ? homeBlock + map.Blocks : homeBlock];

    /// <summary>Takes in who lives where, and works out afresh what the malls that stand draw.</summary>
    public void CountFootfall(ReadOnlySpan<int> peopleByBlock)
    {
        _homeBlocks.Clear();
        for (var i = 0; i < peopleByBlock.Length; i++)
            if (peopleByBlock[i] > 0) _homeBlocks.Add((i, peopleByBlock[i]));
        Array.Clear(_mallPull);
        Array.Fill(_estimates, float.NaN);
        foreach (var id in _standing) Resized(id, 0);
    }

    /// <summary>A mall opened (from level 0), grew or shrank: it counts at once, so that the next one in line sees what is left.</summary>
    private void Resized(int mall, int fromLevel)
    {
        if (buildings.Lot(mall) is not { AccessCell: >= 0 and var door }) return;
        var block = map.BlockOf(door);
        var capacity = buildings.Capacity(mall);
        var before = fromLevel == 0 ? 0 : ShopSpecs.Capacity(fromLevel);
        foreach (var (home, _) in _homeBlocks)
            for (var k = 0; k < 2; k++)
            {
                var minutes = map.Minutes(home, block, k == 1);
                _mallPull[home + k * map.Blocks] += ShopSpecs.Pull(capacity, minutes) - ShopSpecs.Pull(before, minutes);
            }
        Array.Fill(_estimates, float.NaN);
    }

    /// <summary>A mall opened or has just gone up a level. Those turned away elsewhere whom it now has room for are no longer waiting for the next one.</summary>
    public void Grew(int mall)
    {
        var level = buildings.Level(mall);
        states[mall]!.Stock = ShopSpecs.StockCap(level);
        Resized(mall, level - 1);
        if (buildings.Lot(mall) is not { AccessCell: >= 0 and var door }) return;
        var block = map.BlockOf(door);
        var capacity = buildings.Capacity(mall);
        var room = ShopSpecs.CustomersNeeded(level) - (level > 1 ? ShopSpecs.CustomersNeeded(level - 1) : 0);
        foreach (var (home, _) in _homeBlocks)
            for (var k = 0; k < 2 && room > 0; k++)
            {
                ref var waiting = ref _turnedYesterday[home + k * map.Blocks];
                if (waiting == 0 || ShopSpecs.Pull(capacity, map.Minutes(home, block, k == 1)) <= 0) continue;
                var taken = Math.Min(waiting, room);
                waiting -= taken;
                room -= taken;
            }
    }

    /// <summary>Customers a day that a mall of this level could count on, with all the malls there are. 0 where nobody can get to or nothing is known yet.</summary>
    /// <param name="door">The road cell it would open onto, -1 for none.</param>
    /// <param name="instead">A mall that this one would take the place of, as when it grows; -1 for none.</param>
    /// <param name="taxPressure">What the tax on shops takes off, as a share.</param>
    public float Expected(int door, int level, int instead, float taxPressure)
    {
        if (door < 0) return 0;
        var block = map.BlockOf(door);
        float customers;
        if (instead >= 0) customers = Estimate(block, level, instead);
        else
        {
            ref var known = ref _estimates[(level - 1) * map.Blocks + block];
            if (float.IsNaN(known)) known = Estimate(block, level, -1);
            customers = known;
        }
        return customers * Math.Max(0, 1 - taxPressure);
    }

    /// <summary>The largest mall there are customers for, 0 = not even the smallest. Goes by the same as <see cref="Expected"/>.</summary>
    public int LevelFor(int door, int instead, float taxPressure)
    {
        for (var level = 3; level > 0; level--)
            if (Expected(door, level, instead, taxPressure) >= ShopSpecs.CustomersNeeded(level)) return level;
        return 0;
    }

    private float Estimate(int block, int level, int instead)
    {
        var capacity = ShopSpecs.Capacity(level);
        int old = -1, oldCapacity = 0;
        if (instead >= 0 && buildings.Lot(instead) is { AccessCell: >= 0 and var door }) (old, oldCapacity) = (map.BlockOf(door), buildings.Capacity(instead));
        float sum = 0;
        foreach (var (home, people) in _homeBlocks)
            for (var k = 0; k < 2; k++)
            {
                var mine = ShopSpecs.Pull(capacity, map.Minutes(home, block, k == 1));
                if (mine <= 0) continue;
                var shoppers = people * ShopSpecs.ShopperShare * (k == 1 ? carFreePercent : 100 - carFreePercent) / 100;
                // those who found every mall full yesterday would come to a new one whatever the others offer
                var turned = Math.Min(shoppers, _turnedYesterday[home + k * map.Blocks]);
                var rivals = _mallPull[home + k * map.Blocks] - (old < 0 ? 0 : ShopSpecs.Pull(oldCapacity, map.Minutes(home, old, k == 1)));
                sum += (shoppers - turned) * mine / (mine + Math.Max(0, rivals)) + turned;
            }
        return sum;
    }
}
