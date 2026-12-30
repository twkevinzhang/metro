namespace OpenCity.Sim;

/// <summary>
/// The shortest way on foot along the pavements of the streets on the ground. A road is crossed on a crosswalk or not at all;
/// the highway, elevated roads and ramps are nowhere to walk.
/// </summary>
/// <param name="outFrom">Metres from the kerb to where people walk, on a straight cell of street towards one of its sides.</param>
public sealed class Footpaths(RoadNetwork roads, Crossings crossings, Func<int, int, float> outFrom)
{
    /// <summary>The same where pavements meet, turn, end or cross water: they are narrow there.</summary>
    private const float OutAtCorner = 1.5f;
    /// <summary>Metres from the middle of a walkway to the edge of the strip in the middle, where the trees and benches are.</summary>
    private const float FreeKerb = 1.5f;
    /// <summary>Metres from the middle of a small roundabout to where people walk round it.</summary>
    private const float RoundSmall = Roundabout.OuterRadius + OutAtCorner;
    /// <summary>How far from the kerb people wait for a bus.</summary>
    private const float OutAtStop = 0.75f;
    private const float H = Grid.CellMeters / 2;
    /// <summary>Metres from the middle of a cell to where a pavement passes from its own line to that of the next cell.</summary>
    private const float Seam = H - 1.5f;
    /// <summary>Each cell has a place on the pavement on either side of each of its four arms.</summary>
    private const int PerCell = 8;
    /// <summary>Metres from the middle of a walkway to the stairs of a bridge over the highway beside it.</summary>
    public const float StairsAt = H - 1.3f;

    /// <summary>What leads from one place to the next: over the edge of the cell, round so many arms of it either way, across the road, or across it in the middle of a street and on the same way.</summary>
    private enum Step : byte { Start, Over, Round, Across, Onward }

    private readonly float[] _cost = new float[Grid.CellCount * PerCell];
    private readonly int[] _from = new int[Grid.CellCount * PerCell], _stamp = new int[Grid.CellCount * PerCell];
    private readonly Step[] _step = new Step[Grid.CellCount * PerCell];
    private readonly PriorityQueue<int, float> _open = new();
    private int _search;

    // ---- the lie of the pavements ----

    /// <inheritdoc cref="OnFootNetwork.Walkable"/>
    public bool Walkable(int cell) => roads.Walkable(cell);

    private Arm ArmOf(int cell, int d) => crossings.Across(cell, d) >= 0 ? Arm.Street : roads.ArmOf(cell, d);

    /// <summary>Whether this side of a cell is a walkway, or leads on to one: there is no carriageway to cross.</summary>
    private bool IsFree(int cell, int d) => roads.WalkwayCells > 0 && (roads.Walkway[cell] || roads.Neighbor(cell, d) is >= 0 and var next && roads.Walkway[next]);

    /// <summary>A bend with pavements to match; where a walkway joins it, it has corners like a junction.</summary>
    private bool IsBend(int cell, out int a, out int b) => roads.IsBend(cell, out a, out b) && !roads.Walkway[cell] && !roads.MeetsWalkway(cell);

    private bool IsStraight(int cell) =>
        !roads.Walkway[cell] && !roads.IsIntersection(cell) && !roads.IsBend(cell, out _, out _) && !roads.IsOverpass(cell) && !roads.IsMerge(cell) && roads.NeighborCount(cell) == 2;

    /// <summary>Metres from the middle of an arm to its kerb on one side (1 = right of the way out, -1 = left).</summary>
    private float Kerb(int cell, int d, int side)
    {
        if (IsFree(cell, d)) return FreeKerb;
        var next = roads.Neighbor(cell, d);
        var on = roads.IsRoad(next);
        var lanes = on && roads.IsOverpass(cell) ? roads.Lanes[next] : on && (roads.IsIntersection(cell) && !roads.IsMerge(cell) || roads.IsRingJoint(cell)) ? roads.LinkLanes(cell, next) : roads.Lanes[cell];
        var more = on && roads.HasSlipLane(side > 0 ? RoadNetwork.LinkId(cell, d) : RoadNetwork.LinkId(next, d ^ 2));
        return (lanes / 2f + (more ? 1 : 0)) * RoadNetwork.LaneWidth;
    }

    /// <summary>Metres from the middle of an arm to where people walk on one side of it.</summary>
    private float Walk(int cell, int d, int side) => Kerb(cell, d, side) + (IsStraight(cell) && !IsFree(cell, d) ? outFrom(cell, (d + side) & 3) : OutAtCorner);

    /// <summary>Metres from the middle of a cell to where people walk on the side <paramref name="to"/> of the road that runs along <paramref name="axis"/>.</summary>
    private float Line(int cell, int axis, int to)
    {
        if (roads.IsSmallRoundabout(cell)) return RoundSmall;
        foreach (var d in (ReadOnlySpan<int>)[axis, axis ^ 2])
            if (ArmOf(cell, d) != Arm.None) return Walk(cell, d, ((to - d) & 3) == 1 ? 1 : -1);
        // round the end of a road
        return roads.Lanes[cell] * RoadNetwork.LaneWidth / 2 + OutAtCorner;
    }

    private static (float X, float Z) At(int cell, int d, float along, float right)
    {
        var (c, off) = (Grid.FromIndex(cell), Dirs.Offsets[d]);
        return ((c.X + 0.5f) * Grid.CellMeters + off.X * along - off.Y * right, (c.Y + 0.5f) * Grid.CellMeters + off.Y * along + off.X * right);
    }

    private static int Place(int cell, int d, int side) => cell * PerCell + d * 2 + (side > 0 ? 1 : 0);

    private static (int Cell, int Dir, int Side) Parts(int place) => (place / PerCell, place % PerCell >> 1, (place & 1) == 1 ? 1 : -1);

    private (float X, float Z) At(int place)
    {
        var (cell, d, side) = Parts(place);
        return At(cell, d, Seam, side * Walk(cell, d, side));
    }

    /// <summary>The next arm somebody comes to who keeps to the pavement, and how many quarter turns on it is; -1 where a road is in the way.</summary>
    private int NextArm(int cell, int d, int side, out int turns)
    {
        for (turns = 1; turns <= 4; turns++)
            switch (ArmOf(cell, (d + side * turns) & 3))
            {
                case Arm.Street: return (d + side * turns) & 3;
                case Arm.Shut: return -1;
            }
        return -1;
    }

    /// <summary>The corners of the pavement somebody passes on the way from one side of a cell round to another.</summary>
    private void Round(int cell, int d, int side, int turns, Trail trail)
    {
        if (IsBend(cell, out var a, out var b))
        {
            var f = (d + side * turns) & 3;
            if (d == a || d == b) Arc(cell, d, f, turns == 1, 0, 1, trail);
            else
            {
                // from a door on the outside of the bend, part of the way round
                var o = (d ^ 2) == a ? b : a;
                Arc(cell, d ^ 2, o, false, DoorOnBend(cell), f == o ? 1 : 0, trail);
            }
            return;
        }
        for (var k = 0; k < turns; k++)
        {
            int e = (d + side * k) & 3, f = (d + side * (k + 1)) & 3;
            if (roads.IsSmallRoundabout(cell))
            {
                if (k > 0) trail.Add(At(cell, e, RoundSmall, 0));
                foreach (var part in (ReadOnlySpan<float>)[1 / 3f, 1 / 2f, 2 / 3f])
                {
                    var (sin, cos) = MathF.SinCos(part * MathF.PI / 2);
                    trail.Add(At(cell, e, RoundSmall * cos, side * RoundSmall * sin));
                }
                continue;
            }
            trail.Add(At(cell, e, Line(cell, f, e), side * Line(cell, e, f)));
        }
    }

    private float Radius(int cell, bool inside) => H + (inside ? -1 : 1) * (roads.Lanes[cell] * RoadNetwork.LaneWidth / 2 + OutAtCorner);

    /// <summary>How far round a bend, 0 to 1 from the arm it is opposite to, the door in the middle of one side is.</summary>
    private float DoorOnBend(int cell) => MathF.Acos(H / Radius(cell, false)) / (MathF.PI / 2);

    /// <summary>A place on the pavement of a bend from arm <paramref name="d"/> to arm <paramref name="f"/>, so far round it.</summary>
    private (float X, float Z) OnBend(int cell, int d, int f, bool inside, float round)
    {
        var radius = Math.Max(0, Radius(cell, inside));
        var (sin, cos) = MathF.SinCos(round * MathF.PI / 2);
        var right = ((f - d) & 3) == 1 ? 1 : -1;
        return At(cell, d, H - radius * sin, right * (H - radius * cos));
    }

    private void Arc(int cell, int d, int f, bool inside, float from, float to, Trail trail)
    {
        foreach (var t in (ReadOnlySpan<float>)[0.25f, 0.5f, 0.75f]) trail.Add(OnBend(cell, d, f, inside, from + (to - from) * t));
    }

    // ---- doors and stops ----

    private readonly record struct End(int Cell, int Side, bool Stop);

    /// <summary>The places people can start from here: one for a door, one on each kerb for a stop.</summary>
    private List<End> Ends(Footing at)
    {
        var ends = new List<End>();
        if (!Walkable(at.Cell)) return ends;
        for (var d = 0; d < 4; d++)
            if ((at.Side < 0 || at.Side == d) && ArmOf(at.Cell, d) == Arm.None) ends.Add(new(at.Cell, d, at.Side < 0));
        return ends;
    }

    /// <summary>From the door itself to the pavement before it.</summary>
    private void StepOut(End e, Trail trail)
    {
        if (IsBend(e.Cell, out var a, out var b))
        {
            var d = e.Side ^ 2;
            trail.Add(At(e.Cell, e.Side, H, 0));
            trail.Add(OnBend(e.Cell, d, d == a ? b : a, false, DoorOnBend(e.Cell)));
            return;
        }
        var line = Line(e.Cell, (e.Side + 1) & 3, e.Side);
        if (e.Stop)
        {
            var arm = ArmOf(e.Cell, (e.Side + 1) & 3) != Arm.None ? (e.Side + 1) & 3 : (e.Side + 3) & 3;
            trail.Add(At(e.Cell, e.Side, Kerb(e.Cell, arm, ((e.Side - arm) & 3) == 1 ? 1 : -1) + OutAtStop, 0));
        }
        else trail.Add(At(e.Cell, e.Side, H, 0));
        trail.Add(At(e.Cell, e.Side, line, 0));
    }

    /// <summary>The places on either side of a door, and how to get to them.</summary>
    private IEnumerable<(int Place, Trail Way)> Out(End e)
    {
        foreach (var side in new[] { 1, -1 })
        {
            var arm = NextArm(e.Cell, e.Side, side, out var turns);
            if (arm < 0) continue;
            var way = new Trail();
            StepOut(e, way);
            Round(e.Cell, e.Side, side, turns, way);
            var place = Place(e.Cell, arm, -side);
            way.Add(At(place));
            yield return (place, way);
        }
    }

    // ---- the search ----

    /// <summary>The shortest way between two doors or stops; null when there is none.</summary>
    /// <param name="limit">Metres after which to give up.</param>
    public WalkPath? Route(Footing from, Footing to, float limit = 3000)
    {
        var starts = Ends(from);
        var goals = Ends(to);
        Trail? next = null;
        // next door on the same side of the street
        foreach (var a in starts)
            foreach (var b in goals)
                if (a.Cell == b.Cell && a.Side == b.Side)
                {
                    next = new Trail();
                    StepOut(a, next);
                    var back = new Trail();
                    StepOut(b, back);
                    next.AddBackwards(back);
                }
        if (next is not null) return next.ToPath([from.Cell], Look);
        return Search(starts.SelectMany(Out).ToList(), goals, limit);
    }

    /// <summary>The shortest way on from somewhere on the pavement, or near it.</summary>
    public WalkPath? Route(float x, float z, Footing to, float limit = 3000)
    {
        var here = new Int2((int)(x / Grid.CellMeters), (int)(z / Grid.CellMeters));
        var (best, nearest) = (-1, float.PositiveInfinity);
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
        {
            var c = here + new Int2(dx, dy);
            if (!Grid.InBounds(c) || !Walkable(Grid.Index(c))) continue;
            for (var p = 0; p < PerCell; p++)
            {
                if (ArmOf(Grid.Index(c), p >> 1) != Arm.Street) continue;
                var at = At(Grid.Index(c) * PerCell + p);
                var far = (at.X - x) * (at.X - x) + (at.Z - z) * (at.Z - z);
                if (far < nearest) (best, nearest) = (Grid.Index(c) * PerCell + p, far);
            }
        }
        if (best < 0) return null;
        var way = new Trail();
        way.Add((x, z));
        way.Add(At(best));
        return Search([(best, way)], Ends(to), limit);
    }

    private WalkPath? Search(List<(int Place, Trail Way)> starts, List<End> ends, float limit)
    {
        var goals = ends.SelectMany(Out).ToList();
        if (starts.Count == 0 || goals.Count == 0) return null;
        _search++;
        _open.Clear();
        var (gx, gz) = goals[0].Way.First;
        // the ends of a walk to a stop lie on either kerb
        var spread = goals.Max(g => Distance(g.Way.First, (gx, gz)));
        foreach (var (place, way) in starts) Reached(place, way.Length, -1, Step.Start);
        var (best, last) = (limit, -1);
        while (_open.TryDequeue(out var place, out var least) && least < best)
        {
            var cost = _cost[place];
            if (least > cost + Ahead(place) + 0.01f) continue;
            for (var g = 0; g < goals.Count; g++)
                if (goals[g].Place == place && cost + goals[g].Way.Length < best) (best, last) = (cost + goals[g].Way.Length, g);
            foreach (var step in (ReadOnlySpan<Step>)[Step.Over, Step.Round, Step.Across, Step.Onward])
            {
                _leg.Clear();
                _leg.Add(At(place));
                if (Take(place, step, _leg) is >= 0 and var next) Reached(next, cost + _leg.Length, place, step);
            }
        }
        if (last < 0) return null;

        var places = new List<int>();
        for (var p = goals[last].Place; p >= 0; p = _from[p]) places.Add(p);
        places.Reverse();
        var trail = new Trail();
        trail.AddAll(starts.Where(s => s.Place == places[0]).MinBy(s => s.Way.Length).Way);
        for (var i = 1; i < places.Count; i++) Take(places[i - 1], _step[places[i]], trail);
        trail.AddBackwards(goals[last].Way);
        return trail.ToPath(places.Select(p => p / PerCell).Distinct(), Look);

        float Ahead(int place) => Math.Max(0, Distance(At(place), (gx, gz)) - spread);
        void Reached(int place, float cost, int from, Step step)
        {
            if (_stamp[place] == _search && _cost[place] <= cost) return;
            (_stamp[place], _cost[place], _from[place], _step[place]) = (_search, cost, from, step);
            _open.Enqueue(place, cost + Ahead(place));
        }
    }

    private static float Distance((float X, float Z) a, (float X, float Z) b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    private readonly Trail _leg = new();

    /// <summary>Goes one step on from a place and adds the way there; returns where that leads, or -1.</summary>
    private int Take(int place, Step step, Trail trail)
    {
        var (cell, d, side) = Parts(place);
        var to = -1;
        switch (step)
        {
            case Step.Over:
                if (crossings.Across(cell, d) is >= 0 and var beyond)
                {
                    trail.Add(At(cell, d, StairsAt, 0), new(0, 0, cell, -1, Bridge: true));
                    trail.Add(At(beyond, d ^ 2, StairsAt, 0));
                    to = Place(beyond, d ^ 2, -side);
                    break;
                }
                to = Place(roads.Neighbor(cell, d), d ^ 2, -side);
                break;
            case Step.Round:
                var arm = NextArm(cell, d, side, out var turns);
                if (arm < 0) return -1;
                Round(cell, d, side, turns, trail);
                to = Place(cell, arm, -side);
                break;
            case Step.Across or Step.Onward:
                if (IsFree(cell, d))
                {
                    if (step == Step.Onward) return -1;
                    to = Place(cell, d, -side);
                    break;
                }
                var bridge = crossings.Bridge(cell);
                var midway = bridge || crossings.Midway(cell);
                if (!midway && step == Step.Onward) return -1;
                if (!midway && crossings.OnArm(cell, d) is null) return -1;
                var along = midway ? 0 : crossings.OnArm(cell, d)!.Value;
                const float before = 0.5f;
                if (bridge) trail.Add(At(cell, d, along, side * Walk(cell, d, side)), new(0, 0, cell, -1, Bridge: true));
                else
                {
                    trail.Add(At(cell, d, along, side * Walk(cell, d, side)));
                    trail.Add(At(cell, d, along, side * (Kerb(cell, d, side) + before)), new(0, 0, cell, midway ? -1 : d));
                    trail.Add(At(cell, d, along, -side * (Kerb(cell, d, -side) + before)));
                }
                trail.Add(At(cell, d, along, -side * Walk(cell, d, -side)));
                to = step == Step.Onward ? Place(cell, d ^ 2, side) : Place(cell, d, -side);
                break;
        }
        trail.Add(At(to));
        return to;
    }

    // ---- roads that change ----

    /// <summary>Whatever about a cell decides where people walk there.</summary>
    private int Look(int cell)
    {
        if (!Walkable(cell)) return 0;
        var look = 17 * roads.Lanes[cell] + (crossings.Midway(cell) ? 1 : 0) + (crossings.Bridge(cell) ? 2 : 0) + (roads.Walkway[cell] ? 4 : 0);
        for (var d = 0; d < 4; d++)
            look = look * 31 + (int)ArmOf(cell, d) + (roads.Neighbor(cell, d) is >= 0 and var next ? roads.Lanes[next] * 4 + (roads.Walkway[next] ? 128 : 0) : 0) + (crossings.Across(cell, d) + 1) * 256 + (crossings.OnArm(cell, d) is null ? 0 : 64);
        return look;
    }

    /// <summary>Whether a way found earlier is still there as it was.</summary>
    public bool StillThere(WalkPath path)
    {
        foreach (var (cell, look) in path.Cells)
            if (Look(cell) != look) return false;
        return true;
    }

    /// <summary>A way in the making.</summary>
    private sealed class Trail
    {
        private readonly List<(float X, float Z, Crossing? Over)> _points = [];

        /// <summary>Metres, and as many more as people could go in the time that footbridges take.</summary>
        public float Length { get; private set; }
        public (float X, float Z) First => (_points[0].X, _points[0].Z);

        public void Clear()
        {
            _points.Clear();
            Length = 0;
        }

        /// <param name="over">Set where the road begins that is crossed on the way to the next point.</param>
        public void Add((float X, float Z) p, Crossing? over = null)
        {
            if (_points.Count > 0) Length += Distance((_points[^1].X, _points[^1].Z), p);
            if (over is { Bridge: true }) Length += Crossing.BridgeSeconds * WalkingDistance.Speed;
            _points.Add((p.X, p.Z, over));
        }

        public void AddAll(Trail t)
        {
            foreach (var p in t._points) Add((p.X, p.Z), p.Over);
        }

        /// <summary>A way from a door, taken towards it: there is no road to cross on it.</summary>
        public void AddBackwards(Trail t)
        {
            for (var i = t._points.Count - 1; i >= 0; i--) Add((t._points[i].X, t._points[i].Z));
        }

        /// <summary>Leaves out points that come twice and those where the way would double back.</summary>
        public WalkPath ToPath(IEnumerable<int> cells, Func<int, int> look)
        {
            var kept = new List<(float X, float Z, Crossing? Over)>();
            foreach (var p in _points)
            {
                while (kept.Count > 1 && kept[^1].Over is null && kept[^2].Over is null && DoublesBack(kept[^2], kept[^1], p)) kept.RemoveAt(kept.Count - 1);
                if (kept.Count > 0 && Distance((kept[^1].X, kept[^1].Z), (p.X, p.Z)) < 0.05f)
                {
                    if (p.Over is not null) kept[^1] = p;
                    continue;
                }
                kept.Add(p);
            }
            if (kept.Count == 1) kept.Add((kept[0].X + 0.1f, kept[0].Z, null));
            var s = new float[kept.Count];
            var crossings = new List<Crossing>();
            for (var i = 1; i < s.Length; i++)
            {
                s[i] = s[i - 1] + Distance((kept[i - 1].X, kept[i - 1].Z), (kept[i].X, kept[i].Z));
                if (kept[i - 1].Over is { } over) crossings.Add(over with { From = s[i - 1], To = s[i] });
            }
            return new([.. kept.Select(p => p.X)], [.. kept.Select(p => p.Z)], s, [.. crossings], [.. cells.Select(c => (c, look(c)))]);
        }

        private static bool DoublesBack((float X, float Z, Crossing?) a, (float X, float Z, Crossing?) b, (float X, float Z, Crossing?) c)
        {
            float ux = b.X - a.X, uz = b.Z - a.Z, vx = c.X - b.X, vz = c.Z - b.Z;
            var lengths = MathF.Sqrt((ux * ux + uz * uz) * (vx * vx + vz * vz));
            return lengths > 0 && ux * vx + uz * vz < -0.9f * lengths;
        }
    }
}
