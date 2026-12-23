namespace OpenCity.Sim;

/// <summary>Which cells lie within so many cells of a square lot. A lot goes by its top-left cell and the length of its side.</summary>
public static class Reach
{
    /// <summary>Share of a bonus that is gone at the edge of its reach; it fades evenly on the way there.</summary>
    private const float FadeAtEdge = 0.6f;

    /// <summary>Adds a bonus to every cell within reach of a lot, fading with distance.</summary>
    public static void Spread(Int2 lot, int size, int radius, float bonus, float[] into)
    {
        var mid = size / 2f - 0.5f;
        var reach = radius + size / 2f;
        for (var dy = -radius; dy < size + radius; dy++)
        for (var dx = -radius; dx < size + radius; dx++)
        {
            var c = new Int2(lot.X + dx, lot.Y + dy);
            if (!Grid.InBounds(c)) continue;
            var d = MathF.Sqrt((dx - mid) * (dx - mid) + (dy - mid) * (dy - mid));
            if (d > reach) continue;
            into[Grid.Index(c)] += bonus * (1 - FadeAtEdge * d / reach);
        }
    }

    /// <summary>As <see cref="Spread"/>, but a cell keeps only the two largest bonuses that reach it: the larger in <paramref name="best"/>, the other in <paramref name="second"/>.</summary>
    public static void SpreadBestTwo(Int2 lot, int size, int radius, float bonus, float[] best, float[] second)
    {
        var mid = size / 2f - 0.5f;
        var reach = radius + size / 2f;
        for (var dy = -radius; dy < size + radius; dy++)
        for (var dx = -radius; dx < size + radius; dx++)
        {
            var c = new Int2(lot.X + dx, lot.Y + dy);
            if (!Grid.InBounds(c)) continue;
            var d = MathF.Sqrt((dx - mid) * (dx - mid) + (dy - mid) * (dy - mid));
            if (d > reach) continue;
            var i = Grid.Index(c);
            var value = bonus * (1 - FadeAtEdge * d / reach);
            if (value > best[i]) (best[i], second[i]) = (value, best[i]);
            else if (value > second[i]) second[i] = value;
        }
    }

    /// <summary>Whether a cell lies within <paramref name="radius"/> of a lot, the way <see cref="Mark"/> counts it.</summary>
    public static bool Covers(Int2 lot, int size, Int2 cell, int radius)
    {
        var mid = size / 2f - 0.5f;
        float dx = cell.X - lot.X - mid, dy = cell.Y - lot.Y - mid;
        return dx >= -radius - mid && dy >= -radius - mid && dx <= radius + mid && dy <= radius + mid
            && dx * dx + dy * dy <= (radius + 1) * (radius + 1);
    }

    public static void Mark(Int2 lot, int size, int radius, bool[] near)
    {
        var mid = size / 2f - 0.5f;
        for (var dy = -radius; dy < size + radius; dy++)
        for (var dx = -radius; dx < size + radius; dx++)
        {
            var c = new Int2(lot.X + dx, lot.Y + dy);
            if (!Grid.InBounds(c)) continue;
            if ((dx - mid) * (dx - mid) + (dy - mid) * (dy - mid) <= (radius + 1) * (radius + 1)) near[Grid.Index(c)] = true;
        }
    }
}
