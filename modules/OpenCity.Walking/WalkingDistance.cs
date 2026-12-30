namespace OpenCity.Sim;

/// <summary>
/// How long people take from door to door along the pavements and over the crosswalks, and who would rather not go that far round.
/// It also tells when somebody who has set out comes to a crosswalk between two junctions.
/// </summary>
/// <param name="crossings">The crosswalks as they are now; the same that <paramref name="paths"/> goes by.</param>
/// <param name="crosses">Told of everybody who is about to step on such a crosswalk: its cell, and the physics second they will be across.</param>
public sealed class WalkingDistance(RoadNetwork roads, Func<Crossings> crossings, Footpaths paths, Action<int, double> crosses) : IFootways
{
    /// <summary>Cells (Manhattan) that people walk at most.</summary>
    public const int MaxCells = 8;
    /// <summary>Metres a physics second.</summary>
    public const float Speed = 1.4f;
    /// <summary>Physics seconds before they reach a crosswalk that it is told.</summary>
    public const double Notice = 3;
    /// <summary>Nobody walks where the streets lead this many times as far round, and a cell more, or farther.</summary>
    private const int MostDetour = 2;
    /// <summary>To the other side of the street people go some way round, however near it is.</summary>
    private const int LeastCells = 3;
    /// <summary>Metres somebody goes who is out already.</summary>
    private const float Farthest = 2400;

    private readonly record struct Walk(float Seconds, (int Cell, float From, float To)[] Over);

    /// <summary>By <see cref="Key"/>: this is asked for all the time, and a plain number is found faster than two places.</summary>
    private readonly Dictionary<long, float> _seconds = [];
    private readonly Dictionary<(Footing, Footing), Walk> _walks = [];
    private readonly PriorityQueue<(int Cell, double Across), double> _ahead = new();
    private readonly Queue<(int Cell, int Steps)> _open = new();
    private readonly HashSet<int> _seen = [];
    private (int Roads, int Crossings) _version = (-1, -1);

    /// <summary>The share of each way that leads along walkways, where it is known.</summary>
    private readonly Dictionary<long, float> _shares = [];

    /// <summary>The same for people who walk all the way: not farther than <see cref="MaxCells"/>, or than that along a walkway.</summary>
    public float AllTheWay(Doorsteps from, Doorsteps to) => Shortest(from, to, MaxCells).Seconds;

    public bool HasWalkways => roads.WalkwayCells > 0;

    public float OnWalkways(Footing from, Footing to)
    {
        if (roads.WalkwayCells == 0 || !InBounds(from) || !InBounds(to)) return 0;
        Refresh();
        OneWay(from, to);
        return _shares.TryGetValue(Key(from, to), out var share) || _shares.TryGetValue(Key(to, from), out share) ? share : 0;
    }

    public float Seconds(Doorsteps from, Doorsteps to) => Shortest(from, to, int.MaxValue).Seconds;

    /// <summary>The two doors with the shortest walk between them; where nobody would walk, those that are nearest. Cell -1 where there is no door.</summary>
    public (Footing From, Footing To) Nearest(Doorsteps from, Doorsteps to)
    {
        if (from.Count == 0 || to.Count == 0) return (from.Count > 0 ? from[0] : new(-1), to.Count > 0 ? to[0] : new(-1));
        if (from.Count == 1 && to.Count == 1) return (from[0], to[0]);
        var best = Shortest(from, to, int.MaxValue);
        if (float.IsFinite(best.Seconds)) return (best.From, best.To);
        var least = int.MaxValue;
        for (var i = 0; i < from.Count; i++)
        for (var j = 0; j < to.Count; j++)
            if (InBounds(from[i]) && InBounds(to[j]) && Between(from[i], to[j]) is var cells && cells < least) (least, best.From, best.To) = (cells, from[i], to[j]);
        return (best.From, best.To);
    }

    private (Footing From, Footing To, float Seconds) Shortest(Doorsteps from, Doorsteps to, int cells)
    {
        var best = (From: from.Count > 0 ? from[0] : new(-1), To: to.Count > 0 ? to[0] : new(-1), Seconds: float.PositiveInfinity);
        Refresh();
        for (var i = 0; i < from.Count; i++)
        for (var j = 0; j < to.Count; j++)
        {
            var (a, b) = (from[i], to[j]);
            if (InBounds(a) && InBounds(b) && (cells == int.MaxValue || this.Within(a, b, cells)) && OneWay(a, b) is var t && t < best.Seconds) best = (a, b, t);
        }
        return best;
    }

    private float OneWay(Footing from, Footing to)
    {
        var key = Key(from, to);
        if (_seconds.TryGetValue(key, out var known)) return known;
        // there and back are the same: many go to one place, and from there home again
        if (!_seconds.TryGetValue(Key(to, from), out var seconds)) seconds = Measure(from, to);
        return _seconds[key] = seconds;
    }

    private static long Key(Footing from, Footing to) => (long)(from.Cell * 8 + from.Side + 1) << 32 | (uint)(to.Cell * 8 + to.Side + 1);

    public float SetOut(Doorsteps from, Doorsteps to, double now) => SetOut(from, to, now, out _, out _);

    public float SetOut(Doorsteps from, Doorsteps to, double now, out Footing left, out Footing reached)
    {
        (left, reached) = Nearest(from, to);
        return SetOut(left, reached, now);
    }

    private float SetOut(Footing from, Footing to, double now)
    {
        if (!InBounds(from) || !InBounds(to)) return 0;
        Refresh();
        if (!_walks.TryGetValue((from, to), out var walk))
        {
            var path = ByRampsOnly(from, to) ? null : paths.Route(from, to, Farthest);
            walk = _walks[(from, to)] = path is null ? new(Straight(from, to), [])
                : new(path.Seconds, path.Crossings.ToArray().Where(c => c is { Midway: true, Bridge: false }).Select(c => (c.Cell, c.From / Speed + path.Stairs(c.From), c.To / Speed + path.Stairs(c.From))).ToArray());
        }
        foreach (var c in walk.Over) _ahead.Enqueue((c.Cell, now + c.To), now + Math.Max(0, c.From - Notice));
        return walk.Seconds;
    }

    /// <summary>Tells of those who have come to a crosswalk by now.</summary>
    public void Step(double now)
    {
        while (_ahead.TryPeek(out var one, out var at) && at <= now)
        {
            _ahead.Dequeue();
            // it may have been taken away since they set out
            if (crossings().Midway(one.Cell)) crosses(one.Cell, one.Across);
        }
    }

    private static bool InBounds(Footing at) => at.Cell is >= 0 and < Grid.CellCount;

    private static int Between(Footing from, Footing to) => Grid.FromIndex(from.Cell).ManhattanTo(Grid.FromIndex(to.Cell));

    private static float Straight(Footing from, Footing to) => Math.Max(1, Between(from, to)) * Grid.CellMeters / Speed;

    private void Refresh()
    {
        var version = (roads.Version, crossings().Version);
        if (_version == version) return;
        _version = version;
        _seconds.Clear();
        _shares.Clear();
        _walks.Clear();
    }

    private static float Limit(int cells) => (MostDetour * Math.Max(cells, LeastCells) + 1) * Grid.CellMeters;

    private float Measure(Footing from, Footing to)
    {
        var cells = Between(from, to);
        if (from.Cell == to.Cell && (from.Side == to.Side || from.Side < 0 || to.Side < 0) || ByRampsOnly(from, to)) return Straight(from, to);
        // the search counts a few steps back and forth at the corners that nobody takes in the end
        if (paths.Route(from, to, Limit(cells) * 1.5f) is not { } path) return float.PositiveInfinity;
        if (roads.WalkwayCells > 0 && path.On(roads.Walkway) is > 0 and var share) _shares[Key(from, to)] = share;
        return path.Seconds <= Limit(cells) / Speed ? path.Seconds : float.PositiveInfinity;
    }

    /// <summary>Whether the only way leads under a ramp, where one gets through but there is no pavement.</summary>
    private bool ByRampsOnly(Footing from, Footing to)
    {
        var most = Math.Max(1, Between(from, to)) * MostDetour;
        return roads.Ramps.Count > 0 && !Joined(from.Cell, to.Cell, most, byRamps: false) && Joined(from.Cell, to.Cell, most, byRamps: true);
    }

    /// <summary>Along the streets on the ground, whichever way the traffic goes, crosswalk or not.</summary>
    private bool Joined(int from, int to, int most, bool byRamps)
    {
        if (!roads.Walkable(from, byRamps) || !roads.Walkable(to, byRamps)) return false;
        _open.Clear();
        _seen.Clear();
        _seen.Add(from);
        _open.Enqueue((from, 0));
        while (_open.TryDequeue(out var at))
        {
            if (at.Cell == to) return true;
            if (at.Steps == most) continue;
            for (var d = 0; d < 4; d++)
                if (roads.ArmOf(at.Cell, d, byRamps) == Arm.Street && roads.Neighbor(at.Cell, d) is var next && _seen.Add(next)) _open.Enqueue((next, at.Steps + 1));
        }
        return false;
    }
}
