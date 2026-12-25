namespace OpenCity.Sim;

/// <summary>Which road a lot opens onto, and which roads hang together.</summary>
public sealed partial class SimWorld
{
    private readonly RoadComponents _components;

    public int ComponentOf(int roadCell) => _components.Of(roadCell);

    internal int FindAccess(Building b) => AccessFor(b.Cell, b.Size);

    /// <summary>The road cell a square lot would open onto, or -1.</summary>
    public int AccessFor(Int2 cell, int size)
    {
        for (var dy = -1; dy <= size; dy++)
        for (var dx = -1; dx <= size; dx++)
        {
            var inside = dx >= 0 && dy >= 0 && dx < size && dy < size;
            var corner = (dx == -1 || dx == size) && (dy == -1 || dy == size);
            if (inside || corner) continue;
            var c = new Int2(cell.X + dx, cell.Y + dy);
            if (Roads.IsRoad(c) && OpensOnto(Grid.Index(c))) return Grid.Index(c);
        }
        return -1;
    }

    /// <summary>Nobody pulls out on to the highway or the ring of a roundabout.</summary>
    private bool OpensOnto(int road) => !Roads.Highway[road] && !Roads.IsRing(road);

    private int AdjacentRoad(int cell)
    {
        for (var d = 0; d < 4; d++)
        {
            var n = Grid.Neighbor(cell, d);
            if (n >= 0 && Roads.Lanes[n] > 0 && OpensOnto(n)) return n;
        }
        return -1;
    }
}
