namespace OpenCity.Sim;

/// <summary>A box on the ground: it slides and spins, but does not tip over. Boxes go through one another; only their drivers keep them apart.</summary>
public class RigidBody
{
    public float X, Y, H, C = 1, S, Vx, Vy, W, HalfL, HalfW;
    internal float NextVx, NextVy, NextW;
    internal int Next;
    /// <summary>Off the street, in a building: there is room there for everybody.</summary>
    internal bool Off;
    /// <summary>What it is level with: it can only meet those it shares a bit with (<see cref="RoadNetwork.Planes"/>).</summary>
    internal int Planes = -1;
    /// <summary>
    /// Stands still and would go on standing: it is not moved until its owner wakes it.
    /// </summary>
    internal bool Asleep;
    /// <summary>Has just been put down: whoever sleeps nearby must look again.</summary>
    internal bool Fresh;
    /// <summary>Where it was when it was last seen to move.</summary>
    internal float SeenX, SeenY;

    /// <summary>Whether the two cannot meet: both in buildings, or on roads one above the other.</summary>
    internal bool Apart(RigidBody o) => Off && o.Off || (Planes & o.Planes) == 0;

    public float Forward => Vx * C + Vy * S;

    public void Stand(float x, float y, float heading)
    {
        (X, Y, H, C, S) = (x, y, heading, MathF.Cos(heading), MathF.Sin(heading));
        (Vx, Vy, W) = (0, 0, 0);
    }

    public void Shape(float length, float width) => (HalfL, HalfW) = (length / 2, width / 2);
}

/// <summary>Moves boxes and finds those near a place.</summary>
public sealed class RigidBodies<T> where T : RigidBody
{
    private const float CellSize = 12f;
    /// <summary>Metres a second, or radians, below which a body counts as standing.</summary>
    public const float Still = 1e-3f;
    private const int Side = (int)(Grid.Size * Grid.CellMeters / CellSize) + 3;

    public readonly List<T> All = [];
    private readonly int[] _head = new int[Side * Side];
    private readonly List<int> _used = [];

    public RigidBodies() => Array.Fill(_head, -1);

    private static int At(float v) => Math.Clamp((int)(v / CellSize) + 1, 0, Side - 1);

    /// <summary>Call after bodies were added, removed or moved by hand.</summary>
    public void Index()
    {
        foreach (var c in _used) _head[c] = -1;
        _used.Clear();
        for (var i = 0; i < All.Count; i++) Enter(i);
    }

    public void Add(T b)
    {
        (b.Asleep, b.Fresh) = (false, true);
        All.Add(b);
        Enter(All.Count - 1);
    }

    private void Enter(int i)
    {
        var b = All[i];
        var c = At(b.Y) * Side + At(b.X);
        if (_head[c] < 0) _used.Add(c);
        b.Next = _head[c];
        _head[c] = i;
    }

    /// <summary>Bodies whose middle lies within a square round a point, and some beyond.</summary>
    public Around Near(float x, float y, float reach) => new(this, x - reach, y - reach, x + reach, y + reach);

    /// <summary>The same for the stretch between two points, and <paramref name="aside"/> metres to every side of it.</summary>
    public Around Along(float x, float y, float toX, float toY, float aside) =>
        new(this, Math.Min(x, toX) - aside, Math.Min(y, toY) - aside, Math.Max(x, toX) + aside, Math.Max(y, toY) + aside);

    public struct Around(RigidBodies<T> of, float x0, float y0, float x1, float y1)
    {
        private readonly int _x0 = At(x0), _x1 = At(x1), _y1 = At(y1);
        private int _cx = At(x0) - 1, _cy = At(y0), _i = -1;
        public T Current { get; private set; } = null!;
        public readonly Around GetEnumerator() => this;

        public bool MoveNext()
        {
            while (_i < 0)
            {
                if (++_cx > _x1) { _cx = _x0; _cy++; }
                if (_cy > _y1) return false;
                _i = of._head[_cy * Side + _cx];
            }
            Current = of.All[_i];
            _i = Current.Next;
            return true;
        }
    }

    /// <summary>Moves the bodies by the velocities they have now.</summary>
    public void Step(float dt)
    {
        foreach (var b in All)
        {
            if (b.Asleep)
            {
                if (Math.Abs(b.Vx) + Math.Abs(b.Vy) + Math.Abs(b.W) < Still) continue;
                b.Asleep = false;
            }
            b.X += b.Vx * dt;
            b.Y += b.Vy * dt;
            b.H += b.W * dt;
            (b.C, b.S) = (MathF.Cos(b.H), MathF.Sin(b.H));
        }
        Index();
    }

    /// <summary>
    /// Bodies from which the driving is shared out over the cores. Up to some 900 vehicles handing the work out was measured to cost
    /// more than it saves, and it keeps every core busy that another city could be run on.
    /// </summary>
    public const int Parallel = 2048;

    /// <summary>Whether a box would touch any body here.</summary>
    public bool Free(T box)
    {
        foreach (var o in Near(box.X, box.Y, CellSize))
            if (!ReferenceEquals(o, box) && !o.Apart(box) && Sunk(box, o, out _) > 0) return false;
        return true;
    }

    /// <summary>Pairs that stand in each other by more than a scrape.</summary>
    public int Overlaps(float scrape)
    {
        var n = 0;
        foreach (var b in All)
        foreach (var o in Near(b.X, b.Y, CellSize))
            if (!ReferenceEquals(o, b) && !o.Apart(b) && (o.X < b.X || o.X == b.X && o.Y < b.Y) && Sunk(o, b, out _) > scrape) n++;
        return n;
    }

    /// <summary>How far two boxes stand in each other (negative: apart) along the side where that is least.</summary>
    private static float Sunk(T a, T b, out int axis)
    {
        axis = 0;
        float dx = b.X - a.X, dy = b.Y - a.Y;
        float cos = a.C * b.C + a.S * b.S, sin = a.C * b.S - a.S * b.C, ac = Math.Abs(cos), sn = Math.Abs(sin);
        float al = dx * a.C + dy * a.S, aw = -dx * a.S + dy * a.C, bl = dx * b.C + dy * b.S, bw = -dx * b.S + dy * b.C;
        var depth = a.HalfL + b.HalfL * ac + b.HalfW * sn - Math.Abs(al);
        var d = a.HalfW + b.HalfL * sn + b.HalfW * ac - Math.Abs(aw);
        if (d < depth - 0.005f) (depth, axis) = (d, 1);
        d = b.HalfL + a.HalfL * ac + a.HalfW * sn - Math.Abs(bl);
        if (d < depth - 0.005f) (depth, axis) = (d, 2);
        d = b.HalfW + a.HalfL * sn + a.HalfW * ac - Math.Abs(bw);
        if (d < depth - 0.005f) (depth, axis) = (d, 3);
        return depth;
    }
}
