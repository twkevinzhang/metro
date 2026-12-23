namespace OpenCity.Sim;

/// <summary>What too high a tax does to homes.</summary>
public static class HomeTax
{
    /// <summary>The highest tax rate that drives nobody out, and the chance a day that a home gives up a level for each point above it.</summary>
    public const int Tolerated = 12;
    public const double ShrinkChancePerPoint = 0.01;

    /// <summary>Whether a home gives up a level tonight. The smallest ones stay as they are.</summary>
    /// <param name="rng">Rolled only for a home that can shrink while the tax is too high.</param>
    public static bool Shrinks(int level, int tax, Random rng) =>
        level > 1 && tax > Tolerated && rng.NextDouble() < (tax - Tolerated) * ShrinkChancePerPoint;
}
