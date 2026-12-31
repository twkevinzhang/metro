namespace OpenCity.Sim;

/// <summary>Which cells lie within so many cells of a square lot. A lot goes by its top-left cell and the length of its side.</summary>
public static class Reach
{
    /// <summary>Share of a bonus that is gone at the edge of its reach; it fades evenly on the way there.</summary>
    private const float FadeAtEdge = 0.6f;

    /// <summary>Gives every cell within reach of a lot a bonus that fades with distance. A cell keeps only the two largest that reach it: the larger in <paramref name="best"/>, the other in <paramref name="second"/>.</summary>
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

    /// <summary>The same as <see cref="Covers"/> for a lot of two cells by two; of a larger one it is measured from the nearest such corner of it, not from its middle.</summary>
    public static bool Beside(Int2 lot, int size, Int2 cell, int radius)
    {
        var mid = size / 2f - 0.5f;
        float dx = Math.Abs(cell.X - lot.X - mid), dy = Math.Abs(cell.Y - lot.Y - mid), inside = Math.Max(0, size / 2f - 1);
        if (dx > radius + mid || dy > radius + mid) return false;
        (dx, dy) = (Math.Max(0, dx - inside), Math.Max(0, dy - inside));
        return dx * dx + dy * dy <= (radius + 1) * (radius + 1);
    }

    /// <summary>Whether a cell is at most so many steps, sideways and up or down, from the nearest cell of a lot. That lot itself is not.</summary>
    public static bool Within(Int2 lot, int size, Int2 cell, int steps) =>
        Math.Max(0, Math.Max(lot.X - cell.X, cell.X - lot.X - size + 1)) + Math.Max(0, Math.Max(lot.Y - cell.Y, cell.Y - lot.Y - size + 1)) is > 0 and var away && away <= steps;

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
