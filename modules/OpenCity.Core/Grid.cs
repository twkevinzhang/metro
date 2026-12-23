namespace OpenCity.Sim;

public readonly record struct Int2(int X, int Y)
{
    public static Int2 operator +(Int2 a, Int2 b) => new(a.X + b.X, a.Y + b.Y);
    public int ManhattanTo(Int2 o) => Math.Abs(X - o.X) + Math.Abs(Y - o.Y);
}

/// <summary>E = +X, S = +Y (world +Z), W = -X, N = -Y.</summary>
public enum Dir4 : sbyte { E = 0, S = 1, W = 2, N = 3 }

public static class Dirs
{
    public static readonly Int2[] Offsets = [new(1, 0), new(0, 1), new(-1, 0), new(0, -1)];
    public static Dir4 Opposite(this Dir4 d) => (Dir4)(((int)d + 2) & 3);
    public static bool IsHorizontal(this Dir4 d) => d is Dir4.E or Dir4.W;
}

public static class Grid
{
    public const int Size = 160;
    public const float CellMeters = 24f;
    public const int CellCount = Size * Size;

    public static bool InBounds(Int2 c) => c.X >= 0 && c.Y >= 0 && c.X < Size && c.Y < Size;
    public static int Index(Int2 c) => c.Y * Size + c.X;
    public static int Index(int x, int y) => y * Size + x;
    /// <summary>The cell with this index. A road on the deck lies over the same cell as the one below (<see cref="RoadNetwork.Deck"/>).</summary>
    public static Int2 FromIndex(int i) => new(i % Size, i / Size % Size);

    /// <summary>Index of neighbour cell, or -1 if off-map.</summary>
    public static int Neighbor(int cell, int dir)
    {
        int x = cell % Size + Dirs.Offsets[dir].X, y = cell / Size + Dirs.Offsets[dir].Y;
        return x < 0 || y < 0 || x >= Size || y >= Size ? -1 : y * Size + x;
    }
}
