namespace OpenCity.Sim;

/// <summary>The city's streets on the ground, cut up at the junctions.</summary>
public static class Stretches
{
    /// <summary>The cells of each stretch from one end to the other, without the junctions; none of the highway.</summary>
    public static List<int[]> Of(RoadNetwork roads)
    {
        var all = new List<int[]>();
        var seen = new bool[Grid.CellCount];
        for (var c = 0; c < Grid.CellCount; c++)
        {
            if (seen[c] || !Counts(c)) continue;
            // one way as far as it goes, then the other
            var cells = new LinkedList<int>([c]);
            seen[c] = true;
            while (Next(cells.Last!.Value) is >= 0 and var on) cells.AddLast(on);
            while (Next(cells.First!.Value) is >= 0 and var on) cells.AddFirst(on);
            all.Add(cells.First!.Value <= cells.Last!.Value ? [.. cells] : [.. cells.Reverse()]);
        }
        return all;

        bool Counts(int cell) => roads.Lanes[cell] > 0 && !roads.Highway[cell] && !roads.IsIntersection(cell);

        int Next(int cell)
        {
            for (var d = 0; d < 4; d++)
            {
                if (roads.Neighbor(cell, d) is not (>= 0 and < Grid.CellCount and var on) || seen[on] || !Counts(on)) continue;
                seen[on] = true;
                return on;
            }
            return -1;
        }
    }

    /// <summary>The roads one can drive to from any of these cells, or with <paramref name="back"/> those one can drive to them from.</summary>
    /// <param name="shut">Nobody drives on to these from outside them.</param>
    public static bool[] Reached(RoadNetwork roads, IReadOnlyList<int> from, bool[] shut, bool back)
    {
        var reached = new bool[RoadNetwork.NodeCount];
        var driven = new bool[RoadNetwork.LinkCount];
        var open = new Stack<int>();
        foreach (var c in from)
        {
            if (roads.Lanes[c] == 0) continue;
            reached[c] = true;
            for (var d = 0; d < 4; d++) Drive(Beside(c, d), -1);
        }
        while (open.TryPop(out var link))
        {
            var at = back ? RoadNetwork.LinkFrom(link) : roads.LinkTo(link);
            reached[at] = true;
            for (var d = 0; d < 4; d++) Drive(Beside(at, d), link);
        }
        return reached;

        // the link that leads away from a cell in a direction, or in from there
        int Beside(int cell, int d) => !back ? RoadNetwork.LinkId(cell, d) : roads.Neighbor(cell, d) is >= 0 and var n ? RoadNetwork.LinkId(n, (d + 2) & 3) : -1;

        void Drive(int link, int after)
        {
            if (link < 0 || driven[link] || !roads.LinkExists(link)) return;
            if (shut[roads.LinkTo(link)] && !shut[RoadNetwork.LinkFrom(link)]) return;
            if (after >= 0 && !(back ? roads.GoesOn(link, after) : roads.GoesOn(after, link))) return;
            driven[link] = true;
            open.Push(link);
        }
    }
}
