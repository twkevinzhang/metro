namespace OpenCity.Sim;

/// <summary>Prepared industrial land: which firms would come, and why they stay away.</summary>
public sealed partial class SimWorld
{
    private int[]? _highwayDistance;

    /// <summary>Cells to the nearest highway cell, or <see cref="int.MaxValue"/> on a map without one.</summary>
    public int HighwayDistance(int cell)
    {
        if (_highwayDistance is null)
        {
            _highwayDistance = new int[Grid.CellCount];
            Array.Fill(_highwayDistance, int.MaxValue);
            var queue = new Queue<int>();
            for (var i = 0; i < Grid.CellCount; i++)
                if (Roads.Highway[i]) { _highwayDistance[i] = 0; queue.Enqueue(i); }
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

    /// <summary>What land is worth with or without a building on it: the neighbourhood's average, plus parks.</summary>
    public float LandValueAt(int cell)
    {
        var c = Grid.FromIndex(cell);
        const int radius = IndustrySpecs.LandValueRadius;
        float sum = 0;
        var n = 0;
        for (var dy = -radius; dy <= radius; dy++)
        for (var dx = -radius + Math.Abs(dy); dx <= radius - Math.Abs(dy); dx++)
        {
            var o = new Int2(c.X + dx, c.Y + dy);
            if (!Grid.InBounds(o) || BuildingAt[Grid.Index(o)] < 0) continue;
            if (Buildings[BuildingAt[Grid.Index(o)]] is not { Kind: BuildingKind.Zoned, Abandoned: false } b) continue;
            sum += b.LandValue;
            n++;
        }
        return Math.Clamp((n > 0 ? sum / n : IndustrySpecs.BareLandValue) + _parkBonus[cell], 0f, 1f);
    }

    /// <summary>What keeps firms of the cell's kind from moving in, or None when they would come.</summary>
    public IndustryBlock IndustryBlockAt(int cell) => Industry[cell] switch
    {
        IndustryKind.None => IndustryBlock.NotIndustry,
        IndustryKind.Logistics when HighwayDistance(cell) > IndustrySpecs.LogisticsHighwayCells => IndustryBlock.Highway,
        IndustryKind.Electronics when Education < IndustrySpecs.ElectronicsEducation => IndustryBlock.Education,
        IndustryKind.Headquarters when Education < IndustrySpecs.HeadquartersEducation => IndustryBlock.Education,
        IndustryKind.Headquarters when LandValueAt(cell) < IndustrySpecs.HeadquartersLandValue => IndustryBlock.LandValue,
        _ => IndustryBlock.None,
    };

    /// <summary>Headquarters start the day together, whatever hours their staff kept before.</summary>
    private void KeepOfficeHours(int r, int job)
    {
        if (Buildings[job]!.Industry != IndustryKind.Headquarters) return;
        var minute = (short)Rng.Next(IndustrySpecs.HeadquartersWorkFrom, IndustrySpecs.HeadquartersWorkTo + 1);
        if (People.WorkMinute[r] == minute) return;
        People.WorkMinute[r] = minute;
        _departWork[minute].Add(r);
    }
}
