namespace OpenCity.Sim;

/// <summary>A vehicle on the road. There is no other record of its trip: where it stands, the trip stands.</summary>
public sealed class Car : RigidBody
{
    public int Id, Owner, Dest, Lane;
    public byte Kind;
    public double Started;
    /// <summary>Seconds since it last got on.</summary>
    public float Still;

    internal Leg Leg = null!;
    internal float Along, Lat, Arrive;
    internal int Want;
    /// <summary>Set once the junction ahead has let it in: the way across, and what follows.</summary>
    internal bool Granted, Crossing;
    internal (float x, float y)[] Way = [];
    internal float WayLength, Walked, Enter;
    internal Leg? Then;
    internal int ThenLane;
    internal float NoRoom, Back;
    internal float Left => Leg.Length - Along;
}

/// <summary>A stretch of road without a choice: from where a vehicle comes onto it to the next junction or dead end.</summary>
internal sealed class Leg
{
    public int[] Links = [];
    public float Length;
    /// <summary>The last link; every leg that runs into the same junction the same way shares it.</summary>
    public int End;
    public int Cell;
}

/// <summary>
/// Traffic made of solid vehicles and nothing else. Each is driven by somebody who keeps to a lane, brakes for what is ahead
/// and does not enter a junction that cannot be left again. Nobody is ever moved or taken off the road: a jam stays until it
/// dissolves or the streets are changed.
/// </summary>
public sealed class SolidTraffic
{
    public const float StepSeconds = 1 / 15f;
    private const float Grip = 8f, Brake = 5f, Engine = 4f, Gap = 1.2f, GreenMost = 25f, Patience = 30f;

    private sealed class Junction
    {
        public int Cell, Approach = -1;
        public float Since;
        public readonly List<Car> Inside = [];
        public readonly List<Car> Heads = [];
    }

    public static float LengthOf(byte kind) => RigidTraffic.LengthOf(kind);
    public static float WidthOf(byte kind) => RigidTraffic.WidthOf(kind);

    private readonly RoadNetwork _roads;
    private readonly RigidBodies<Car> _bodies = new();
    private readonly Dictionary<int, Leg> _legs = [];
    private readonly Dictionary<int, List<Car>> _onLeg = [];
    private readonly Dictionary<int, Junction> _junctions = [];
    private readonly Dictionary<int, Queue<Car>> _leaving = [];
    private readonly float[] _speed = new float[Grid.CellCount * 4];
    private readonly Car _probe = new();
    private int _version = -1, _ids;
    private long _steps;

    public SolidTraffic(RoadNetwork roads)
    {
        _roads = roads;
        Paths = new Pathfinder(roads, LinkSpeed);
    }

    public Pathfinder Paths { get; }
    public double Now { get; private set; }
    public IReadOnlyList<Car> Cars => _bodies.All;
    /// <summary>Vehicles still in their lots because the street before them is full.</summary>
    public int Waiting { get; private set; }
    public Action<Car>? OnArrive { get; set; }
    /// <summary>No road leads to the destination, or the road under the vehicle was torn up.</summary>
    public Action<Car>? OnLost { get; set; }

    public float LinkSpeed(int link) => _speed[link] > 0 ? _speed[link] : _roads.SpeedLimit(link);
    public int Overlaps(float scrape) => _bodies.Overlaps(scrape);

    public void Send(int origin, int dest, byte kind, int owner)
    {
        var c = new Car { Id = ++_ids, Owner = owner, Dest = dest, Kind = kind, Started = Now };
        // a car weighs 1.4 t, a lorry 8, a bus 13
        c.Shape(LengthOf(kind), WidthOf(kind), kind switch { SimWorld.KindBus => 13f, SimWorld.KindTruck or SimWorld.KindGarbage or SimWorld.KindFireEngine => 8f, SimWorld.KindAmbulance => 3f, _ => 1.4f });
        if (origin == dest)
        {
            OnArrive?.Invoke(c);
            return;
        }
        if (!_leaving.TryGetValue(origin, out var q)) _leaving[origin] = q = new();
        q.Enqueue(c);
        Waiting++;
    }

    public void Step()
    {
        Now += StepSeconds;
        _steps++;
        if (_version != _roads.Version) Rebuild();
        if (_steps % 5 == 0) Depart();
        if (_steps % 1500 == 0) Relax();
        Direct();
        foreach (var c in _bodies.All) Drive(c);
        foreach (var c in _bodies.All) (c.Vx, c.Vy, c.W) = (c.NextVx, c.NextVy, c.NextW);
        _bodies.Step(StepSeconds);
        var gone = false;
        for (var i = _bodies.All.Count - 1; i >= 0; i--)
        {
            var c = _bodies.All[i];
            Progress(c);
            if (c.Crossing || c.Along < c.Arrive - 1.5f) continue;
            // into the yard
            Remove(c, i);
            gone = true;
            OnArrive?.Invoke(c);
        }
        if (gone) _bodies.Index();
    }

    private void Remove(Car c, int i)
    {
        _bodies.All.RemoveAt(i);
        _onLeg[c.Leg.End].Remove(c);
        foreach (var j in _junctions.Values) j.Inside.Remove(c);
    }

    private void Relax()
    {
        for (var l = 0; l < _speed.Length; l++)
            if (_speed[l] > 0) _speed[l] += (_roads.SpeedLimit(l) - _speed[l]) * 0.15f;
        Paths.Epoch++;
    }

    private void Rebuild()
    {
        _version = _roads.Version;
        _legs.Clear();
        _junctions.Clear();
        _onLeg.Clear();
        var lost = new List<Car>();
        foreach (var c in _bodies.All)
        {
            // whoever is crossing counts as already on the road beyond
            var link = c.Crossing ? c.Then!.Links[0] : c.Leg.Links[LinkAt(c.Leg, c.Along)];
            if (!_roads.LinkExists(link)) { lost.Add(c); continue; }
            var along = c.Crossing ? c.Enter : c.Along - LinkAt(c.Leg, c.Along) * RoadNetwork.LinkLength;
            if (c.Crossing) c.Lane = c.ThenLane;
            (c.Granted, c.Crossing, c.Then) = (false, false, null);
            Join(c, LegFrom(link), along);
        }
        foreach (var c in lost) _bodies.All.Remove(c);
        _bodies.Index();
        foreach (var c in lost) OnLost?.Invoke(c);
    }

    // ---- the way ----

    private static int LinkAt(Leg l, float along) => Math.Clamp((int)(along / RoadNetwork.LinkLength), 0, l.Links.Length - 1);

    private Leg LegFrom(int link)
    {
        if (_legs.TryGetValue(link, out var leg)) return leg;
        var links = new List<int> { link };
        var at = link;
        while (!_roads.IsIntersection(RoadNetwork.LinkTo(at)) && links.Count < Grid.CellCount)
        {
            var on = _roads.Onward(at);
            if (on < 0 || on == link) break;
            links.Add(at = on);
        }
        return _legs[link] = new Leg { Links = [.. links], Length = links.Count * RoadNetwork.LinkLength, End = at, Cell = RoadNetwork.LinkTo(at) };
    }

    /// <summary>Half the width of the widest road crossing a given direction at a junction.</summary>
    private float HalfAcross(int cell, int dir)
    {
        float half = RoadNetwork.LaneWidth;
        for (var d = 0; d < 4; d++)
            if (((d ^ dir) & 1) == 1 && Grid.Neighbor(cell, d) is >= 0 and var n && _roads.Lanes[n] > 0) half = Math.Max(half, _roads.Lanes[n] * RoadNetwork.LaneWidth / 2);
        return half;
    }

    /// <summary>Where the middle of a vehicle comes to rest before the junction ahead.</summary>
    private float StopAt(Leg leg, float halfL) => leg.Length - HalfAcross(leg.Cell, RoadNetwork.LinkDir(leg.End)) - 1.5f - halfL;

    private void Join(Car c, Leg leg, float along)
    {
        (c.Leg, c.Along, c.NoRoom, c.Granted, c.Crossing) = (leg, along, 0, false, false);
        if (!_onLeg.TryGetValue(leg.End, out var list)) _onLeg[leg.End] = list = [];
        list.Add(c);
        c.Arrive = float.PositiveInfinity;
        for (var i = LinkAt(leg, along); i < leg.Links.Length; i++)
            if (RoadNetwork.LinkTo(leg.Links[i]) == c.Dest) { c.Arrive = Math.Min((i + 1) * RoadNetwork.LinkLength, StopAt(leg, c.HalfL)); break; }
        var lanes = _roads.LanesForward(leg.End);
        if (c.Arrive < float.PositiveInfinity) c.Want = lanes - 1;
        else c.Want = Turn(leg.End, RouteFrom(leg.End, c.Dest)) switch { 1 => lanes - 1, 3 => 0, _ => Math.Min(c.Lane, lanes - 1) };
    }

    /// <summary>0 straight on, 1 right, 2 back, 3 left.</summary>
    private static int Turn(int from, int to) => to < 0 ? 0 : (RoadNetwork.LinkDir(to) - RoadNetwork.LinkDir(from)) & 3;

    private int RouteFrom(int link, int dest)
    {
        var cell = RoadNetwork.LinkTo(link);
        var next = Paths.NextLink(cell, dest);
        return next >= 0 && Turn(link, next) == 2 ? Other(link, dest, -1) : next;
    }

    /// <summary>The best way on that is neither back nor the one ruled out; back only from a dead end.</summary>
    private int Other(int link, int dest, int not)
    {
        var cell = RoadNetwork.LinkTo(link);
        var best = -1;
        var least = float.PositiveInfinity;
        for (var d = 0; d < 4; d++)
        {
            var on = RoadNetwork.LinkId(cell, d);
            if (on == not || Turn(link, on) == 2 || !_roads.LinkExists(on)) continue;
            var t = Paths.LinkCost(on) + Paths.TravelSeconds(RoadNetwork.LinkTo(on), dest);
            if (t < least) (least, best) = (t, on);
        }
        if (best >= 0 || not >= 0) return best;
        var back = RoadNetwork.LinkId(cell, (RoadNetwork.LinkDir(link) + 2) & 3);
        return _roads.LinkExists(back) ? back : -1;
    }

    // ---- leaving a lot ----

    private void Depart()
    {
        foreach (var (origin, q) in _leaving)
        {
            if (q.Count == 0) continue;
            var c = q.Peek();
            var link = Paths.NextLink(origin, c.Dest);
            if (link < 0)
            {
                q.Dequeue();
                Waiting--;
                OnLost?.Invoke(c);
                continue;
            }
            var leg = LegFrom(link);
            var along = _roads.IsIntersection(origin) ? HalfAcross(origin, RoadNetwork.LinkDir(link)) + 1 + c.HalfL : 1;
            c.Lane = _roads.LanesForward(link) - 1;
            c.Lat = _roads.Lateral(link, c.Lane);
            _roads.Place(link, along, c.Lat, out var x, out var y, out var h);
            c.Stand(x, y, h);
            (c.HalfL, c.HalfW) = (c.HalfL + 0.5f, c.HalfW + 0.2f);
            var free = _bodies.Free(c) && RoomFor(c, leg, c.Lane, true);
            (c.HalfL, c.HalfW) = (c.HalfL - 0.5f, c.HalfW - 0.2f);
            // and nobody is about to run into it from behind
            foreach (var o in _bodies.Near(x, y, 24))
            {
                float dx = x - o.X, dy = y - o.Y, ahead = dx * o.C + dy * o.S;
                if (ahead > 0 && ahead < o.HalfL + c.HalfL + 1 + o.Forward * o.Forward / (2 * Brake) && Math.Abs(-dx * o.S + dy * o.C) < 2) free = false;
            }
            if (!free) continue;
            q.Dequeue();
            Waiting--;
            _bodies.Add(c);
            Join(c, leg, along);
        }
    }

    // ---- junctions ----

    private void Direct()
    {
        foreach (var j in _junctions.Values) j.Heads.Clear();
        foreach (var (end, list) in _onLeg)
        {
            if (list.Count == 0) continue;
            for (var l = 0; l < RoadNetwork.MaxLanes; l++)
            {
                Car? first = null;
                foreach (var c in list)
                    if (c.Lane == l && !c.Granted && (first is null || c.Left < first.Left)) first = c;
                if (first is null || first.Arrive < float.PositiveInfinity) continue;
                // nobody who is still half in this lane may stand before it
                if (list.Exists(o => o != first && !o.Crossing && o.Left < first.Left && Math.Abs(o.Lat - first.Lat) < o.HalfW + first.HalfW && !o.Granted)) continue;
                var ahead = StopAt(first.Leg, first.HalfL) - first.Along;
                if (ahead > first.Forward * first.Forward / (2 * Brake) + 6) continue;
                var cell = first.Leg.Cell;
                if (!_junctions.TryGetValue(cell, out var j)) _junctions[cell] = j = new Junction { Cell = cell };
                j.Heads.Add(first);
            }
        }
        foreach (var j in _junctions.Values)
        {
            j.Since += StepSeconds;
            // let in, but held up before the line: the turn passes to somebody else
            for (var i = j.Inside.Count - 1; i >= 0; i--)
                if (j.Inside[i] is { Crossing: false, Still: > 12 } late)
                {
                    late.Granted = false;
                    j.Inside.RemoveAt(i);
                }
            j.Heads.Sort((a, b) => a.Left.CompareTo(b.Left));
            for (var i = j.Heads.Count - 1; i >= 0; i--)
                if (!Choose(j, j.Heads[i])) j.Heads.RemoveAt(i);
            if (j.Heads.Count == 0) continue;
            var others = j.Heads.Exists(h => h.Leg.End != j.Approach);
            if (!j.Heads.Exists(h => h.Leg.End == j.Approach) || others && j.Since > GreenMost)
            {
                // the next approach round the clock that has somebody who can go
                for (var k = 1; k <= 4; k++)
                {
                    var d = ((j.Approach < 0 ? 0 : RoadNetwork.LinkDir(j.Approach)) + k) & 3;
                    if (j.Heads.Find(h => RoadNetwork.LinkDir(h.Leg.End) == d) is not { } next) continue;
                    (j.Approach, j.Since) = (next.Leg.End, 0);
                    break;
                }
            }
            if (j.Inside.Exists(c => c.Leg.End != j.Approach)) continue;
            foreach (var h in j.Heads)
                if (h.Leg.End == j.Approach && !j.Inside.Exists(o => Cuts(o, h)) && RoomFor(h, h.Then!, h.ThenLane)) Grant(j, h);
        }
    }

    /// <summary>Whether two vehicles side by side would cross: one lies further left but turns further right, or both make for one lane.</summary>
    private static bool Cuts(Car a, Car b)
    {
        static int Aim(Car c) => Turn(c.Leg.End, c.Then!.Links[0]) switch { 1 => 2, 0 => 1, _ => 0 };
        if (a.Lane == b.Lane) return false;
        return Math.Sign(a.Lane - b.Lane) * (Aim(a) - Aim(b)) < 0 || a.Then == b.Then && a.ThenLane == b.ThenLane;
    }

    /// <summary>Picks the way on for the first vehicle of a lane; false while there is no room on it.</summary>
    private bool Choose(Junction j, Car c)
    {
        var next = RouteFrom(c.Leg.End, c.Dest);
        var lanes = _roads.LanesForward(c.Leg.End);
        // in the wrong lane at the line: go where the lane goes and find the way from there
        var turn = Turn(c.Leg.End, next);
        if (lanes > 1 && (turn == 1 && c.Lane < lanes - 1 || turn == 3 && c.Lane > 0))
        {
            var straight = RoadNetwork.LinkId(j.Cell, RoadNetwork.LinkDir(c.Leg.End));
            if (_roads.LinkExists(straight)) next = straight;
        }
        if (next < 0) return false;
        if (Fits(c, next)) { c.NoRoom = 0; return true; }
        c.NoRoom += StepSeconds;
        if (c.NoRoom < Patience) return false;
        var other = Other(c.Leg.End, c.Dest, next);
        return other >= 0 && Fits(c, other);
    }

    private bool Fits(Car c, int next)
    {
        var lanes = _roads.LanesForward(next);
        c.ThenLane = Turn(c.Leg.End, next) switch { 1 => lanes - 1, 3 => 0, _ => Math.Min(c.Lane, lanes - 1) };
        c.Then = LegFrom(next);
        return RoomFor(c, c.Then, c.ThenLane);
    }

    /// <summary>Whether a lane has room for one more even if everybody on it, and whoever is on the way to it, has to stop.</summary>
    private bool RoomFor(Car c, Leg leg, int lane, bool fromLot = false)
    {
        var link = leg.Links[0];
        var enter = HalfAcross(RoadNetwork.LinkFrom(link), RoadNetwork.LinkDir(link)) + 0.5f;
        var room = StopAt(leg, 0) - enter;
        float taken = 0, behind = enter + 2 * c.HalfL + 1;
        if (_junctions.TryGetValue(RoadNetwork.LinkFrom(link), out var j))
            foreach (var o in j.Inside)
                if (o != c && o.Then == leg && o.ThenLane == lane)
                {
                    taken += 2 * o.HalfL + Gap;
                    behind += 2 * o.HalfL + Gap;
                }
        if (_onLeg.TryGetValue(leg.End, out var list))
            foreach (var o in list)
            {
                if (o == c || o.Crossing || o.Lane != lane && o.Want != lane) continue;
                var rear = leg.Length - o.Left - o.HalfL;
                if (rear < -5) continue;
                taken += 2 * o.HalfL + Gap;
                // somebody who drives off will have made room by then
                if (!fromLot && rear + o.Forward < behind) return false;
            }
        // a lorry longer than the street may still use it when it is empty
        return taken == 0 || taken + 2 * c.HalfL <= room;
    }

    private void Grant(Junction j, Car c)
    {
        var link = c.Then!.Links[0];
        int from = c.Leg.End, d0 = RoadNetwork.LinkDir(from), d1 = RoadNetwork.LinkDir(link);
        c.Enter = HalfAcross(j.Cell, d1) + 0.5f + c.HalfL;
        float start = StopAt(c.Leg, 0) + 0.5f, end = Math.Max(2, c.Enter - c.HalfL);
        _roads.Place(from, RoadNetwork.LinkLength - (c.Leg.Length - start), c.Lat, out var ax, out var ay, out _);
        _roads.Place(link, end, _roads.Lateral(link, c.ThenLane), out var bx, out var by, out _);
        Int2 u = Dirs.Offsets[d0], v = Dirs.Offsets[d1];
        float mx, my;
        // the corner where the two lanes would meet
        if (((d0 ^ d1) & 1) == 1) (mx, my) = u.X != 0 ? (bx, ay) : (ax, by);
        else (mx, my) = ((ax + bx) / 2, (ay + by) / 2);
        if (((d0 + 2) & 3) == d1) (mx, my) = (mx + u.X * 8, my + u.Y * 8);
        var way = new List<(float x, float y)> { (ax - u.X * (c.HalfL + 1), ay - u.Y * (c.HalfL + 1)) };
        for (var i = 0; i <= 10; i++)
        {
            var t = i / 10f;
            way.Add(((1 - t) * (1 - t) * ax + 2 * t * (1 - t) * mx + t * t * bx, (1 - t) * (1 - t) * ay + 2 * t * (1 - t) * my + t * t * by));
        }
        way.Add((bx + v.X * (c.Enter - end), by + v.Y * (c.Enter - end)));
        c.Way = [.. way];
        c.WayLength = 0;
        for (var i = 1; i < c.Way.Length; i++) c.WayLength += Far(c.Way[i - 1], c.Way[i]);
        c.Granted = true;
        c.Walked = 0;
        j.Inside.Add(c);
    }

    private static float Far((float x, float y) a, (float x, float y) b) => MathF.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

    // ---- driving ----

    /// <summary>A point of the way <paramref name="on"/> metres ahead of where the vehicle is along it.</summary>
    private void Point(Car c, float on, out float x, out float y, out float h)
    {
        if (c.Crossing)
        {
            var at = c.Walked + on;
            if (at < c.WayLength)
            {
                for (var i = 1; i < c.Way.Length; i++)
                {
                    var l = Far(c.Way[i - 1], c.Way[i]);
                    if (at > l) { at -= l; continue; }
                    var t = l > 0 ? at / l : 0;
                    (x, y) = (c.Way[i - 1].x + (c.Way[i].x - c.Way[i - 1].x) * t, c.Way[i - 1].y + (c.Way[i].y - c.Way[i - 1].y) * t);
                    h = MathF.Atan2(c.Way[i].y - c.Way[i - 1].y, c.Way[i].x - c.Way[i - 1].x);
                    return;
                }
            }
            Spot(c.Then!, c.Enter + at - (at >= c.WayLength ? c.WayLength : 0), float.NaN, c.ThenLane, out x, out y, out h);
            return;
        }
        Spot(c.Leg, c.Along + on, c.Lat, c.Lane, out x, out y, out h);
    }

    private void Spot(Leg leg, float along, float lat, int lane, out float x, out float y, out float h)
    {
        var i = LinkAt(leg, along);
        var link = leg.Links[i];
        if (float.IsNaN(lat)) lat = _roads.Lateral(link, lane);
        var pos = along - i * RoadNetwork.LinkLength;
        _roads.Place(link, Math.Clamp(pos, 0, RoadNetwork.LinkLength), lat, out x, out y, out h);
        // the road ends here: straight on
        var over = pos - Math.Clamp(pos, 0, RoadNetwork.LinkLength);
        x += MathF.Cos(h) * over;
        y += MathF.Sin(h) * over;
    }

    /// <summary>Brings the place along the way up to date with where the body has come to.</summary>
    private void Progress(Car c)
    {
        Point(c, 0, out var x, out var y, out var h);
        var on = Math.Clamp((c.X - x) * MathF.Cos(h) + (c.Y - y) * MathF.Sin(h), -2, Math.Max(0, c.Forward) * StepSeconds * 1.5f + 0.02f);
        // knocked off its way: pick it up again where that is nearest
        var off = Far((x, y), (c.X, c.Y));
        if (off > 1.5f)
            for (var t = -3f; t <= 6; t += 0.5f)
            {
                Point(c, t, out x, out y, out _);
                var d = Far((x, y), (c.X, c.Y));
                if (d < off - 0.05f) (off, on) = (d, t);
            }
        c.Still = c.Forward > 0.3f ? Math.Max(0, c.Still - 5 * StepSeconds) : c.Still + StepSeconds;
        if (c.Crossing)
        {
            c.Walked = Math.Max(0, c.Walked + on);
            if (c.Walked < c.WayLength) return;
            _junctions[c.Leg.Cell].Inside.Remove(c);
            _onLeg[c.Leg.End].Remove(c);
            c.Lane = c.ThenLane;
            c.Lat = _roads.Lateral(c.Then!.Links[0], c.Lane);
            Join(c, c.Then, c.Enter + c.Walked - c.WayLength);
            return;
        }
        c.Along += on;
        var link = c.Leg.Links[LinkAt(c.Leg, c.Along)];
        _speed[link] = LinkSpeed(link) + (Math.Max(0.3f, c.Forward) - LinkSpeed(link)) * 0.01f;
        if (c.Granted && c.Along >= StopAt(c.Leg, c.HalfL) - 0.5f)
        {
            c.Crossing = true;
            return;
        }
        // change lanes one at a time, when there is a gap
        c.Lane = Math.Min(c.Lane, _roads.LanesForward(link) - 1);
        if (!c.Granted && c.Lane != c.Want && c.Forward > 0.5f && StopAt(c.Leg, c.HalfL) - c.Along > 14 && Math.Min(c.Want, _roads.LanesForward(link) - 1) != c.Lane)
        {
            var to = c.Lane + Math.Sign(c.Want - c.Lane);
            var clear = true;
            foreach (var o in _onLeg[c.Leg.End])
            {
                if (o == c || o.Lane != to) continue;
                var gap = o.Left - c.Left;
                var room = o.HalfL + c.HalfL + 1 + Math.Max(0, gap > 0 ? o.Forward - c.Forward : c.Forward - o.Forward) * 1.5f;
                if (Math.Abs(gap) < room) clear = false;
            }
            if (clear) c.Lane = to;
        }
        var aim = _roads.Lateral(link, c.Lane);
        c.Lat += Math.Clamp(aim - c.Lat, -1, 1) * Math.Min(1, 0.2f * Math.Max(0, c.Forward) * StepSeconds / Math.Max(0.01f, Math.Min(1, Math.Abs(aim - c.Lat))));
    }

    private void Drive(Car c)
    {
        float forward = c.Forward, side = -c.Vx * c.S + c.Vy * c.C;
        var look = Math.Clamp(2.5f + 0.35f * forward, 3f, 8f);
        Point(c, look, out var px, out var py, out _);
        float dx = px - c.X, dy = py - c.Y, d2 = Math.Max(1, dx * dx + dy * dy);
        // the tightest circle a vehicle of this length can turn; a car can just turn back in a street
        var tightest = 1 / (c.HalfL * 1.2f + 1f);
        var bend = Math.Clamp(2 * (-dx * c.S + dy * c.C) / d2, -tightest, tightest);
        if (dx * c.C + dy * c.S < 0)
        {
            bend = bend < 0 ? -tightest : tightest;
            // what lies beside or behind within the turning circle can only be reached by backing
            if (c.Back <= 0 && d2 < 4 / (tightest * tightest) && forward < 3) c.Back = 1.5f;
        }

        var want = _roads.SpeedLimit(c.Crossing ? c.Then!.Links[0] : c.Leg.Links[LinkAt(c.Leg, c.Along)]);
        if (!c.Crossing)
        {
            var left = float.PositiveInfinity;
            if (c.Arrive < float.PositiveInfinity) left = c.Arrive - c.Along + 2;
            else if (!c.Granted) left = StopAt(c.Leg, c.HalfL) - c.Along;
            left = Math.Max(0, left);
            want = Math.Min(want, Math.Min(left * 2, MathF.Sqrt(2 * Brake * left)));
        }
        // slow down in time for a bend of the road
        Point(c, 4 + forward * 1.2f, out _, out _, out var later);
        if (Math.Abs(MathF.IEEERemainder(later - c.H, MathF.Tau)) > 0.35f) want = Math.Min(want, 7);
        // and for the turn itself
        want = Math.Min(want, MathF.Sqrt(Grip * 0.6f / Math.Max(0.001f, Math.Abs(bend))));
        if (c.Granted && Turn(c.Leg.End, c.Then!.Links[0]) != 0) want = Math.Min(want, c.Crossing ? 7 : MathF.Sqrt(49 + 2 * Brake * Math.Max(0, StopAt(c.Leg, c.HalfL) - c.Along)));
        want = Math.Min(want, Ahead(c, forward, bend, out var wedged));
        // stuck against somebody who stands across: back off a little and try again, not all at the same time
        if (c.Back > 0) c.Back -= StepSeconds;
        else if (c.Still > 8 && (wedged || c.Crossing) && (_steps + c.Id * 37) % 150 == 0) c.Back = 1.5f + c.Id % 3 * 0.5f;
        if (c.Back > 0 && Behind(c)) (want, bend) = (-2, -bend);

        var push = Math.Clamp(want - forward, -Grip * StepSeconds, Engine * StepSeconds);
        var slide = Math.Clamp(-side, -Grip * StepSeconds, Grip * StepSeconds);
        c.NextVx = c.Vx + c.C * push - c.S * slide;
        c.NextVy = c.Vy + c.S * push + c.C * slide;
        c.NextW = c.W + Math.Clamp(forward * bend - c.W, -8 * StepSeconds, 8 * StepSeconds);
    }

    /// <summary>Whether there is room to back off.</summary>
    private bool Behind(Car c)
    {
        foreach (var o in _bodies.Near(c.X, c.Y, c.HalfL + 9))
        {
            if (ReferenceEquals(o, c)) continue;
            float dx = o.X - c.X, dy = o.Y - c.Y, along = -(dx * c.C + dy * c.S);
            float ac = Math.Abs(c.C * o.C + c.S * o.S), sin = Math.Abs(c.C * o.S - c.S * o.C);
            if (along > 0 && Math.Abs(-dx * c.S + dy * c.C) < c.HalfW + sin * o.HalfL + ac * o.HalfW && along - c.HalfL - ac * o.HalfL - sin * o.HalfW < 0.6f) return false;
        }
        return true;
    }

    /// <summary>The speed at which the vehicle can still stop behind whatever is in its way.</summary>
    private float Ahead(Car c, float forward, float bend, out bool wedged)
    {
        wedged = false;
        var limit = float.PositiveInfinity;
        var reach = forward * forward / (2 * Brake) + c.HalfL + 9;
        foreach (var o in _bodies.Near(c.X, c.Y, reach))
        {
            if (ReferenceEquals(o, c)) continue;
            float dx = o.X - c.X, dy = o.Y - c.Y, along = dx * c.C + dy * c.S;
            if (along <= 0 || along > reach + o.HalfL) continue;
            float cos = c.C * o.C + c.S * o.S, ac = Math.Abs(cos), sin = Math.Abs(c.C * o.S - c.S * o.C);
            var across = -dx * c.S + dy * c.C - bend * along * along / 2;
            if (Math.Abs(across) > c.HalfW + sin * o.HalfL + ac * o.HalfW + 0.15f) continue;
            // each sees the other ahead: who is further on goes first
            var its = -(dx * o.C + dy * o.S);
            if (its > 0 && (its > along + 0.05f || its > along - 0.05f && c.Id < o.Id)) continue;
            // two that block each other's way: whoever has waited a while noses through
            if (cos < 0.9f && along < c.HalfL + o.HalfL + 2) wedged = true;
            if (c.Still > 4 && cos < 0.7f)
            {
                limit = Math.Min(limit, 2);
                continue;
            }
            var gap = along - c.HalfL - ac * o.HalfL - sin * o.HalfW - 0.8f;
            var away = Math.Max(0, o.Vx * c.C + o.Vy * c.S);
            limit = Math.Min(limit, gap <= 0 ? away * 0.8f : MathF.Sqrt(away * away + 2 * Brake * 0.8f * gap));
        }
        return limit;
    }
}
