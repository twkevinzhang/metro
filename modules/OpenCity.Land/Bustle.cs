namespace OpenCity.Sim;

/// <summary>How many people come to work and to shop around each cell in a day, however they travel. Towers grow where that is a lot.</summary>
public sealed class Bustle
{
    private readonly int[] _around = new int[Grid.CellCount];

    /// <summary>People who came to a place within <see cref="LandSpecs.BustleRadius"/> cells, this one included.</summary>
    public int Around(int cell) => _around[cell];

    public void Clear() => Array.Clear(_around);

    /// <summary>Counts the people who came to one place, everywhere it is near enough to.</summary>
    /// <param name="size">Side of its square lot, in cells.</param>
    public void Add(Int2 place, int came, int size = 1)
    {
        if (came <= 0) return;
        const int radius = LandSpecs.BustleRadius;
        for (var y = Math.Max(0, place.Y - radius); y <= Math.Min(Grid.Size - 1, place.Y + size - 1 + radius); y++)
        {
            var reach = radius - Off(y, place.Y, size);
            for (var x = Math.Max(0, place.X - reach); x <= Math.Min(Grid.Size - 1, place.X + size - 1 + reach); x++) _around[Grid.Index(x, y)] += came;
        }
    }

    /// <summary>Whether people who come to a lot count around a cell.</summary>
    public static bool Reaches(Int2 lot, int size, Int2 cell) => Off(cell.X, lot.X, size) + Off(cell.Y, lot.Y, size) <= LandSpecs.BustleRadius;

    private static int Off(int at, int from, int size) => Math.Max(0, Math.Max(from - at, at - from - size + 1));
}
