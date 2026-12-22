namespace OpenCity.Sim;

public static class Edge
{
    /// <summary>Which way off the map a cell on its edge lies.</summary>
    public static Dir4 SideOf(int gate)
    {
        var c = Grid.FromIndex(gate);
        return c.Y == 0 ? Dir4.N : c.Y == Grid.Size - 1 ? Dir4.S : c.X == 0 ? Dir4.W : Dir4.E;
    }
}
