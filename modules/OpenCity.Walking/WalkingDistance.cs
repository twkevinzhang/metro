namespace OpenCity.Sim;

/// <summary>Whether two doors are near enough to walk from one to the other, and how long that takes.</summary>
public sealed class WalkingDistance(RoadNetwork roads)
{
    /// <summary>Cells (Manhattan) that people walk at most.</summary>
    public const int MaxCells = 8;
    /// <summary>Metres a physics second.</summary>
    public const float Speed = 1.4f;
    /// <summary>Nobody walks where the streets lead this many times as far round, or farther.</summary>
    private const int MostDetour = 2;

    private readonly Dictionary<(int, int), bool> _joined = [];
    private readonly Queue<(int Cell, int Steps)> _open = new();
    private readonly HashSet<int> _seen = [];
    private int _version = -1;

    /// <summary>Physics seconds on foot between two street cells, +inf where nobody would walk. Next door takes as long as one cell.</summary>
    public float Seconds(int from, int to)
    {
        if (from is < 0 or >= Grid.CellCount || to is < 0 or >= Grid.CellCount) return float.PositiveInfinity;
        var cells = Math.Max(1, Grid.FromIndex(from).ManhattanTo(Grid.FromIndex(to)));
        return cells <= MaxCells && Joined(from, to, cells * MostDetour) ? cells * Grid.CellMeters / Speed : float.PositiveInfinity;
    }

    private bool Joined(int from, int to, int most)
    {
        if (_version != roads.Version)
        {
            _version = roads.Version;
            _joined.Clear();
        }
        // there and back are the same
        var key = (Math.Min(from, to), Math.Max(from, to));
        if (!_joined.TryGetValue(key, out var joined)) _joined[key] = joined = Search(from, to, most);
        return joined;
    }

    /// <summary>Along the streets on the ground, whichever way the traffic goes, crosswalk or not.</summary>
    private bool Search(int from, int to, int most)
    {
        if (!roads.Walkable(from, byRamps: true) || !roads.Walkable(to, byRamps: true)) return false;
        _open.Clear();
        _seen.Clear();
        _seen.Add(from);
        _open.Enqueue((from, 0));
        while (_open.TryDequeue(out var at))
        {
            if (at.Cell == to) return true;
            if (at.Steps == most) continue;
            for (var d = 0; d < 4; d++)
                if (roads.ArmOf(at.Cell, d, byRamps: true) == Arm.Street && roads.Neighbor(at.Cell, d) is var next && _seen.Add(next)) _open.Enqueue((next, at.Steps + 1));
        }
        return false;
    }
}
