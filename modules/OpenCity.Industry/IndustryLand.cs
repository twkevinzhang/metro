namespace OpenCity.Sim;

/// <summary>The land set aside for industry: what keeps firms off it, and how long it has stood empty.</summary>
/// <param name="kinds">By cell: the kind it is set aside for.</param>
/// <param name="buildingAt">By cell: the number of the building on it, or -1.</param>
public sealed class IndustryLand(RoadNetwork roads, IndustryKind[] kinds, int[] buildingAt)
{
    private int[]? _highwayDistance;
    /// <summary>Days each prepared cell has stood empty (not saved: a loaded city starts counting again).</summary>
    private readonly byte[] _idleDays = new byte[Grid.CellCount];

    /// <summary>Forgets how far the highway is; it is measured again when somebody asks.</summary>
    public void RoadsChanged() => _highwayDistance = null;

    /// <summary>Cells to the nearest highway cell, or <see cref="int.MaxValue"/> on a map without one.</summary>
    public int HighwayDistance(int cell)
    {
        if (_highwayDistance is null)
        {
            _highwayDistance = new int[Grid.CellCount];
            Array.Fill(_highwayDistance, int.MaxValue);
            var queue = new Queue<int>();
            for (var i = 0; i < Grid.CellCount; i++)
                if (roads.Highway[i]) { _highwayDistance[i] = 0; queue.Enqueue(i); }
            while (queue.TryDequeue(out var u))
                for (var d = 0; d < 4; d++)
                    if (Grid.Neighbor(u, d) is >= 0 and var n && _highwayDistance[n] == int.MaxValue)
                    {
                        _highwayDistance[n] = _highwayDistance[u] + 1;
                        queue.Enqueue(n);
                    }
        }
        return _highwayDistance[cell];
    }

    /// <summary>What keeps firms of the cell's kind from moving in; see <see cref="FirmRules.BlockOf"/>.</summary>
    public IndustryBlock BlockAt(int cell, float education, float landValue) =>
        FirmRules.BlockOf(kinds[cell], kinds[cell] == IndustryKind.Logistics ? HighwayDistance(cell) : 0, education, landValue);

    /// <summary>What keeps a whole kind away: the city's schooling, or else a fault shared by every empty cell set aside for it.</summary>
    /// <param name="blocks">By cell: what keeps firms off it.</param>
    public IndustryBlock KindBlock(IndustryKind k, float education, ReadOnlySpan<IndustryBlock> blocks)
    {
        if (education < FirmSpecs.EducationNeeded(k)) return IndustryBlock.Education;
        var found = IndustryBlock.None;
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (kinds[i] != k || buildingAt[i] >= 0) continue;
            found = blocks[i];
            if (found == IndustryBlock.None) return found;
        }
        return found;
    }

    /// <summary>A day is over: empty land has been idle for one more.</summary>
    public void CountIdleDay()
    {
        for (var i = 0; i < Grid.CellCount; i++)
            _idleDays[i] = IsEmpty(i) ? (byte)Math.Min(_idleDays[i] + 1, 255) : (byte)0;
    }

    private bool IsEmpty(int cell) => kinds[cell] != IndustryKind.None && buildingAt[cell] < 0;

    /// <summary>The cells of every block of prepared land that has stood empty for too long and is big enough to matter.</summary>
    /// <param name="blocks">By cell: what keeps firms off it.</param>
    public List<List<int>> IdleBlocks(IndustryBlock[] blocks)
    {
        var found = new List<List<int>>();
        var seen = new HashSet<int>();
        bool Idle(int i) => IsEmpty(i) && _idleDays[i] > FirmSpecs.IdleDays && blocks[i] == IndustryBlock.None;
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (!Idle(i) || !seen.Add(i)) continue;
            var block = new List<int> { i };
            for (var at = 0; at < block.Count; at++)
                for (var d = 0; d < 4; d++)
                    if (Grid.Neighbor(block[at], d) is >= 0 and var n && Idle(n) && seen.Add(n)) block.Add(n);
            if (block.Count >= FirmSpecs.IdleBlockCells) found.Add(block);
        }
        return found;
    }
}
