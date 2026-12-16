namespace OpenCity.Sim;

/// <summary>
/// What is seen on the road. The traffic model stays the source of every figure; of its vehicles a few are stood in for
/// by rigid bodies, which have mass, tyres and hard sides and drive after the vehicle they stand for. They never feed back.
/// Flat: bodies slide and spin, but do not tip over. All speeds are in the traffic model's own (physics) seconds.
/// </summary>
public sealed class RigidTraffic
{
    private const float StepMax = 1 / 30f, Grip = 8f, Brake = 6f, Engine = 5f, TopSpeed = 32f;
    private const float Restitution = 0.12f, Rub = 0.35f, Slop = 0.01f;
    private const int Iterations = 6, StepsMost = 7;
    /// <summary>Boxes about to touch are already held apart, so that a fast one does not sink in between two steps.</summary>
    private const float Margin = 0.4f;
    private const float QueueSpeed = 7f;
    private const float CellSize = 12f;
    private const int Side = (int)(Grid.Size * Grid.CellMeters / CellSize) + 3;
    /// <summary>A body this far behind its vehicle, or held up for this long, is taken to it.</summary>
    private const float LostMetres = 70f, StuckSeconds = 60f;

    private sealed class Body
    {
        public VehicleView View;
        public float X, Y, H, C, S, Vx, Vy, W, HalfL, HalfW, InvM, InvI, Stuck, Gone, Left, NextVx, NextVy, NextW;
        public long Seen;
        public int Next;
        public readonly List<(float x, float y)> Trail = [];
    }

    private struct Contact
    {
        public Body A, B;
        public float X, Y, Nx, Ny, Depth, Pn, Pt, Bounce;
    }

    private readonly Dictionary<long, Body> _byKey = [];
    private readonly List<Body> _bodies = [];
    private readonly List<Contact> _contacts = [];
    private readonly int[] _head = new int[Side * Side];
    private readonly List<int> _used = [];
    private readonly List<VehicleView> _far = [];
    private readonly List<Body> _dummies = [];
    private double _last = double.NaN;
    private long _stamp;

    public RigidTraffic() => Array.Fill(_head, -1);

    /// <summary>Share of the cars and lorries that has a body: on an empty road, and in a standstill. Buses and the services are always all there.</summary>
    public const float ShareFree = 0.1f, ShareJam = 0.2f;

    public static float LengthOf(byte kind) => kind switch { SimWorld.KindBus => 11f, SimWorld.KindTruck or SimWorld.KindGarbage or SimWorld.KindFireEngine => 6.6f, SimWorld.KindAmbulance => 5.4f, _ => 4.4f };
    public static float WidthOf(byte kind) => kind switch { SimWorld.KindBus or SimWorld.KindTruck or SimWorld.KindGarbage or SimWorld.KindFireEngine => 2.5f, _ => 1.8f };
    public int Bodies => _bodies.Count;
    /// <summary>Since the start: pairs found touching, summed over steps, and bodies that had to be taken to their vehicle.</summary>
    public long Touches { get; private set; }
    public long Towed { get; private set; }
    /// <summary>Bodies waiting for a free place to appear.</summary>
    public int Waiting { get; private set; }

    /// <summary>Whether a vehicle gets a body. One that has it keeps it when the jam dissolves, so nobody vanishes on the way.</summary>
    private static bool Shown(in VehicleView v, bool already) =>
        v.Kind is not (SimWorld.KindCar or SimWorld.KindTruck or SimWorld.KindVisitor)
        || ((uint)v.Id * 2654435761u >> 12) % 1000 < 1000 * (already ? ShareJam : ShareFree + (ShareJam - ShareFree) * v.Jam);

    public void Clear()
    {
        _byKey.Clear();
        _bodies.Clear();
        _last = double.NaN;
    }

    /// <summary>Moves the bodies on to the moment <paramref name="now"/> and lists everything to draw. Beyond the reach round the focus vehicles are drawn where the model has them.</summary>
    public void Update(List<VehicleView> views, double now, float focusX, float focusZ, float reach, List<VehicleView> output)
    {
        var dt = now - _last;
        // another city, or time was skipped
        if (!(dt >= 0 && dt < 4)) Clear();
        if (double.IsNaN(_last)) dt = 0;
        _last = now;
        _stamp++;
        Waiting = 0;
        _far.Clear();
        output.Clear();
        Index();
        foreach (var v in views)
        {
            var key = (long)v.Kind << 32 | (uint)v.Id;
            var known = _byKey.TryGetValue(key, out var b);
            if (!Shown(v, known)) continue;
            float dx = v.X - focusX, dz = v.Z - focusZ;
            if (dx * dx + dz * dz > reach * reach)
            {
                _far.Add(v);
                continue;
            }
            if (known)
            {
                b!.Seen = _stamp;
                b.View = v;
                var (lx, ly) = b.Trail[^1];
                var gone = Far(lx, ly, v.X, v.Z);
                if (gone > 0.05f) b.Trail.Add((v.X, v.Z));
                if ((gone > 60 || b.Left > LostMetres || b.Stuck > StuckSeconds) && Free(v, b))
                {
                    if (gone <= 60) Towed++;
                    Put(b, v);
                }
            }
            else if (Free(v, null)) Add(key, v);
            else Waiting++;
        }
        for (var i = _bodies.Count - 1; i >= 0; i--)
        {
            var b = _bodies[i];
            if (b.Seen == _stamp) { b.Gone = 0; continue; }
            // the trip is over: drive the last metres all the same
            b.Gone += (float)dt;
            if (b.Left > 1 && b.Gone < 4) continue;
            _byKey.Remove((long)b.View.Kind << 32 | (uint)b.View.Id);
            _bodies.RemoveAt(i);
        }
        // when time runs faster the steps grow longer rather than more
        var n = Math.Min(StepsMost, (int)Math.Ceiling(dt / StepMax - 1e-6));
        for (var i = 0; i < n; i++) Step((float)(dt / n));
        foreach (var b in _bodies)
            output.Add(b.View with { X = b.X, Z = b.Y, Heading = b.H, Speed = MathF.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy) });
        Distant(output);
    }

    /// <summary>Vehicles out of reach are drawn where the model has them, each only where nobody is drawn yet.</summary>
    private void Distant(List<VehicleView> output)
    {
        Index();
        var real = _bodies.Count;
        foreach (var v in _far)
        {
            if (!Free(v, null)) continue;
            output.Add(v);
            var n = _bodies.Count - real;
            if (n == _dummies.Count) _dummies.Add(new Body());
            var d = _dummies[n];
            (d.X, d.Y, d.C, d.S, d.HalfL, d.HalfW) = (v.X, v.Z, MathF.Cos(v.Heading), MathF.Sin(v.Heading), LengthOf(v.Kind) / 2, WidthOf(v.Kind) / 2);
            _bodies.Add(d);
            Enter(_bodies.Count - 1);
        }
        _bodies.RemoveRange(real, _bodies.Count - real);
    }

    private void Add(long key, in VehicleView v)
    {
        float l = LengthOf(v.Kind), w = WidthOf(v.Kind);
        // a car weighs 1.4 t, a lorry 8, a bus 13
        var m = v.Kind switch { SimWorld.KindBus => 13f, SimWorld.KindTruck or SimWorld.KindGarbage or SimWorld.KindFireEngine => 8f, SimWorld.KindAmbulance => 3f, _ => 1.4f };
        var b = new Body { HalfL = l / 2, HalfW = w / 2, InvM = 1 / m, InvI = 12 / (m * (l * l + w * w)), Seen = _stamp };
        Put(b, v);
        _byKey[key] = b;
        _bodies.Add(b);
        Enter(_bodies.Count - 1);
    }

    private static void Put(Body b, in VehicleView v)
    {
        b.View = v;
        (b.X, b.Y, b.H) = (v.X, v.Z, v.Heading);
        (b.C, b.S) = (MathF.Cos(b.H), MathF.Sin(b.H));
        (b.Vx, b.Vy, b.W) = (b.C * v.Speed, b.S * v.Speed, 0);
        (b.Stuck, b.Left) = (0, 0);
        b.Trail.Clear();
        b.Trail.Add((v.X, v.Z));
    }

    private void Step(float dt)
    {
        Index();
        // every driver looks at the same moment, whatever the order
        if (_bodies.Count > 64) Parallel.For(0, _bodies.Count, i => Drive(_bodies[i], dt));
        else foreach (var b in _bodies) Drive(b, dt);
        foreach (var b in _bodies) (b.Vx, b.Vy, b.W) = (b.NextVx, b.NextVy, b.NextW);
        _contacts.Clear();
        Pairs((a, b) => { if (Collide(a, b, _contacts)) Touches++; });
        Solve(dt);
        foreach (var b in _bodies)
        {
            b.X += b.Vx * dt;
            b.Y += b.Vy * dt;
            b.H += b.W * dt;
            (b.C, b.S) = (MathF.Cos(b.H), MathF.Sin(b.H));
        }
        foreach (var c in _contacts)
        {
            // sides that sank into each other are eased apart
            var push = Math.Max(0, c.Depth - Slop) * 0.3f / (c.A.InvM + c.B.InvM);
            c.A.X -= c.Nx * push * c.A.InvM; c.A.Y -= c.Ny * push * c.A.InvM;
            c.B.X += c.Nx * push * c.B.InvM; c.B.Y += c.Ny * push * c.B.InvM;
        }
    }

    /// <summary>The driver: follows the way the vehicle took, and brakes for bends and for whatever stands ahead. Only the tyres move the body.</summary>
    private void Drive(Body b, float dt)
    {
        var trail = b.Trail;
        while (trail.Count > 1)
        {
            float ax = trail[1].x - trail[0].x, ay = trail[1].y - trail[0].y;
            if ((b.X - trail[0].x) * ax + (b.Y - trail[0].y) * ay < ax * ax + ay * ay) break;
            trail.RemoveAt(0);
        }
        float forward = b.Vx * b.C + b.Vy * b.S, side = -b.Vx * b.S + b.Vy * b.C;
        var look = Math.Clamp(2.5f + 0.35f * forward, 3f, 9f);
        // way left to the vehicle, and the point on it to steer for
        float left = 0, px = 0, py = 0, at = 0;
        if (trail.Count > 1)
        {
            float ax = trail[1].x - trail[0].x, ay = trail[1].y - trail[0].y, l2 = ax * ax + ay * ay;
            var t = Math.Max(0, ((b.X - trail[0].x) * ax + (b.Y - trail[0].y) * ay) / l2);
            at = -t * MathF.Sqrt(l2);
        }
        var found = false;
        for (var i = 1; i < trail.Count; i++)
        {
            var l = Far(trail[i - 1].x, trail[i - 1].y, trail[i].x, trail[i].y);
            if (!found && at + l >= look)
            {
                var t = (look - at) / l;
                (px, py) = (trail[i - 1].x + (trail[i].x - trail[i - 1].x) * t, trail[i - 1].y + (trail[i].y - trail[i - 1].y) * t);
                found = true;
            }
            at += l;
        }
        if (trail.Count > 1) left = Math.Max(0, at);
        else left = Math.Max(0, (trail[0].x - b.X) * b.C + (trail[0].y - b.Y) * b.S);
        // having closed up in a queue ahead of its vehicle is not being lost, unless it is off to the side
        float endC = MathF.Cos(b.View.Heading), endS = MathF.Sin(b.View.Heading), ex = b.X - trail[^1].x, ey = b.Y - trail[^1].y;
        var past = ex * endC + ey * endS;
        b.Left = Math.Max(left, past > 0 ? Math.Abs(ey * endC - ex * endS) : MathF.Sqrt(ex * ex + ey * ey));
        if (!found)
        {
            // beyond the end of the way go straight on, also when already past it
            var over = Math.Max(look - left, past + look);
            (px, py) = (trail[^1].x + endC * over, trail[^1].y + endS * over);
        }
        float dx = px - b.X, dy = py - b.Y, d2 = Math.Max(1, dx * dx + dy * dy);
        var tightest = 1 / (b.HalfL * 1.6f + 1.5f);
        var bend = Math.Clamp(2 * (-dx * b.S + dy * b.C) / d2, -tightest, tightest);
        if (dx * b.C + dy * b.S < 0) bend = bend < 0 ? -tightest : tightest;

        var want = Math.Min(TopSpeed, Math.Min(left * 2, MathF.Sqrt(2 * Brake * left)));
        want = Math.Min(want, MathF.Sqrt(Grip * 0.7f / Math.Max(0.001f, Math.Abs(bend))));
        // its vehicle stands in a queue most of which is not drawn: close up to the stop line or to the body in front
        if (b.View.Speed < 1 && b.View.Run > 0)
        {
            var closing = Math.Max(0, b.View.Run - Math.Max(0, past) - b.HalfL + 0.8f) + left;
            want = Math.Max(want, Math.Min(QueueSpeed, Math.Min(closing, MathF.Sqrt(2 * Brake * closing))));
            want = Math.Min(want, MathF.Sqrt(Grip * 0.7f / Math.Max(0.001f, Math.Abs(bend))));
        }
        want = Math.Min(want, Ahead(b, forward, bend));
        b.Stuck = left > 6 && forward < 0.3f ? b.Stuck + dt : Math.Max(0, b.Stuck - 2 * dt);

        var push = Math.Clamp(want - forward, -Grip * dt, Engine * dt);
        var slide = Math.Clamp(-side, -Grip * dt, Grip * dt);
        b.NextVx = b.Vx + b.C * push - b.S * slide;
        b.NextVy = b.Vy + b.S * push + b.C * slide;
        // tyres turn the body as it rolls, and stop it spinning
        b.NextW = b.W + Math.Clamp(forward * bend - b.W, -8 * dt, 8 * dt);
    }

    /// <summary>The speed at which the body can still stop behind whatever is in its way.</summary>
    private float Ahead(Body b, float forward, float bend)
    {
        var limit = float.PositiveInfinity;
        var reach = forward * forward / (2 * Brake) + b.HalfL + 9;
        int x0 = At(b.X - reach), x1 = At(b.X + reach), y0 = At(b.Y - reach), y1 = At(b.Y + reach);
        for (var cy = y0; cy <= y1; cy++)
        for (var cx = x0; cx <= x1; cx++)
        for (var i = _head[cy * Side + cx]; i >= 0; i = _bodies[i].Next)
        {
            var o = _bodies[i];
            if (ReferenceEquals(o, b)) continue;
            float dx = o.X - b.X, dy = o.Y - b.Y, along = dx * b.C + dy * b.S;
            if (along <= 0 || along > reach + o.HalfL) continue;
            float cos = Math.Abs(b.C * o.C + b.S * o.S), sin = Math.Abs(b.C * o.S - b.S * o.C);
            var across = -dx * b.S + dy * b.C - bend * along * along / 2;
            if (Math.Abs(across) > b.HalfW + sin * o.HalfL + cos * o.HalfW + 0.15f) continue;
            // two that block each other's way: whoever has waited a while noses through
            if (b.Stuck > 4 && b.C * o.C + b.S * o.S < 0.7f)
            {
                limit = Math.Min(limit, 2.5f);
                continue;
            }
            var gap = along - b.HalfL - cos * o.HalfL - sin * o.HalfW - 0.8f;
            var away = Math.Max(0, o.Vx * b.C + o.Vy * b.S);
            limit = Math.Min(limit, gap <= 0 ? away * 0.8f : MathF.Sqrt(away * away + 2 * Brake * 0.8f * gap));
        }
        return limit;
    }

    private void Solve(float dt)
    {
        for (var i = 0; i < _contacts.Count; i++)
        {
            var c = _contacts[i];
            var (vn, _) = Relative(c);
            c.Bounce = c.Depth < 0 ? c.Depth / dt : vn < -1 ? -Restitution * vn : 0;
            _contacts[i] = c;
        }
        for (var k = 0; k < Iterations; k++)
        for (var i = 0; i < _contacts.Count; i++)
        {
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

    /// <summary>Touching points of two boxes: the side least sunk in, and the corners of the other box behind it.</summary>
    private static bool Collide(Body a, Body b, List<Contact>? into)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y, r = a.HalfL + a.HalfW + b.HalfL + b.HalfW;
        if (dx * dx + dy * dy > r * r) return false;
        float cos = a.C * b.C + a.S * b.S, sin = a.C * b.S - a.S * b.C, ac = Math.Abs(cos), sn = Math.Abs(sin);
        float al = dx * a.C + dy * a.S, aw = -dx * a.S + dy * a.C, bl = dx * b.C + dy * b.S, bw = -dx * b.S + dy * b.C;
        var depth = a.HalfL + b.HalfL * ac + b.HalfW * sn - Math.Abs(al);
        var axis = 0;
        void Try(float d, int k) { if (d < depth - 0.005f) { depth = d; axis = k; } }
        Try(a.HalfW + b.HalfL * sn + b.HalfW * ac - Math.Abs(aw), 1);
        Try(b.HalfL + a.HalfL * ac + a.HalfW * sn - Math.Abs(bl), 2);
        Try(b.HalfW + a.HalfL * sn + a.HalfW * ac - Math.Abs(bw), 3);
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

    // ---- who is near whom ----

    private static int At(float v) => Math.Clamp((int)(v / CellSize) + 1, 0, Side - 1);

    private void Index()
    {
        foreach (var c in _used) _head[c] = -1;
        _used.Clear();
        for (var i = 0; i < _bodies.Count; i++) Enter(i);
    }

    private void Enter(int i)
    {
        var b = _bodies[i];
        var c = At(b.Y) * Side + At(b.X);
        if (_head[c] < 0) _used.Add(c);
        b.Next = _head[c];
        _head[c] = i;
    }

    private void Pairs(Action<Body, Body> each)
    {
        for (var i = 0; i < _bodies.Count; i++)
        {
            var b = _bodies[i];
            int cx = At(b.X), cy = At(b.Y);
            for (var y = Math.Max(0, cy - 1); y <= Math.Min(Side - 1, cy + 1); y++)
            for (var x = Math.Max(0, cx - 1); x <= Math.Min(Side - 1, cx + 1); x++)
            for (var j = _head[y * Side + x]; j >= 0; j = _bodies[j].Next)
                if (j < i) each(_bodies[j], b);
        }
    }

    private readonly Body _probe = new();

    /// <summary>Whether a vehicle could stand where the model has it without touching anyone.</summary>
    private bool Free(in VehicleView v, Body? self)
    {
        var p = _probe;
        (p.X, p.Y, p.C, p.S) = (v.X, v.Z, MathF.Cos(v.Heading), MathF.Sin(v.Heading));
        (p.HalfL, p.HalfW) = (LengthOf(v.Kind) / 2 + 0.3f, WidthOf(v.Kind) / 2 + 0.1f);
        int cx = At(p.X), cy = At(p.Y);
        for (var y = Math.Max(0, cy - 1); y <= Math.Min(Side - 1, cy + 1); y++)
        for (var x = Math.Max(0, cx - 1); x <= Math.Min(Side - 1, cx + 1); x++)
        for (var j = _head[y * Side + x]; j >= 0; j = _bodies[j].Next)
            if (!ReferenceEquals(_bodies[j], self) && Collide(p, _bodies[j], null)) return false;
        return true;
    }

    private static float Far(float ax, float ay, float bx, float by) => MathF.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

    /// <summary>How many of the vehicles stand in another by more than a scrape.</summary>
    public static int Overlapping(List<VehicleView> views, float scrape = 0.1f)
    {
        var boxes = views.Select(v => new Body { X = v.X, Y = v.Z, C = MathF.Cos(v.Heading), S = MathF.Sin(v.Heading), HalfL = LengthOf(v.Kind) / 2 - scrape / 2, HalfW = WidthOf(v.Kind) / 2 - scrape / 2 }).ToList();
        var cells = boxes.Select((b, i) => (b, i)).ToLookup(p => (At(p.b.X), At(p.b.Y)));
        return boxes.Where((b, i) =>
        {
            int cx = At(b.X), cy = At(b.Y);
            for (var y = cy - 1; y <= cy + 1; y++)
            for (var x = cx - 1; x <= cx + 1; x++)
                foreach (var (o, j) in cells[(x, y)])
                    if (i != j && Collide(b, o, null)) return true;
            return false;
        }).Count();
    }
}
