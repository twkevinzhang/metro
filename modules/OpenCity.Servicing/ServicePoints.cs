namespace OpenCity.Sim;

/// <summary>A service point that a building can be served from, and how many cells along the walkway it is there.</summary>
public readonly record struct NearPoint(int Point, int Steps);

/// <summary>What keeps goods from a building that only a walkway leads to.</summary>
public enum ServiceTrouble : byte { Fine, NoPoint, NoPower, Full }

/// <summary>Which service points there are, and which buildings on the walkways each of them reaches.</summary>
/// <param name="states">What is kept about each point, by building number.</param>
/// <param name="open">Whether a point has the power it takes.</param>
/// <param name="version">Changes with every building and road.</param>
public sealed class ServicePoints(IBuildings buildings, IReadOnlyList<ServiceState?> states, RoadNetwork roads, Func<int, bool> open, Func<int> version)
{
    private readonly List<int> _points = [];
    private readonly Dictionary<int, List<NearPoint>> _near = [];
    private int? _at;

    private void Refresh()
    {
        if (_at == version()) return;
        _at = version();
        _points.Clear();
        _near.Clear();
        for (var id = 0; id < buildings.Count; id++)
            if (buildings.Exists(id) && buildings.Lot(id).Kind == BuildingKind.ServicePoint) _points.Add(id);
        foreach (var point in _points)
        {
            var steps = Steps(OnWalkway(buildings.Lot(point).Doors), c => roads.Walkway[c]);
            for (var id = 0; id < buildings.Count; id++)
            {
                if (!buildings.Exists(id) || buildings.Lot(id) is not { Kind: BuildingKind.Zoned } lot || !Doors.OnlyOnFoot(lot.Doors)) continue;
                var least = lot.Doors.Min(d => steps.GetValueOrDefault(d.Cell, int.MaxValue));
                if (least == int.MaxValue) continue;
                if (!_near.TryGetValue(id, out var list)) _near[id] = list = [];
                list.Add(new(point, least));
            }
        }
        foreach (var list in _near.Values) list.Sort((a, b) => (a.Steps, a.Point).CompareTo((b.Steps, b.Point)));
    }

    private static IEnumerable<int> OnWalkway(Doorway[] doors) => doors.Where(d => d.OnFoot).Select(d => d.Cell);

    /// <summary>The cells of walkway a handcart gets to from these, and after how many cells.</summary>
    /// <param name="walkway">Whether a cell is one, or would be.</param>
    public static Dictionary<int, int> Steps(IEnumerable<int> from, Func<int, bool> walkway)
    {
        var steps = new Dictionary<int, int>();
        var open = new Queue<int>();
        foreach (var cell in from)
            if (walkway(cell) && steps.TryAdd(cell, 0)) open.Enqueue(cell);
        while (open.TryDequeue(out var at))
            if (steps[at] < ServiceSpecs.Reach)
                for (var d = 0; d < 4; d++)
                    if (Grid.Neighbor(at, d) is >= 0 and var next && walkway(next) && steps.TryAdd(next, steps[at] + 1)) open.Enqueue(next);
        return steps;
    }

    public IReadOnlyList<int> All
    {
        get
        {
            Refresh();
            return _points;
        }
    }

    /// <summary>The points in reach of a building that only a walkway leads to, the nearest first.</summary>
    public IReadOnlyList<NearPoint> Near(int building)
    {
        Refresh();
        return _near.TryGetValue(building, out var list) ? list : [];
    }

    /// <summary>The buildings a point is the nearest one to.</summary>
    public IEnumerable<int> Serves(int point)
    {
        Refresh();
        return _near.Where(n => n.Value[0].Point == point).Select(n => n.Key);
    }

    /// <summary>The nearest point that can take another load for a building, or -1.</summary>
    public int ForGoods(int building)
    {
        foreach (var (point, _) in Near(building))
            if (open(point) && states[point]!.LoadsToday < ServiceSpecs.DailyLoads) return point;
        return -1;
    }

    /// <summary>Why nothing gets to a building that needs one of them.</summary>
    public ServiceTrouble TroubleOf(int building) =>
        Near(building) is not { Count: > 0 } near ? ServiceTrouble.NoPoint
        : !near.Any(n => open(n.Point)) ? ServiceTrouble.NoPower
        : ForGoods(building) < 0 ? ServiceTrouble.Full
        : ServiceTrouble.Fine;

    /// <summary>The handcarts bring the garbage of the buildings on the walkways to the points, the nearest one first and to the next once that is full.</summary>
    /// <param name="garbage">How much there is at a building or a point.</param>
    /// <param name="move">Told how much goes from which building to which point.</param>
    public void BringGarbage(Func<int, int> garbage, Action<int, int, int> move)
    {
        Refresh();
        foreach (var (building, near) in _near.OrderBy(n => n.Value[0].Steps).ThenBy(n => n.Key))
            foreach (var (point, _) in near)
            {
                if (!open(point)) continue;
                var takes = Math.Min(garbage(building), ServiceSpecs.GarbageRoom - garbage(point));
                if (takes > 0) move(building, point, takes);
            }
    }
}
