namespace OpenCity.Sim;

/// <summary>How many customers a place can count on.</summary>
public sealed partial class Malls
{
    /// <summary>People of one block with or without a car, and how near all the malls that stand are to them, added up.</summary>
    private readonly record struct Shoppers(int Block, bool CarFree, float People, float Near);

    private readonly List<Shoppers> _shoppers = [];
    /// <summary>Estimates already worked out since the last count, by block, for a mall that stands and then for one more; NaN where not.</summary>
    private readonly float[] _estimates = new float[map.Blocks * 2];

    /// <summary>Takes in who lives where, and the malls that stand now.</summary>
    public void CountFootfall(ReadOnlySpan<int> peopleByBlock)
    {
        _shoppers.Clear();
        for (var i = 0; i < peopleByBlock.Length; i++)
        {
            if (peopleByBlock[i] <= 0) continue;
            foreach (var carFree in (ReadOnlySpan<bool>)[false, true])
            {
                float near = 0;
                foreach (var mall in _standing) near += NearnessTo(i, mall, carFree);
                _shoppers.Add(new(i, carFree, peopleByBlock[i] * (carFree ? carFreePercent : 100 - carFreePercent) / 100f, near));
            }
        }
        Array.Fill(_estimates, float.NaN);
    }

    /// <summary>A mall opened or has just gone up a level: its shelves are full.</summary>
    public void Grew(int mall) => states[mall]!.Stock = ShopSpecs.StockCap(buildings.Level(mall));

    /// <summary>Customers a day who would come to a mall here if it had room for all of them, next to the malls there are. 0 where nobody can get to or nothing is known yet.</summary>
    /// <param name="door">The road cell it opens onto, -1 for none.</param>
    /// <param name="stands">Whether it is one of those that stand, not one more.</param>
    /// <param name="taxPressure">What the tax on shops takes off, as a share.</param>
    public float Expected(int door, bool stands, float taxPressure)
    {
        if (door < 0) return 0;
        var block = map.BlockOf(door);
        ref var known = ref _estimates[stands ? block : block + map.Blocks];
        if (float.IsNaN(known)) known = Estimate(block, stands);
        return known * Math.Max(0, 1 - taxPressure);
    }

    /// <summary>The largest mall there are customers for, 0 = not even the smallest. Goes by the same as <see cref="Expected"/>.</summary>
    public int LevelFor(int door, bool stands, float taxPressure)
    {
        for (var level = 3; level > 0; level--)
            if (Expected(door, stands, taxPressure) >= ShopSpecs.CustomersNeeded(level)) return level;
        return 0;
    }

    private float Estimate(int block, bool stands)
    {
        double sum = 0;
        foreach (var s in _shoppers)
        {
            var near = ShopSpecs.Nearness(map.Minutes(s.Block, block, s.CarFree));
            if (near <= 0) continue;
            // everybody goes once a day at most, and shares that out among the malls by how near they are
            var all = stands ? Math.Max(s.Near, near) : s.Near + near;
            var trips = Shared.WorkerShare * Math.Min(1, all * Shared.WorkerShopRate) + (1 - Shared.WorkerShare) * Math.Min(1, all * Shared.HomebodyShopRate);
            sum += s.People * trips * near / all;
        }
        return (float)sum;
    }
}
