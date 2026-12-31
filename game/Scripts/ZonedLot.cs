using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// The designs of zoned buildings: several archetypes per (zone, level), each a layered building on a furnished 24 m lot.
/// Local frame: +Z is the street side, origin the middle of the lot. "Far" parts make the silhouette and are always drawn,
/// "near" parts are dropped with distance.
/// </summary>
internal sealed partial class ZonedLot
{
    // window styles and wall materials understood by the Building shader
    private const int StPlain = 0, StHouse = 1, StGrid = 2, StBand = 3, StFlats = 4, StCurtain = 5, StRibbon = 6, StStrips = 7,
        StShop = 8, StPunched = 9, StSign = 10, StAvi = 11, StLamp = 12, StDoor = 14, StBays = 15, StStair = 16;
    private const int MPlaster = 1, MBrick = 2, MConcrete = 3, MSteel = 4, MPaint = 5, MCorr = 6, MSiding = 7, MFlat = 8;

    private static Color Lin(float r, float g, float b) => new Color(r, g, b).SrgbToLinear();

    private static readonly Color White = Lin(0.93f, 0.92f, 0.88f), Stone = Lin(0.74f, 0.71f, 0.64f), Dark = Lin(0.24f, 0.25f, 0.28f),
        Concrete = Lin(0.66f, 0.65f, 0.62f), Asphalt = Lin(0.27f, 0.27f, 0.29f), Paving = Lin(0.70f, 0.64f, 0.55f),
        Wood = Lin(0.58f, 0.41f, 0.26f), GlassDark = Lin(0.12f, 0.17f, 0.22f), Lawn = Lin(0.5f, 0.64f, 0.36f),
        HedgeCol = Lin(0.2f, 0.37f, 0.19f), Steel = Lin(0.60f, 0.62f, 0.65f),
        Trunk = Lin(0.42f, 0.32f, 0.24f), Plaza = Lin(0.62f, 0.60f, 0.56f), Yard = Lin(0.42f, 0.41f, 0.40f),
        BrickRed = Lin(0.62f, 0.28f, 0.2f), Yellow = Lin(0.95f, 0.74f, 0.12f);

    private static readonly Color[] Greens =
    {
        Lin(0.25f, 0.50f, 0.20f), Lin(0.33f, 0.56f, 0.22f), Lin(0.18f, 0.42f, 0.22f), Lin(0.42f, 0.60f, 0.22f), Lin(0.22f, 0.46f, 0.30f),
    };

    private static readonly Color[] CarCols =
    {
        Lin(0.86f, 0.86f, 0.84f), Lin(0.2f, 0.21f, 0.24f), Lin(0.62f, 0.64f, 0.66f), Lin(0.72f, 0.16f, 0.14f), Lin(0.16f, 0.34f, 0.62f),
        Lin(0.9f, 0.72f, 0.2f), Lin(0.2f, 0.45f, 0.36f), Lin(0.85f, 0.85f, 0.9f),
    };

    private PartSet _far = null!, _near = null!;
    private Basis _basis;
    private Vector3 _center;
    private int _s;
    private bool _dead;
    /// <summary>Windows and signs stay off: abandoned, or the power is out.</summary>
    private bool _dark;

    private float R(int k) => BuildingRenderer.Rand(_s, k);
    private int N(int k, int n) => Math.Min(n - 1, (int)(R(k) * n));
    private int H(int k) => (int)(R(k) * 1000003);
    private float Mix(int k, float a, float b) => a + (b - a) * R(k);
    private bool Chance(int k, float p) => R(k) < p;

    /// <summary>Adds one building with its lot; returns the colour of the lot's ground.</summary>
    /// <param name="faces">Its four sides; the front alone when left out.</param>
    public Color Build(Building b, PartSet far, PartSet near, Face[]? faces = null)
    {
        _far = far;
        _near = near;
        _s = b.Seed;
        _dead = b.Abandoned;
        _dark = b.Abandoned || !b.Powered;
        _center = BuildingRenderer.Center(b.Cell);
        var yaw = 0f;
        if (b.AccessCell >= 0)
        {
            var a = Grid.FromIndex(b.AccessCell);
            yaw = Mathf.Atan2(a.X - b.Cell.X, a.Y - b.Cell.Y);   // +Z of the lot looks at its road
        }
        _basis = new Basis(Vector3.Up, yaw);
        _faces = faces ?? Faces.None;
        _lorries = b.Zone == ZoneType.Industrial && b.Industry != IndustryKind.Headquarters;
        KeepClear();
        var ground = (b.Zone, (int)b.Level) switch
        {
            (ZoneType.Residential, 1) => Houses(),
            (ZoneType.Residential, 2) => Flats(),
            (ZoneType.Residential, _) => Tower(),
            (ZoneType.Commercial, _) when b.Low => Shops(b.Level),
            (ZoneType.Commercial, 1) => Shops(1),
            (ZoneType.Commercial, _) => Mall(b.Level > 2),
            _ => IndustryLot(b.Industry, b.Level),
        };
        var mall = b.Zone == ZoneType.Commercial;
        Entrances(mall ? Palette.Pick(MallWalls, H(11)) : Stone, mall ? MallSigns[N(15, MallSigns.Length)] : Palette.Accent(H(15)), mall);
        return ground;
    }

    // ---------- primitives ----------

    private void Emit(PartSet set, Part p, float x, float y, float z, float w, float h, float d, Color c, Color custom, float yaw = 0, float pitch = 0)
    {
        if (set == _near && InTheWay(x, y, z, w, h, d, yaw)) return;
        // what stands on a roof is in nobody's way, unless what carries it was moved
        if (p == Part.Cyl && !_adding && (y < 3.3f || _moved.ContainsKey((x, z)))) (x, z) = BesideWays(x, z, w);
        var bs = _basis;
        if (yaw != 0) bs *= new Basis(Vector3.Up, yaw);
        if (pitch != 0) bs *= new Basis(Vector3.Back, pitch);
        var t = new Transform3D(bs, _center + _basis * new Vector3(x, y, z)).ScaledLocal(new Vector3(w, h, d));
        if (_dead && p != Part.Box)
        {
            c = p == Part.Blob ? new Color(0.16f, 0.13f, 0.08f) : c.Lerp(new Color(0.1f, 0.1f, 0.1f), 0.6f);
            custom = custom.Lerp(new Color(0.1f, 0.1f, 0.1f), 0.6f);
        }
        set.L[(int)p].Add(new Inst { T = t, C = c, Custom = custom });
    }

    private Color Data(int style, int mat, float acc) => new(style, _s % 1000, (_dark ? 1 : 0) + 2 * mat, acc);

    /// <summary>Far box: centre x/z, base y.</summary>
    private void B(float x, float y, float z, float w, float h, float d, Color c, int style = StPlain, int mat = MConcrete, float acc = 0, float yaw = 0)
    {
        if (!_adding && h > 2.4f && yaw == 0) _walls.Add((x - w / 2, z - d / 2, x + w / 2, z + d / 2, y, y + h, style == StPlain));
        Emit(_far, Part.Box, x, y, z, w, h, d, c, Data(style, mat, acc), yaw);
    }

    /// <summary>Near (detail) box.</summary>
    private void D(float x, float y, float z, float w, float h, float d, Color c, int style = StPlain, int mat = MConcrete, float yaw = 0, float pitch = 0) =>
        Emit(_near, Part.Box, x, y, z, w, h, d, c, Data(style, mat, 0), yaw, pitch);

    /// <summary>Glowing shape: sign, neon strip, lit panel. Strength 1 is a bright sign.</summary>
    private void Glow(bool far, float x, float y, float z, float w, float h, float d, Color c, float strength = 1, float yaw = 0)
    {
        c.A = strength;
        Emit(far ? _far : _near, Part.Box, x, y, z, w, h, d, c, Data(StSign, MPaint, 0), yaw);
    }

    /// <summary>Roof shape; "wall" colours its gable ends or upright sides (the roof colour if left out).</summary>
    private void Roof(Part p, bool far, float x, float y, float z, float w, float h, float d, Color c, float yaw = 0, Color? wall = null) =>
        Emit(far ? _far : _near, p, x, y, z, w, h, d, c, wall ?? c, yaw);

    private void Cyl(bool far, float x, float y, float z, float r, float h, Color c) =>
        Emit(far ? _far : _near, Part.Cyl, x, y, z, r * 2, h, r * 2, c, default);

    private void Blob(float x, float y, float z, float w, float h, float d, Color c, int k) =>
        Emit(_near, Part.Blob, x, y, z, w, h, d, c, default, R(k) * 6.28f);

    // ---------- props ----------

    private void Tree(float x, float z, float size, int k, float y0 = 0)
    {
        var c = Palette.Pick(Greens, H(k));
        if (R(k + 1) > 0.95f) c = Lin(0.86f, 0.52f, 0.6f);        // one in bloom
        else if (R(k + 1) < 0.05f) c = Lin(0.8f, 0.55f, 0.18f);
        size *= 0.85f + R(k + 2) * 0.4f;
        Cyl(false, x, y0, z, 0.22f * size, 2.6f * size, Trunk);
        if (R(k + 3) < 0.25f) Blob(x, y0 + 1.1f * size, z, 2.5f * size, 6.4f * size, 2.5f * size, c, k);
        else
        {
            Blob(x, y0 + 1.7f * size, z, 4.6f * size, 4f * size, 4.6f * size, c, k);
            if (R(k + 3) > 0.6f) Blob(x + 0.9f * size, y0 + 3.2f * size, z - 0.6f * size, 3f * size, 2.8f * size, 3f * size, c.Lightened(0.08f), k + 4);
        }
    }

    private void Shrub(float x, float z, float r, int k, float y0 = 0) =>
        Blob(x, y0 - 0.25f * r, z, 2 * r, 1.7f * r, 2 * r, Palette.Pick(Greens, H(k)).Darkened(0.1f), k);

    private void Hedge(float x, float z, float w, float d, float h = 1.1f, float y = 0) => D(x, y, z, w, h, d, HedgeCol, StPlain, MFlat);

    private void Fence(float x, float z, float w, float d, Color c) => D(x, 0, z, w, 0.95f, d, c, StPlain, MPaint);

    private void Car(float x, float z, float yaw, int k, float y = 0)
    {
        if (_dead) return;
        var c = Palette.Pick(CarCols, H(k));
        if (R(k + 1) > 0.5f) yaw += Mathf.Pi;
        D(x, y + 0.28f, z, 4.3f, 0.75f, 1.8f, c, StPlain, MPaint, yaw);
        D(x - 0.3f * Mathf.Cos(yaw), y + 1.03f, z + 0.3f * Mathf.Sin(yaw), 2.3f, 0.55f, 1.62f, GlassDark, StPlain, MPaint, yaw);
    }

    private void Van(float x, float z, float yaw, Color c)
    {
        if (_dead) return;
        D(x - 0.7f * Mathf.Cos(yaw), 0.35f, z + 0.7f * Mathf.Sin(yaw), 4.2f, 2.3f, 2.1f, c, StPlain, MPaint, yaw);
        D(x + 2.1f * Mathf.Cos(yaw), 0.35f, z - 2.1f * Mathf.Sin(yaw), 1.5f, 1.6f, 2.0f, White, StPlain, MPaint, yaw);
    }

    /// <summary>A lorry trailer backed up along Z (rear at z - len/2).</summary>
    private void Trailer(float x, float z, float len, Color c)
    {
        D(x, 1.15f, z, 2.6f, 2.8f, len, c, StPlain, MCorr);
        D(x, 0.2f, z + len * 0.3f, 2.4f, 0.95f, len * 0.3f, Dark, StPlain, MFlat);
        D(x, 0.2f, z - len * 0.36f, 2.4f, 0.95f, 1.2f, Dark, StPlain, MFlat);
    }

    private void Container(float x, float y, float z, int k, float yaw = 0) =>
        D(x, y, z, 6.1f, 2.5f, 2.44f, Palette.Accent(H(k)).Darkened(0.15f), StPlain, MCorr, yaw);

    /// <summary>Asphalt slab with painted bays along X (an even number), cars nose-in.</summary>
    private void Parking(float x, float z, int bays, float d, int k, float fill = 0.55f, float y = 0)
    {
        D(x, y + 0.03f, z, bays * 2.7f, 0.05f, d, Asphalt, StBays, MFlat);
        for (var i = 0; i < bays; i++)
            if (R(k + i * 3) < fill) Car(x + (i - (bays - 1) / 2f) * 2.7f, z, Mathf.Pi / 2, k + i * 3 + 1, y);
    }

    private void Slab(float x, float z, float w, float d, Color c, float y = 0.03f) => D(x, y, z, w, 0.06f, d, c, StPlain, MFlat);

    private void Bins(float x, float z, int k)
    {
        D(x, 0, z, 0.7f, 1.1f, 0.8f, Lin(0.18f, 0.4f, 0.24f), StPlain, MPaint);
        if (R(k) > 0.4f) D(x + 0.9f, 0, z, 0.7f, 1.1f, 0.8f, Lin(0.16f, 0.3f, 0.55f), StPlain, MPaint);
    }

    private void Dumpster(float x, float z, float yaw = 0) => D(x, 0, z, 2.4f, 1.5f, 1.5f, Lin(0.16f, 0.36f, 0.3f), StPlain, MCorr, yaw);

    /// <summary>A thin overhanging band just under the roof line; the wall's own parapet stays visible above it.</summary>
    private void Cornice(float x, float yTop, float z, float w, float d, Color c, bool far = true)
    {
        if (far) B(x, yTop - 0.8f, z, w + 0.8f, 0.42f, d + 0.8f, c);
        else D(x, yTop - 0.8f, z, w + 0.8f, 0.42f, d + 0.8f, c);
    }

    private void Canopy(float x, float y, float z, float w, float d, Color c, bool posts = true)
    {
        D(x, y, z, w, 0.28f, d, c, StPlain, MPaint);
        if (!posts) return;
        D(x - w / 2 + 0.25f, 0, z + d / 2 - 0.25f, 0.22f, y, 0.22f, Steel, StPlain, MPaint);
        D(x + w / 2 - 0.25f, 0, z + d / 2 - 0.25f, 0.22f, y, 0.22f, Steel, StPlain, MPaint);
    }

    /// <summary>Striped fabric awning over a shopfront facing +Z.</summary>
    private void Awning(float x, float y, float z, float w, Color a, Color b, float depth = 1.7f)
    {
        var n = Math.Max(1, (int)MathF.Round(w / 2.6f));
        var each = w / n;
        for (var i = 0; i < n; i++)
            Roof(Part.Shed, false, x - w / 2 + each * (i + 0.5f), y, z + depth / 2, each, 0.85f, depth, i % 2 == 0 ? a : b, 0, (i % 2 == 0 ? a : b).Darkened(0.25f));
    }

    /// <summary>Rooftop clutter: AC units, stair hut, water tank, mast.</summary>
    private void RoofKit(float x, float y, float z, float w, float d, int units, int k, bool tank = true)
    {
        for (var i = 0; i < units; i++)
        {
            var ux = x + (R(k + i) - 0.5f) * (w - 4);
            var uz = z + (R(k + 10 + i) - 0.5f) * (d - 4);
            D(ux, y, uz, 1.9f, 1.05f, 1.4f, Steel, StPlain, MSteel);
        }
        if (R(k + 20) > 0.45f)
        {
            D(x - w * 0.24f, y, z + d * 0.18f, 2.6f, 2.5f, 3.2f, Concrete);
            D(x - w * 0.24f, y, z + d * 0.18f + 1.62f, 1f, 2f, 0.08f, Dark, StPlain, MPaint);
        }
        if (tank && R(k + 21) > 0.5f)
        {
            D(x + w * 0.24f, y, z - d * 0.2f, 1.9f, 1.3f, 1.9f, Dark, StPlain, MSteel);
            Cyl(false, x + w * 0.24f, y + 1.3f, z - d * 0.2f, 1.25f, 2.5f, R(k + 23) > 0.5f ? Wood : Steel);
        }
        if (R(k + 22) > 0.6f) Cyl(false, x + w * 0.1f, y, z + d * 0.3f, 0.09f, 5.5f, Steel);
    }

    /// <summary>Red blinking light on a short mast.</summary>
    private void Beacon(float x, float y, float z, float mast = 3)
    {
        Cyl(true, x, y, z, 0.14f, mast, Steel);
        B(x, y + mast, z, 0.7f, 0.7f, 0.7f, Dark, StAvi);
    }

    private void FrontDoor(float x, float z, Color c, int k, float y = 0.3f)
    {
        D(x, y, z + 0.04f, 1.05f, 2.1f, 0.1f, c, StPlain, MPaint);
        D(x, 0, z + 0.7f, 2f, y, 1.4f, Stone);
        if (R(k) < 0.75f) D(x + 0.95f, y + 1.7f, z + 0.1f, 0.24f, 0.3f, 0.22f, White, StLamp);
    }

    private int WallMat(int k) => R(k) < 0.34f ? MBrick : R(k) < 0.7f ? MPlaster : MSiding;
    private float Hue(int k) => 0.02f + 0.96f * R(k);
}
