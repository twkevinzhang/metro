namespace OpenCity.Sim;

/// <summary>How many customers a place can count on.</summary>
public sealed partial class Malls
{
    /// <summary>Blocks people live in, with how many. Counted every city step.</summary>
    private readonly List<(int Block, int People)> _homeBlocks = [];
    /// <summary>Estimates already worked out since the last count, by block; NaN where not.</summary>
    private readonly float[] _estimates = new float[map.Blocks];

    /// <summary>Takes in who lives where.</summary>
    public void CountFootfall(ReadOnlySpan<int> peopleByBlock)
    {
        _homeBlocks.Clear();
        for (var i = 0; i < peopleByBlock.Length; i++)
            if (peopleByBlock[i] > 0) _homeBlocks.Add((i, peopleByBlock[i]));
        Array.Fill(_estimates, float.NaN);
    }

    /// <summary>A mall opened or has just gone up a level: its shelves are full.</summary>
    public void Grew(int mall) => states[mall]!.Stock = ShopSpecs.StockCap(buildings.Level(mall));

    /// <summary>Customers a day who would come to a mall here if it had room for all of them, whatever malls there are besides. 0 where nobody can get to or nothing is known yet.</summary>
    /// <param name="door">The road cell it would open onto, -1 for none.</param>
    /// <param name="taxPressure">What the tax on shops takes off, as a share.</param>
    public float Expected(int door, float taxPressure)
    {
        if (door < 0) return 0;
        ref var known = ref _estimates[map.BlockOf(door)];
        if (float.IsNaN(known)) known = Estimate(map.BlockOf(door));
        return known * Math.Max(0, 1 - taxPressure);
    }

    /// <summary>The largest mall there are customers for, 0 = not even the smallest. Goes by the same as <see cref="Expected"/>.</summary>
    public int LevelFor(int door, float taxPressure)
    {
        for (var level = 3; level > 0; level--)
            if (Expected(door, taxPressure) >= ShopSpecs.CustomersNeeded(level)) return level;
        return 0;
    }

    private float Estimate(int block)
    {
        float sum = 0;
        foreach (var (home, people) in _homeBlocks)
            for (var k = 0; k < 2; k++)
                sum += people * ShopSpecs.ShopperShare * (k == 1 ? carFreePercent : 100 - carFreePercent) / 100 * ShopSpecs.Nearness(map.Minutes(home, block, k == 1));
        return sum;
    }
}
