namespace OpenCity.Sim;

/// <summary>A box on the ground: it slides and spins, but does not tip over.</summary>
public class RigidBody
{
    public float X, Y, H, C = 1, S, Vx, Vy, W, HalfL, HalfW, InvM, InvI;
    internal float NextVx, NextVy, NextW;
    internal int Next, Slot;
    /// <summary>Off the street, in a building: there is room there for everybody.</summary>
    internal bool Off;
    /// <summary>What it is level with: it can only touch those it shares a bit with (<see cref="RoadNetwork.Planes"/>).</summary>
    internal int Planes = -1;
    /// <summary>
    /// Stands still and would go on standing: it is not moved and pairs of sleepers are not looked at, until something
    /// pushes it or its owner wakes it.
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

    public void Shape(float length, float width, float tonnes)
    {
        (HalfL, HalfW, InvM) = (length / 2, width / 2, 1 / tonnes);
        InvI = 12 / (tonnes * (length * length + width * width));
    }
}

/// <summary>Holds solid boxes apart: contacts between them are solved as impulses with friction.</summary>
public sealed class RigidBodies<T> where T : RigidBody
{
    private const float Restitution = 0.12f, Rub = 0.35f, Slop = 0.01f, CellSize = 12f;
    /// <summary>Boxes about to touch are already held apart, so that a fast one does not sink in between two steps.</summary>
    private const float Margin = 1f;
    private const int Iterations = 6;
    /// <summary>Metres a second, or radians, below which a body counts as standing.</summary>
    public const float Still = 1e-3f;
    private const int Side = (int)(Grid.Size * Grid.CellMeters / CellSize) + 3;

    private struct Contact
    {
        public T A, B;
        public float X, Y, Nx, Ny, Depth, Pn, Pt, Bounce;
    }

    public readonly List<T> All = [];
    private readonly List<Contact> _contacts = [];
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

    /// <summary>Whether boxes that touch push each other apart; otherwise they go through one another, and only their drivers keep them apart.</summary>
    public bool Solid { get; set; }

    /// <summary>Moves the bodies by the velocities they have now, solving contacts first where they are solid.</summary>
    public void Step(float dt)
    {
        _contacts.Clear();
        var n = All.Count;
        if (!Solid) { }
        else if (n < Parallel)
            Touching(0, n, _contacts);
        else
        {
            // found side by side, then put together in the order one pass would have found them: the solver depends on it
            var parts = (n + Parallel / 2 - 1) / (Parallel / 2);
            while (_found.Count < parts) _found.Add([]);
            System.Threading.Tasks.Parallel.For(0, parts, k =>
            {
                _found[k].Clear();
                Touching(k * n / parts, (k + 1) * n / parts, _found[k]);
            });
            for (var k = 0; k < parts; k++) _contacts.AddRange(_found[k]);
        }
        Solve(dt);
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
        foreach (var c in _contacts)
        {
            // sides that sank into each other are eased apart
            var push = Math.Max(0, c.Depth - Slop) * 0.3f / (c.A.InvM + c.B.InvM);
            if (push * c.A.InvM > Still * dt) c.A.Asleep = false;
            if (push * c.B.InvM > Still * dt) c.B.Asleep = false;
            c.A.X -= c.Nx * push * c.A.InvM; c.A.Y -= c.Ny * push * c.A.InvM;
            c.B.X += c.Nx * push * c.B.InvM; c.B.Y += c.Ny * push * c.B.InvM;
        }
        Index();
    }

    /// <summary>
    /// Bodies from which the search for contacts, and the driving, is shared out over the cores. Up to some 900 vehicles handing the
    /// work out was measured to cost more than it saves, and it keeps every core busy that another city could be run on.
    /// </summary>
    public const int Parallel = 2048;
    private readonly List<List<Contact>> _found = [];

    private void Touching(int from, int to, List<Contact> into)
    {
        for (var i = from; i < to; i++)
        {
            var b = All[i];
            // two sleepers are left as they lie; a sleeper beside somebody awake is met from that side only
            if (b.Asleep) continue;
            foreach (var o in Near(b.X, b.Y, CellSize))
                if (!ReferenceEquals(o, b) && !o.Apart(b) && (o.Asleep || o.X < b.X || o.X == b.X && o.Y < b.Y)) Collide(o, b, into);
        }
    }

    private readonly List<int> _root = [];
    private readonly Dictionary<int, List<int>> _groups = [];
    private readonly List<List<int>> _batches = [];

    /// <summary>
    /// Contacts that share no body cannot push each other: each heap of bodies that touch is solved on its own, all of them side by side,
    /// each in the order one pass over all contacts would have taken.
    /// </summary>
    private void Solve(float dt)
    {
        if (_contacts.Count < Parallel)
        {
            Solve(dt, null);
            return;
        }
        for (var i = 0; i < All.Count; i++) All[i].Slot = i;
        _root.Clear();
        for (var i = 0; i < All.Count; i++) _root.Add(i);
        foreach (var c in _contacts) _root[Find(c.A.Slot)] = Find(c.B.Slot);
        foreach (var g in _groups.Values) g.Clear();
        for (var i = 0; i < _contacts.Count; i++)
        {
            var r = Find(_contacts[i].A.Slot);
            if (!_groups.TryGetValue(r, out var g)) _groups[r] = g = [];
            g.Add(i);
        }
        // whole heaps into a few batches of about the same size
        var cores = Math.Max(1, Environment.ProcessorCount);
        while (_batches.Count < cores) _batches.Add([]);
        foreach (var b in _batches) b.Clear();
        var share = _contacts.Count / cores + 1;
        var k = 0;
        foreach (var g in _groups.Values)
        {
            if (g.Count == 0) continue;
            _batches[k].AddRange(g);
            if (_batches[k].Count >= share && k < cores - 1) k++;
        }
        System.Threading.Tasks.Parallel.For(0, k + 1, b => Solve(dt, _batches[b]));
        // heaps that came apart leave their roots behind
        if (_groups.Count > 4 * _contacts.Count) _groups.Clear();

        int Find(int i)
        {
            while (_root[i] != i) i = _root[i] = _root[_root[i]];
            return i;
        }
    }

    private void Solve(float dt, List<int>? only)
    {
        var n = only?.Count ?? _contacts.Count;
        for (var j = 0; j < n; j++)
        {
            var i = only?[j] ?? j;
            var c = _contacts[i];
            var (vn, _) = Relative(c);
            c.Bounce = c.Depth < 0 ? c.Depth / dt : vn < -1 ? -Restitution * vn : 0;
            _contacts[i] = c;
        }
        for (var k = 0; k < Iterations; k++)
        for (var j = 0; j < n; j++)
        {
            var i = only?[j] ?? j;
            var c = _contacts[i];
            float ax = c.X - c.A.X, ay = c.Y - c.A.Y, bx = c.X - c.B.X, by = c.Y - c.B.Y;
            var (vn, _) = Relative(c);
            float ra = ax * c.Ny - ay * c.Nx, rb = bx * c.Ny - by * c.Nx;
            var pn = Math.Max(0, c.Pn + (c.Bounce - vn) / (c.A.InvM + c.B.InvM + ra * ra * c.A.InvI + rb * rb * c.B.InvI));
            Push(c, c.Nx, c.Ny, pn - c.Pn);
            c.Pn = pn;
            var (_, vt) = Relative(c);
            float ta = ax * c.Nx + ay * c.Ny, tb = bx * c.Nx + by * c.Ny;
            var pt = Math.Clamp(c.Pt - vt / (c.A.InvM + c.B.InvM + ta * ta * c.A.InvI + tb * tb * c.B.InvI), -Rub * c.Pn, Rub * c.Pn);
            Push(c, -c.Ny, c.Nx, pt - c.Pt);
            c.Pt = pt;
            _contacts[i] = c;
        }
    }

    private static (float n, float t) Relative(in Contact c)
    {
        var vx = c.B.Vx - c.B.W * (c.Y - c.B.Y) - c.A.Vx + c.A.W * (c.Y - c.A.Y);
        var vy = c.B.Vy + c.B.W * (c.X - c.B.X) - c.A.Vy - c.A.W * (c.X - c.A.X);
        return (vx * c.Nx + vy * c.Ny, -vx * c.Ny + vy * c.Nx);
    }

    private static void Push(in Contact c, float nx, float ny, float p)
    {
        c.A.Vx -= nx * p * c.A.InvM; c.A.Vy -= ny * p * c.A.InvM;
        c.A.W -= ((c.X - c.A.X) * ny - (c.Y - c.A.Y) * nx) * p * c.A.InvI;
        c.B.Vx += nx * p * c.B.InvM; c.B.Vy += ny * p * c.B.InvM;
        c.B.W += ((c.X - c.B.X) * ny - (c.Y - c.B.Y) * nx) * p * c.B.InvI;
    }

    /// <summary>Whether a box would touch any body here.</summary>
    public bool Free(T box)
    {
        foreach (var o in Near(box.X, box.Y, CellSize))
            if (!ReferenceEquals(o, box) && !o.Apart(box) && Collide(box, o, null)) return false;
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

    /// <summary>Touching points of two boxes: the side least sunk in, and the corners of the other box behind it.</summary>
    private static bool Collide(T a, T b, List<Contact>? into)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y, r = a.HalfL + a.HalfW + b.HalfL + b.HalfW + Margin;
        if (dx * dx + dy * dy > r * r) return false;
        var depth = Sunk(a, b, out var axis);
        if (into is null) return depth > 0;
        if (depth <= -Margin) return false;
        // normal from a to b, and the box whose side it stands on
        var (face, other) = axis < 2 ? (a, b) : (b, a);
        float nx = (axis & 1) == 0 ? face.C : -face.S, ny = (axis & 1) == 0 ? face.S : face.C;
        if (nx * (other.X - face.X) + ny * (other.Y - face.Y) < 0) (nx, ny) = (-nx, -ny);
        float half = (axis & 1) == 0 ? face.HalfL : face.HalfW, wide = (axis & 1) == 0 ? face.HalfW : face.HalfL;
        // the side of the other box that faces this one, cut to the width of the touched side
        float on = -(nx * other.C + ny * other.S), os = -(-nx * other.S + ny * other.C);
        float ex, ey, tx, ty, hw;
        if (Math.Abs(on) > Math.Abs(os)) { var q = on > 0 ? other.HalfL : -other.HalfL; (ex, ey, tx, ty, hw) = (other.X + other.C * q, other.Y + other.S * q, -other.S, other.C, other.HalfW); }
        else { var q = os > 0 ? other.HalfW : -other.HalfW; (ex, ey, tx, ty, hw) = (other.X - other.S * q, other.Y + other.C * q, other.C, other.S, other.HalfL); }
        float sx = -ny, sy = nx, mid = (ex - face.X) * sx + (ey - face.Y) * sy, run = tx * sx + ty * sy;
        float lo = -hw, hi = hw;
        if (Math.Abs(run) > 1e-4f)
        {
            float p = (-wide - mid) / run, q = (wide - mid) / run;
            (lo, hi) = (Math.Max(lo, Math.Min(p, q)), Math.Min(hi, Math.Max(p, q)));
        }
        if (lo > hi) lo = hi = Math.Clamp((lo + hi) / 2, -hw, hw);
        float sign = axis < 2 ? 1 : -1;
        for (var k = 0; k < 2; k++)
        {
            var t = k == 0 ? lo : hi;
            float x = ex + tx * t, y = ey + ty * t, d = half - ((x - face.X) * nx + (y - face.Y) * ny);
            if (d <= -Margin) continue;
            into.Add(new Contact { A = a, B = b, X = x, Y = y, Nx = nx * sign, Ny = ny * sign, Depth = d });
            if (hi - lo < 0.05f) break;
        }
        return depth > 0;
    }
}
