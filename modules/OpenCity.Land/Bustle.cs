namespace OpenCity.Sim;

/// <summary>How many people come to work and to shop around each cell in a day, however they travel. Towers grow where that is a lot.</summary>
public sealed class Bustle
{
    private readonly int[] _around = new int[Grid.CellCount];

    /// <summary>People who came to a place within <see cref="LandSpecs.BustleRadius"/> cells, this one included.</summary>
    public int Around(int cell) => _around[cell];

    public void Clear() => Array.Clear(_around);

    /// <summary>Counts the people who came to one place, everywhere it is near enough to.</summary>
    public void Add(Int2 place, int came)
    {
        if (came <= 0) return;
        const int radius = LandSpecs.BustleRadius;
        for (var y = Math.Max(0, place.Y - radius); y <= Math.Min(Grid.Size - 1, place.Y + radius); y++)
        {
            var reach = radius - Math.Abs(y - place.Y);
            for (var x = Math.Max(0, place.X - reach); x <= Math.Min(Grid.Size - 1, place.X + reach); x++) _around[Grid.Index(x, y)] += came;
        }
    }
}
