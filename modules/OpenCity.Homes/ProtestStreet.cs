namespace OpenCity.Sim;

/// <summary>Which street the people take to.</summary>
public static class ProtestStreet
{
    /// <summary>
    /// The stretch of street whose buildings paid the most tax yesterday, of those that cut nobody else off from the world outside;
    /// if they all do, the one that cuts off the fewest. When nobody paid any, as in a blackout, the one with the most buildings.
    /// </summary>
    /// <param name="gates">The road cells that lead out of town.</param>
    /// <param name="water">Per cell: a road there is a bridge.</param>
    /// <param name="buildings">The doors of each building, the main one first, and the tax it paid; only those with a door.</param>
    public static int[]? Pick(RoadNetwork roads, IReadOnlyList<int> gates, bool[] water, IReadOnlyList<(Doorway[] Doors, long Tax)> buildings)
    {
        var tax = new long[Grid.CellCount];
        foreach (var (doors, paid) in buildings)
            if (doors[0].Cell < Grid.CellCount) tax[doors[0].Cell] += paid;
        if (!Array.Exists(tax, t => t > 0))
            foreach (var (doors, _) in buildings)
                if (doors[0].Cell < Grid.CellCount) tax[doors[0].Cell]++;
        var none = new bool[RoadNetwork.NodeCount];
        var linked = Linked(none);
        int[]? best = null;
        var fewest = int.MaxValue;
        foreach (var (cells, _) in Stretches.Of(roads).Where(s => !s.Any(Unfit)).Select(s => (Cells: s, Tax: s.Sum(c => tax[c]))).Where(s => s.Tax > 0)
                     .OrderByDescending(s => s.Tax).ThenBy(s => s.Cells.Min()))
        {
            var shut = new bool[RoadNetwork.NodeCount];
            foreach (var c in cells) shut[c] = true;
            var still = Linked(shut);
            var lost = buildings.Count(b => Array.Exists(b.Doors, d => !shut[d.Cell]) && Array.Exists(b.Doors, d => linked(d.Cell)) && !Array.Exists(b.Doors, d => still(d.Cell)));
            if (lost >= fewest) continue;
            (best, fewest) = (cells, lost);
            if (lost == 0) break;
        }
        return best;

        bool Unfit(int cell) => water[cell] || roads.IsBeside(cell) || roads.IsRamp(cell) || roads.Interchanges.Any(i => i.Covers(Grid.FromIndex(cell)));

        // whether one gets there from outside, and out again
        Func<int, bool> Linked(bool[] shut)
        {
            bool[] inward = Stretches.Reached(roads, gates, shut, back: false), outward = Stretches.Reached(roads, gates, shut, back: true);
            return cell => inward[cell] && outward[cell];
        }
    }
}
