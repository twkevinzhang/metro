using System;
using System.Collections.Generic;
using Godot;

namespace OpenCity.Game;

/// <summary>
/// The vehicles on the road, nose toward +X, wheels on the ground at y 0. Every part is made of one of a few materials
/// (<see cref="Mat"/>), kept in the vertex colour's alpha while building and handed to the shader as UV.x;
/// the instance colour paints the parts made of <see cref="Mat.Paint"/>.
/// Each has a plain twin with the same outline for seeing from afar.
/// </summary>
public static class VehicleModels
{
    public enum Mat { Paint, Glass, Tyre, Rim, Trim, White, Silver, HeadLight, TailLight, Amber, Blue, Red, Sign, Cabin, Green, Navy, Plate }

    /// <summary>One slice across a body: height of sill, shoulder and top edge, with half the width at each.</summary>
    private readonly record struct Slice(float X, float Y0, float Y1, float Y2, float W0, float W1, float W2);

    private static MeshKit _k = new();
    private static bool _far, _dark;

    private static Color M(Mat m, float shade = 1) => new(shade, shade, shade, (int)m / 32f);

    public static ArrayMesh Build(Action model, bool far, Material material)
    {
        _k = new MeshKit();
        _far = far;
        model();
        var kinds = new Vector2[_k.V.Count];
        for (var i = 0; i < kinds.Length; i++)
        {
            var c = _k.C[i];
            var kind = (Mat)Mathf.RoundToInt(c.A * 32);
            if (_dark) kind = kind switch { Mat.HeadLight => Mat.Silver, Mat.TailLight or Mat.Amber => Mat.Trim, _ => kind };
            kinds[i] = new Vector2((int)kind, 0);
            _k.C[i] = new Color(c.R, c.G, c.B);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _k.V.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = _k.N.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _k.C.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = kinds;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

    /// <summary>The same model as it stands parked: plain, and with its lights off.</summary>
    public static ArrayMesh BuildParked(Action model, Material material)
    {
        _dark = true;
        var mesh = Build(model, far: true, material);
        _dark = false;
        return mesh;
    }

    /// <summary>The same model as part of a building lot, in that kit's own materials.</summary>
    public static void AddTo(MeshKit kit, Action model, Func<Mat, Color> paint)
    {
        _k = new MeshKit();
        _far = false;
        model();
        for (var i = 0; i < _k.V.Count; i++)
        {
            var c = _k.C[i];
            var to = paint((Mat)Mathf.RoundToInt(c.A * 32));
            kit.V.Add(_k.V[i]);
            kit.N.Add(_k.N[i]);
            kit.C.Add(new Color(to.R * c.R, to.G * c.G, to.B * c.B, to.A));
        }
    }

    // ---------------------------------------------------------------- parts

    private static void Box(float x0, float y0, float z0, float x1, float y1, float z1, Mat m, float shade = 1) =>
        _k.Box(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1), M(m, shade), bottom: true);

    /// <summary>The same part on both sides of the vehicle.</summary>
    private static void Pair(float x0, float y0, float z0, float x1, float y1, float z1, Mat m, float shade = 1)
    {
        Box(x0, y0, z0, x1, y1, z1, m, shade);
        Box(x0, y0, -z1, x1, y1, -z0, m, shade);
    }

    /// <summary>A skin stretched over slices from tail to nose.</summary>
    private static void Hull(Mat m, params Slice[] s)
    {
        static Vector3[] Ring(Slice a) =>
        [
            new(a.X, a.Y0, -a.W0), new(a.X, a.Y1, -a.W1), new(a.X, a.Y2, -a.W2),
            new(a.X, a.Y2, a.W2), new(a.X, a.Y1, a.W1), new(a.X, a.Y0, a.W0),
        ];
        var c = M(m);
        for (var i = 0; i + 1 < s.Length; i++)
        {
            Vector3[] p = Ring(s[i]), q = Ring(s[i + 1]);
            var mid = new Vector3((s[i].X + s[i + 1].X) / 2, (s[i].Y0 + s[i].Y2) / 2, 0);
            for (var j = 0; j < 5; j++) _k.QuadAuto(p[j], q[j], q[j + 1], p[j + 1], (p[j] + q[j + 1]) / 2 - mid, c);
        }
        foreach (var (end, n) in new[] { (Ring(s[0]), Vector3.Left), (Ring(s[^1]), Vector3.Right) })
        {
            _k.Quad(end[0], end[1], end[4], end[5], n, c);
            _k.Quad(end[1], end[2], end[3], end[4], n, c);
        }
    }

    /// <summary>A cabin of glass: base and roof rectangles, body-coloured pillars at the given places (share of the length) and roof.</summary>
    private static void Cabin(float b0, float b1, float t0, float t1, float y0, float y1, float wb, float wt, Mat roof, params float[] pillars)
    {
        Vector3 P(float t, float h, float side, float off = 0) =>
            new(Mathf.Lerp(Mathf.Lerp(b0, b1, t), Mathf.Lerp(t0, t1, t), h), Mathf.Lerp(y0, y1, h), side * (Mathf.Lerp(wb, wt, h) + off));
        var glass = M(Mat.Glass);
        foreach (var side in new[] { -1f, 1f }) _k.QuadAuto(P(0, 0, side), P(1, 0, side), P(1, 1, side), P(0, 1, side), new Vector3(0, 0, side), glass);
        _k.QuadAuto(P(1, 0, -1), P(1, 0, 1), P(1, 1, 1), P(1, 1, -1), Vector3.Right, glass);
        _k.QuadAuto(P(0, 0, -1), P(0, 0, 1), P(0, 1, 1), P(0, 1, -1), Vector3.Left, glass);
        _k.Box(new Vector3(t0 - 0.03f, y1 - 0.02f, -wt - 0.02f), new Vector3(t1 + 0.03f, y1 + 0.05f, wt + 0.02f), M(roof));
        if (_far) return;
        var half = 0.055f / Mathf.Max(0.1f, b1 - b0);
        foreach (var t in pillars)
            foreach (var side in new[] { -1f, 1f })
            {
                float a = Mathf.Max(0, t - half), z = Mathf.Min(1, t + half);
                _k.QuadAuto(P(a, 0, side, 0.012f), P(z, 0, side, 0.012f), P(z, 1, side, 0.012f), P(a, 1, side, 0.012f), new Vector3(0, 0, side), M(roof));
            }
    }

    private static void Wheels(float r, float w, float track, params float[] xs)
    {
        if (_far)
        {
            foreach (var x in xs) Box(x - r * 0.8f, 0, -track, x + r * 0.8f, r * 1.7f, track, Mat.Tyre);
            return;
        }
        const int n = 12;
        foreach (var x in xs)
            foreach (var side in new[] { -1f, 1f })
            {
                // the dark of the wheel arch, the tyre, the rim
                Disc(x, r, side * (track - 0.035f), r * 1.22f, side, n, Mat.Trim);
                _k.Tube(new Vector3(x, r, side * (track - w)), new Vector3(x, r, side * track), r, n, M(Mat.Tyre));
                Disc(x, r, side * (track + 0.006f), r * 0.6f, side, n, Mat.Rim);
                Disc(x, r, side * (track + 0.012f), r * 0.22f, side, 6, Mat.Trim);
            }
    }

    private static void Disc(float x, float y, float z, float r, float side, int n, Mat m)
    {
        var c = new Vector3(x, y, z);
        for (var i = 0; i < n; i++)
        {
            float a = Mathf.Tau * i / n, b = Mathf.Tau * (i + 1) / n;
            _k.Tri(c, c + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * r, c + new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0) * r, new Vector3(0, 0, side), M(m));
        }
    }

    /// <summary>Head and tail lights, bumpers and plates of a car whose body ends at +-<paramref name="half"/>.</summary>
    private static void Ends(float half, float y, float w)
    {
        Pair(half - 0.16f, y, w - 0.34f, half + 0.015f, y + 0.13f, w, Mat.HeadLight);
        Pair(-half - 0.015f, y + 0.08f, w - 0.28f, -half + 0.14f, y + 0.24f, w + 0.01f, Mat.TailLight);
        if (_far) return;
        Box(half - 0.1f, y - 0.02f, -w + 0.4f, half + 0.01f, y + 0.1f, w - 0.4f, Mat.Trim);
        Box(half - 0.2f, 0.26f, -w + 0.08f, half + 0.03f, 0.4f, w - 0.08f, Mat.Trim);
        Box(-half - 0.03f, 0.28f, -w + 0.08f, -half + 0.2f, 0.44f, w - 0.08f, Mat.Trim);
        Box(-half - 0.02f, y - 0.02f, -0.24f, -half + 0.05f, y + 0.1f, 0.24f, Mat.Plate);
        Box(half, 0.42f, -0.22f, half + 0.035f, 0.52f, 0.22f, Mat.Plate);
    }

    private static void Doors(float w, float y0, float y1, params float[] xs)
    {
        if (_far) return;
        foreach (var x in xs)
        {
            Pair(x - 0.012f, y0, w - 0.03f, x + 0.012f, y1, w + 0.006f, Mat.Trim);
            Pair(x + 0.08f, y1 - 0.1f, w - 0.02f, x + 0.26f, y1 - 0.065f, w + 0.02f, Mat.Trim);
        }
    }

    private static void Mirrors(float x, float y, float w) { if (!_far) Pair(x, y, w - 0.02f, x + 0.12f, y + 0.12f, w + 0.14f, Mat.Trim); }

    // ---------------------------------------------------------------- cars

    private static void CarBody(float hood, float deck) => Hull(Mat.Paint,
        new(-2.2f, 0.36f, 0.6f, deck - 0.12f, 0.76f, 0.83f, 0.72f),
        new(-1.98f, 0.27f, 0.68f, deck, 0.84f, 0.9f, 0.8f),
        new(-1.0f, 0.25f, 0.72f, 0.97f, 0.86f, 0.91f, 0.84f),
        new(0.95f, 0.25f, 0.71f, 0.96f, 0.86f, 0.91f, 0.84f),
        new(1.95f, 0.27f, 0.64f, hood, 0.83f, 0.89f, 0.76f),
        new(2.2f, 0.34f, 0.55f, hood - 0.14f, 0.74f, 0.81f, 0.66f));

    public static void Sedan()
    {
        CarBody(0.83f, 0.93f);
        Cabin(-1.62f, 1.08f, -0.98f, 0.32f, 0.95f, 1.42f, 0.8f, 0.64f, Mat.Paint, 0.02f, 0.2f, 0.52f, 0.98f);
        Wheels(0.33f, 0.2f, 0.9f, -1.32f, 1.36f);
        Doors(0.905f, 0.34f, 0.9f, -0.95f, -0.1f, 0.85f);
        Ends(2.2f, 0.56f, 0.8f);
        Mirrors(0.72f, 0.96f, 0.84f);
    }

    public static void Hatch()
    {
        CarBody(0.86f, 0.98f);
        Cabin(-2.02f, 1.12f, -1.68f, 0.34f, 0.95f, 1.5f, 0.81f, 0.66f, Mat.Paint, 0.02f, 0.3f, 0.6f, 0.98f);
        Wheels(0.34f, 0.2f, 0.9f, -1.36f, 1.36f);
        Doors(0.905f, 0.34f, 0.9f, -0.85f, 0.0f, 0.88f);
        Ends(2.2f, 0.58f, 0.8f);
        Mirrors(0.74f, 0.98f, 0.84f);
        if (!_far) Box(-1.86f, 1.5f, -0.6f, -1.6f, 1.56f, 0.6f, Mat.Paint);
    }

    public static void Suv()
    {
        Hull(Mat.Paint,
            new(-2.2f, 0.44f, 0.78f, 1.04f, 0.78f, 0.86f, 0.78f),
            new(-2.0f, 0.36f, 0.82f, 1.14f, 0.86f, 0.92f, 0.84f),
            new(0.95f, 0.34f, 0.84f, 1.14f, 0.87f, 0.92f, 0.86f),
            new(1.95f, 0.36f, 0.8f, 1.04f, 0.85f, 0.9f, 0.8f),
            new(2.2f, 0.44f, 0.72f, 0.92f, 0.77f, 0.84f, 0.72f));
        Cabin(-2.06f, 1.12f, -1.82f, 0.46f, 1.12f, 1.7f, 0.83f, 0.71f, Mat.Paint, 0.02f, 0.28f, 0.6f, 0.98f);
        Wheels(0.39f, 0.22f, 0.92f, -1.34f, 1.36f);
        Doors(0.915f, 0.44f, 1.06f, -0.85f, 0.02f, 0.9f);
        Ends(2.2f, 0.72f, 0.8f);
        Mirrors(0.78f, 1.14f, 0.86f);
        if (_far) return;
        Pair(-1.7f, 1.76f, 0.56f, 0.3f, 1.8f, 0.61f, Mat.Silver);
        Pair(-1.9f, 0.34f, 0.86f, 1.9f, 0.44f, 0.925f, Mat.Trim);
    }

    public static void Police()
    {
        Sedan();
        Pair(-0.95f, 0.46f, 0.88f, 0.85f, 0.86f, 0.922f, Mat.White);
        Box(-0.5f, 1.46f, -0.56f, -0.2f, 1.6f, -0.02f, Mat.Red);
        Box(-0.5f, 1.46f, 0.02f, -0.2f, 1.6f, 0.56f, Mat.Blue);
    }

    // ---------------------------------------------------------------- trucks: cab from x 1.5 to 3.3

    private static void Chassis(float back)
    {
        Box(back + 0.05f, 0.55f, -0.42f, 3.0f, 0.82f, 0.42f, Mat.Trim);
        Wheels(0.47f, 0.34f, 1.18f, 2.35f, -1.3f, -2.3f);
        if (_far) return;
        // fuel tank, side guards, mud flaps and the rear bumper with its lights
        _k.Tube(new Vector3(0.35f, 0.6f, 0.95f), new Vector3(1.35f, 0.6f, 0.95f), 0.24f, 10, M(Mat.Silver));
        Box(0.35f, 0.42f, -1.15f, 1.3f, 0.84f, -0.72f, Mat.Trim);
        Pair(-0.65f, 0.52f, 1.12f, 0.25f, 0.6f, 1.17f, Mat.Silver);
        Pair(-0.65f, 0.72f, 1.12f, 0.25f, 0.8f, 1.17f, Mat.Silver);
        Pair(-2.9f, 0.2f, 0.82f, -2.86f, 0.78f, 1.18f, Mat.Trim);
        Box(back, 0.5f, -1.15f, back + 0.1f, 0.68f, 1.15f, Mat.Silver);
        Pair(back - 0.02f, 0.52f, 0.78f, back + 0.04f, 0.66f, 1.12f, Mat.TailLight);
        Box(back - 0.02f, 0.5f, -0.24f, back + 0.02f, 0.64f, 0.24f, Mat.Plate);
    }

    private static void TruckCab(Mat m, float top = 2.45f)
    {
        Hull(m,
            new(1.5f, 0.62f, 1.4f, top - 0.04f, 1.12f, 1.16f, 1.06f),
            new(2.55f, 0.62f, 1.4f, top, 1.12f, 1.16f, 1.06f),
            new(3.04f, 0.5f, 1.42f, top - 0.22f, 1.12f, 1.16f, 1.02f),
            new(3.3f, 0.46f, 1.36f, 1.5f, 1.08f, 1.13f, 1.08f));
        // windscreen lying on the sloping front, side windows, grille and lights
        _k.QuadAuto(new(3.30f, 1.56f, -1.0f), new(3.30f, 1.56f, 1.0f), new(3.07f, top - 0.3f, 0.95f), new(3.07f, top - 0.3f, -0.95f), Vector3.Right, M(Mat.Glass));
        Pair(1.95f, 1.5f, 1.08f, 2.85f, top - 0.32f, 1.155f, Mat.Glass);
        Pair(3.2f, 0.68f, 0.72f, 3.315f, 0.9f, 1.08f, Mat.HeadLight);
        if (_far) return;
        Box(3.2f, 0.96f, -0.82f, 3.315f, 1.32f, 0.82f, Mat.Trim);
        for (var i = 0; i < 3; i++) Box(3.3f, 1.02f + i * 0.1f, -0.78f, 3.325f, 1.05f + i * 0.1f, 0.78f, Mat.Silver);
        Box(3.1f, 0.4f, -1.1f, 3.33f, 0.62f, 1.1f, Mat.Trim);
        Box(3.3f, 0.45f, -0.24f, 3.345f, 0.57f, 0.24f, Mat.Plate);
        Pair(1.88f, 0.66f, 1.12f, 1.91f, 2.0f, 1.166f, Mat.Trim);
        Pair(2.9f, 0.9f, 1.12f, 2.93f, 2.0f, 1.166f, Mat.Trim);
        Pair(2.0f, 1.32f, 1.13f, 2.2f, 1.37f, 1.18f, Mat.Trim);
        Pair(2.95f, 1.6f, 1.14f, 3.08f, 2.05f, 1.25f, Mat.Trim);
        Pair(2.05f, 0.5f, 1.02f, 2.7f, 0.6f, 1.16f, Mat.Trim);
        for (var i = -1; i <= 1; i++) Box(2.62f, top - 0.04f, i * 0.45f - 0.07f, 2.74f, top + 0.05f, i * 0.45f + 0.07f, Mat.Amber);
    }

    public static void BoxTruck()
    {
        Chassis(-3.3f);
        TruckCab(Mat.Paint);
        Hull(Mat.White, new(-3.3f, 0.84f, 2f, 3.2f, 1.2f, 1.2f, 1.15f), new(1.36f, 0.84f, 2f, 3.2f, 1.2f, 1.2f, 1.15f));
        Pair(-3.2f, 1.35f, 1.19f, 1.3f, 1.75f, 1.212f, Mat.Paint);
        if (_far) return;
        Pair(-3.32f, 0.82f, 1.14f, 1.38f, 0.92f, 1.22f, Mat.Silver);
        Pair(-3.3f, 3.1f, 1.1f, 1.36f, 3.18f, 1.215f, Mat.Silver);
        // rear doors: the gap, the bars and the hinges
        Box(-3.315f, 0.95f, -0.012f, -3.29f, 3.1f, 0.012f, Mat.Trim);
        Pair(-3.335f, 0.95f, 0.3f, -3.3f, 3.1f, 0.34f, Mat.Silver);
        // the wind deflector on the cab
        _k.QuadAuto(new(2.5f, 2.46f, -0.95f), new(2.5f, 2.46f, 0.95f), new(1.6f, 3.05f, 0.95f), new(1.6f, 3.05f, -0.95f), new Vector3(1, 1, 0), M(Mat.Paint));
        foreach (var side in new[] { -0.95f, 0.95f }) _k.Tri(new(2.5f, 2.46f, side), new(1.6f, 2.42f, side), new(1.6f, 3.05f, side), new Vector3(0, 0, side), M(Mat.Paint));
    }

    public static void ContainerTruck()
    {
        Chassis(-3.3f);
        TruckCab(Mat.White);
        Box(-3.25f, 0.95f, -1.14f, 1.3f, 3.12f, 1.14f, Mat.Paint);
        if (_far) return;
        Box(-3.3f, 0.82f, -1.16f, 1.34f, 0.95f, 1.16f, Mat.Trim);
        for (var i = 0; i < 15; i++) Pair(-3.02f + i * 0.29f, 1.08f, 1.13f, -2.89f + i * 0.29f, 3.0f, 1.175f, Mat.Paint, 0.86f);
        foreach (var x in new[] { -3.27f, 1.2f }) Pair(x, 0.95f, 1.08f, x + 0.12f, 3.15f, 1.19f, Mat.Paint, 0.75f);
        Pair(-3.27f, 3.04f, 1.1f, 1.32f, 3.15f, 1.19f, Mat.Paint, 0.75f);
        foreach (var z in new[] { -0.75f, -0.3f, 0.3f, 0.75f }) Box(-3.3f, 1.0f, z - 0.025f, -3.24f, 3.05f, z + 0.025f, Mat.Silver);
        Box(-3.27f, 1.0f, -0.015f, -3.24f, 3.05f, 0.015f, Mat.Trim);
    }

    public static void Tanker()
    {
        Chassis(-3.3f);
        TruckCab(Mat.Paint);
        var m = _k.Mark();
        int sides = _far ? 8 : 18;
        (float r, float y)[] shell = _far ? [(0.8f, -2.25f), (1f, -2f), (1f, 2f), (0.8f, 2.25f)] : [(0.01f, -2.36f), (0.6f, -2.28f), (0.93f, -2.08f), (1f, -1.85f), (1f, 1.85f), (0.93f, 2.08f), (0.6f, 2.28f), (0.01f, 2.36f)];
        _k.Lathe(Vector3.Zero, shell, sides, M(Mat.Silver), sx: 1.02f, sz: 1.14f, capTop: _far, capBottom: _far);
        // the shell is turned about a standing axis: lay it along the truck
        _k.Transform(m, new Transform3D(new Basis(Vector3.Back, -Mathf.Pi / 2), new Vector3(-0.98f, 1.98f, 0)));
        Pair(-2.7f, 1.82f, 1.1f, 0.7f, 2.12f, 1.15f, Mat.Paint);
        if (_far) return;
        Box(-3.0f, 0.82f, -0.8f, 1.1f, 1.1f, 0.8f, Mat.Trim);
        Box(-2.9f, 2.98f, -0.3f, 0.9f, 3.03f, 0.3f, Mat.Trim);
        foreach (var x in new[] { -2.2f, -0.98f, 0.24f })
        {
            _k.Prism(new Vector3(x, 3.0f, 0), 0.24f, 0.24f, 0.12f, 10, M(Mat.Silver));
            _k.Tube(new Vector3(x - 0.61f, 1.98f, 0), new Vector3(x - 0.55f, 1.98f, 0), 1.03f, 18, M(Mat.Trim));
        }
        Pair(-3.28f, 0.9f, 0.2f, -3.24f, 2.9f, 0.24f, Mat.Silver);
        for (var i = 0; i < 6; i++) Box(-3.28f, 1.1f + i * 0.32f, -0.22f, -3.25f, 1.14f + i * 0.32f, 0.22f, Mat.Silver);
    }

    public static void GarbageTruck()
    {
        Chassis(-3.3f);
        TruckCab(Mat.White, 2.5f);
        Hull(Mat.Paint, new(-2.3f, 0.85f, 1.8f, 3.0f, 1.14f, 1.2f, 1.0f), new(1.3f, 0.85f, 1.8f, 3.0f, 1.14f, 1.2f, 1.0f));
        // the loading hopper hangs over the back
        Hull(Mat.Paint, new(-3.3f, 0.95f, 1.3f, 1.75f, 1.08f, 1.12f, 1.08f), new(-2.95f, 0.8f, 1.6f, 2.75f, 1.08f, 1.14f, 1.02f), new(-2.3f, 0.8f, 1.8f, 3.06f, 1.08f, 1.18f, 1.02f));
        Box(-3.34f, 1.3f, -0.92f, -3.28f, 1.72f, 0.92f, Mat.Trim);
        Box(2.3f, 2.5f, -0.4f, 2.5f, 2.64f, 0.4f, Mat.Amber);
        if (_far) return;
        for (var i = 0; i < 5; i++) Pair(-2.0f + i * 0.75f, 0.95f, 1.15f, -1.9f + i * 0.75f, 1.85f, 1.235f, Mat.Paint, 0.8f);
        Pair(-2.25f, 2.0f, 1.12f, 1.28f, 2.12f, 1.2f, Mat.White);
        Pair(-2.95f, 1.5f, 1.14f, -2.35f, 1.6f, 1.2f, Mat.Silver);
        Pair(-3.3f, 0.5f, 0.7f, -2.95f, 0.56f, 1.15f, Mat.Silver);
    }

    public static void FireEngine()
    {
        Chassis(-3.3f);
        TruckCab(Mat.Paint, 2.6f);
        Hull(Mat.Paint, new(-3.25f, 0.8f, 1.8f, 2.65f, 1.16f, 1.18f, 1.14f), new(1.4f, 0.8f, 1.8f, 2.65f, 1.16f, 1.18f, 1.14f));
        Pair(-3.26f, 1.0f, 1.15f, 3.0f, 1.18f, 1.195f, Mat.White);
        Box(2.3f, 2.58f, -0.85f, 2.65f, 2.78f, -0.08f, Mat.Blue);
        Box(2.3f, 2.58f, 0.08f, 2.65f, 2.78f, 0.85f, Mat.Blue);
        // the ladder on the roof
        Pair(-3.4f + 0.1f, 2.82f, 0.28f, 1.7f, 2.94f, 0.36f, Mat.Silver);
        if (_far) return;
        for (var i = 0; i < 12; i++) Box(-3.1f + i * 0.4f, 2.85f, -0.3f, -3.04f + i * 0.4f, 2.91f, 0.3f, Mat.Silver);
        foreach (var x in new[] { -3.0f, 1.2f }) Box(x, 2.64f, -0.5f, x + 0.1f, 2.84f, 0.5f, Mat.Trim);
        // roller shutters over the lockers
        for (var i = 0; i < 3; i++)
        {
            Pair(-3.1f + i * 1.5f, 1.28f, 1.14f, -1.75f + i * 1.5f, 2.45f, 1.192f, Mat.Silver);
            for (var j = 1; j < 6; j++) Pair(-3.1f + i * 1.5f, 1.28f + j * 0.195f, 1.15f, -1.75f + i * 1.5f, 1.295f + j * 0.195f, 1.198f, Mat.Trim);
        }
        Pair(-3.28f, 2.2f, 0.85f, -3.22f, 2.4f, 1.1f, Mat.Blue);
        _k.Tube(new Vector3(-3.3f, 1.6f, 0), new Vector3(-3.22f, 1.6f, 0), 0.42f, 14, M(Mat.White));
        _k.Tube(new Vector3(-3.33f, 1.6f, 0), new Vector3(-3.25f, 1.6f, 0), 0.16f, 10, M(Mat.Trim));
    }

    /// <summary>A van, 5.4 m long.</summary>
    public static void Ambulance()
    {
        Hull(Mat.Paint,
            new(-2.7f, 0.42f, 1.2f, 2.36f, 0.98f, 1.02f, 0.92f),
            new(0.9f, 0.4f, 1.2f, 2.4f, 0.98f, 1.02f, 0.92f),
            new(1.2f, 0.4f, 1.15f, 2.1f, 0.98f, 1.02f, 0.88f),
            new(1.95f, 0.4f, 1.0f, 1.3f, 0.97f, 1.0f, 0.88f),
            new(2.55f, 0.4f, 0.85f, 1.08f, 0.94f, 0.98f, 0.84f),
            new(2.7f, 0.46f, 0.72f, 0.94f, 0.86f, 0.9f, 0.76f));
        _k.QuadAuto(new(1.92f, 1.35f, -0.84f), new(1.92f, 1.35f, 0.84f), new(1.26f, 2.08f, 0.82f), new(1.26f, 2.08f, -0.82f), new Vector3(1, 1, 0), M(Mat.Glass));
        Pair(0.5f, 1.3f, 0.95f, 1.3f, 1.85f, 1.005f, Mat.Glass);
        Pair(-2.69f, 0.95f, 0.97f, 1.9f, 1.2f, 1.035f, Mat.Green);
        Box(0.55f, 2.38f, -0.75f, 0.85f, 2.56f, 0.75f, Mat.Blue);
        Wheels(0.37f, 0.22f, 1.0f, -1.65f, 1.75f);
        Ends(2.7f, 0.64f, 0.86f);
        if (_far) return;
        Pair(-1.45f, 1.45f, 0.9f, -1.25f, 2.05f, 1.02f, Mat.Green);
        Pair(-1.65f, 1.65f, 0.9f, -1.05f, 1.85f, 1.02f, Mat.Green);
        Pair(-2.3f, 1.5f, 0.9f, -1.8f, 1.95f, 0.995f, Mat.Glass);
        Doors(1.02f, 0.5f, 1.3f, -0.4f, 0.42f, 1.36f);
        Mirrors(1.35f, 1.32f, 0.96f);
        Box(-2.715f, 0.6f, -0.012f, -2.69f, 2.3f, 0.012f, Mat.Trim);
        Pair(-2.715f, 1.45f, 0.14f, -2.69f, 1.95f, 0.74f, Mat.Glass);
        Pair(-2.72f, 2.12f, 0.6f, -2.66f, 2.26f, 0.84f, Mat.Blue);
    }

    /// <summary>City bus, 11 m: doors on the kerb side (+Z), sign and lights in front.</summary>
    public static void Bus()
    {
        Hull(Mat.Paint,
            new(-5.5f, 0.45f, 1.3f, 2.88f, 1.16f, 1.2f, 1.1f),
            new(-5.3f, 0.36f, 1.3f, 3.02f, 1.22f, 1.25f, 1.14f),
            new(5.2f, 0.36f, 1.3f, 3.02f, 1.22f, 1.25f, 1.14f),
            new(5.5f, 0.42f, 1.2f, 2.86f, 1.14f, 1.18f, 1.06f));
        Box(5.44f, 1.15f, -1.08f, 5.525f, 2.42f, 1.08f, Mat.Glass);
        Box(5.44f, 2.5f, -0.9f, 5.53f, 2.8f, 0.9f, Mat.Sign);
        Box(-5.53f, 1.6f, -0.9f, -5.44f, 2.45f, 0.9f, Mat.Glass);
        Pair(5.4f, 0.62f, 0.72f, 5.53f, 0.82f, 1.1f, Mat.HeadLight);
        Pair(-5.53f, 0.7f, 0.88f, -5.4f, 1.15f, 1.1f, Mat.TailLight);
        Box(-5.2f, 2.98f, -1.1f, 5.1f, 3.07f, 1.1f, Mat.White);
        Wheels(0.5f, 0.32f, 1.22f, -2.9f, 3.1f);
        if (_far)
        {
            Pair(-5.1f, 1.45f, 1.16f, 5.0f, 2.5f, 1.235f, Mat.Cabin);
            return;
        }
        // windows with posts between them; two doors take the place of some on the kerb side
        for (var i = 0; i < 8; i++)
        {
            float x0 = -5.1f + i * 1.28f, x1 = x0 + 1.16f;
            Box(x0, 1.45f, -1.245f, x1, 2.5f, -1.16f, Mat.Cabin);
            if (i is not (4 or 7)) Box(x0, 1.45f, 1.16f, x1, 2.5f, 1.245f, Mat.Cabin);
            else
                foreach (var x in new[] { x0, x0 + 0.6f }) Box(x, 0.5f, 1.16f, x + 0.54f, 2.55f, 1.262f, Mat.Cabin);
        }
        Pair(-5.28f, 1.12f, 1.2f, 5.18f, 1.22f, 1.262f, Mat.White);
        Pair(-5.3f, 0.34f, 1.15f, 5.2f, 0.46f, 1.255f, Mat.Trim);
        // air conditioning, roof hatch, engine grille
        Box(-3.6f, 3.05f, -0.8f, -1.4f, 3.28f, 0.8f, Mat.White, 0.9f);
        for (var i = 0; i < 4; i++) Box(-3.4f + i * 0.52f, 3.28f, -0.65f, -3.1f + i * 0.52f, 3.3f, 0.65f, Mat.Trim);
        Box(1.2f, 3.05f, -0.4f, 2.0f, 3.14f, 0.4f, Mat.Silver);
        for (var i = 0; i < 4; i++) Box(-5.53f, 0.65f + i * 0.14f, -0.7f, -5.48f, 0.72f + i * 0.14f, 0.7f, Mat.Trim);
        Box(5.48f, 0.48f, -0.26f, 5.54f, 0.6f, 0.26f, Mat.Plate);
        Pair(5.2f, 2.0f, 1.2f, 5.34f, 2.45f, 1.34f, Mat.Trim);
        Box(5.5f, 1.15f, -0.02f, 5.532f, 2.42f, 0.02f, Mat.Trim);
    }
}
