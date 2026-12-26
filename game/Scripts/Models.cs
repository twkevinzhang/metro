using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;
using static OpenCity.Game.ModelShaders;

namespace OpenCity.Game;

/// <summary>
/// Meshes of everything the player places by hand: plants, stations, schools, parks. Each is centred on its lot
/// (origin = middle of the lot at ground level), fits inside it (a lot is Specs.Size(kind) cells of 24 m), brings its own
/// ground, and faces +Z: gates, entrances and driveways are on the +Z edge.
/// Built like a model kit: many small parts, each painted (vertex colour) and given a surface kind (see ModelShaders).
/// </summary>
public static class Models
{
    private static readonly Dictionary<BuildingKind, ArrayMesh> Cache = new();

    public static ArrayMesh Build(BuildingKind kind)
    {
        if (Cache.TryGetValue(kind, out var m)) return m;
        _k = new MeshKit();
        _g = new MeshKit();
        _r = new Random(1000 + (int)kind);
        switch (kind)
        {
            case BuildingKind.PowerPlant: PowerPlant(); break;
            case BuildingKind.WaterPump: WaterWorks(); break;
            case BuildingKind.SewagePlant: SewagePlant(); break;
            case BuildingKind.GarbageDump: GarbageDump(); break;
            case BuildingKind.BusDepot: BusDepot(); break;
            case BuildingKind.CoachTerminal: CoachTerminal(); break;
            case BuildingKind.CarPark: CarPark(); break;
            case BuildingKind.ParkingGarage: ParkingGarage(); break;
            case BuildingKind.MetroStation: MetroStation(); break;
            case BuildingKind.MetroPortal: MetroPortal(); break;
            case BuildingKind.ElementarySchool: ElementarySchool(); break;
            case BuildingKind.HighSchool: HighSchool(); break;
            case BuildingKind.University: University(); break;
            case BuildingKind.SmallPark: SmallPark(); break;
            case BuildingKind.LargePark: LargePark(); break;
            case BuildingKind.PoliceStation: PoliceStation(); break;
            case BuildingKind.FireStation: FireStation(); break;
            case BuildingKind.Clinic: Clinic(); break;
            case BuildingKind.Playground: Playground(); break;
            case BuildingKind.AmusementPark: AmusementPark(); break;
            case BuildingKind.SportsPark: SportsPark(); break;
            default:
                var half = Specs.Size(kind) * Grid.CellMeters / 2f - 1;
                Box(-half, 0, -half, half, 6, half, C(0xc9a27a));
                break;
        }
        var paint = KitMaterial(allNight: kind is BuildingKind.PoliceStation or BuildingKind.FireStation or BuildingKind.Clinic);
        var mesh = new ArrayMesh();
        _k.AppendSurface(mesh, paint);
        _g.AppendSurface(mesh, GlowMaterial());
        Triangles[kind] = _k.Triangles + _g.Triangles;
        Lean[kind] = Array.ConvertAll(LeanSizes, size =>
        {
            var lean = new ArrayMesh();
            _k.Without(size).AppendSurface(lean, paint);
            _g.Without(size).AppendSurface(lean, GlowMaterial());
            return lean;
        });
        return Cache[kind] = mesh;
    }

    /// <summary>Parts thinner than this many metres are left off the models seen from the middle distance and from far away.</summary>
    private static readonly float[] LeanSizes = { 0.7f, 1.8f };
    private static readonly Dictionary<BuildingKind, ArrayMesh[]> Lean = new();

    /// <summary>The model without its small parts: 0 for the middle distance, 1 for far away.</summary>
    public static ArrayMesh BuildLean(BuildingKind kind, int level)
    {
        Build(kind);
        return Lean[kind][level];
    }

    /// <summary>Triangle count of each model built so far.</summary>
    public static readonly Dictionary<BuildingKind, int> Triangles = new();

    private static readonly Vector3[] PlantMouths = { new(-1.5f, 42, -17.5f), new(-1.5f, 38, -11.5f), new(14, 26, -13.5f), new(14, 26, 3.5f) };

    /// <summary>Chimney and cooling-tower mouths that give off smoke, in the model's own space.</summary>
    public static IReadOnlyList<Vector3> Smoke(BuildingKind kind) => kind switch
    {
        BuildingKind.PowerPlant => PlantMouths,
        _ => Array.Empty<Vector3>(),
    };

    // ---------------------------------------------------------------- kit state and small helpers

    private static MeshKit _k = new(), _g = new();
    private static Random _r = new(1);
    private static readonly Vector3 Up = Vector3.Up;

    private static Vector3 V(float x, float y, float z) => new(x, y, z);
    private static float R(float a, float b) => a + (float)_r.NextDouble() * (b - a);

    /// <summary>sRGB hex colour as linear vertex paint, with a surface kind.</summary>
    private static Color C(uint hex, int kind = Paint)
    {
        var c = new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f).SrgbToLinear();
        c.A = Alpha(kind);
        return c;
    }

    private static Color Mul(Color c, float f) => new(c.R * f, c.G * f, c.B * f, c.A);
    private static Color As(Color c, int kind) => new(c.R, c.G, c.B, Alpha(kind));

    /// <summary>A window pane: lit or dark after sunset by chance, warm or cool.</summary>
    private static Color Pane(float litChance = 0.55f) => new(R(0, 1) < litChance ? 1 : 0, R(0, 1), 0, Alpha(Glass));

    private static readonly Color Asph = C(0x4d5056, Asphalt), Conc = C(0xb9b5aa, Concrete), Paver = C(0xcbbfa9, Concrete), Lawn = C(0x74a850, Grass),
        LawnLight = C(0x8bbb5c, Grass), White = C(0xeeebe2), Steel = C(0x4a535c, Metal), DarkSteel = C(0x2f363d, Metal), Line = C(0xf2efe6, Gloss),
        Yellow = C(0xf0bf35, Gloss), Wood = C(0x9a6b3f), Trunk = C(0x6a4a30), Tyre = C(0x1e2023), Soil = C(0x6b4f36, Dirt), Sand = C(0xdcc58f, Dirt),
        LampWarm = C(0xffd9a0, Lamp), LampCool = C(0xdfeeff, Lamp), Red = C(0xcc3d2e), RedLight = C(0xff2a1a, Beacon);

    private static readonly uint[] Greens = { 0x4c9645, 0x5ca64a, 0x418548, 0x68b252, 0x3a7b48 };
    private static readonly uint[] CarPaints = { 0xd94a3a, 0x2f6fb8, 0xf0f0ec, 0x2b2f36, 0xe9b93a, 0x3a9a7a, 0x8a8f96, 0xb84a8a };

    private static void Box(float x0, float y0, float z0, float x1, float y1, float z1, Color c, bool bottom = false) =>
        _k.Box(new Vector3(Mathf.Min(x0, x1), y0, Mathf.Min(z0, z1)), new Vector3(Mathf.Max(x0, x1), y1, Mathf.Max(z0, z1)), c, bottom);

    private static void Rect(float x0, float z0, float x1, float z1, float y, Color c) => _k.FlatRect(x0, z0, x1, z1, y, c);

    /// <summary>The lot: base surface and a kerb around it.</summary>
    private static void Lot(float half, Color c, Color kerb)
    {
        Rect(-half, -half, half, half, 0.04f, c);
        const float t = 0.3f;
        Box(-half, 0, -half, half, 0.16f, -half + t, kerb);
        Box(-half, 0, half - t, half, 0.16f, half, kerb);
        Box(-half, 0, -half, -half + t, 0.16f, half, kerb);
        Box(half - t, 0, -half, half, 0.16f, half, kerb);
    }

    private static void Pane4(Vector3 a, Vector3 dir, Vector3 n, float w, float h, Color c) =>
        _k.Quad(a, a + dir * w, a + dir * w + Up * h, a + Up * h, n, c);

    /// <summary>A row of framed windows along a wall: o = wall corner at sill height, dir along the wall, n out of it.</summary>
    private static void WinRow(Vector3 o, Vector3 dir, Vector3 n, float len, float w, float h, float pitch, Color frame, float lit = 0.55f, bool sill = true)
    {
        var count = Mathf.FloorToInt((len - 1.2f - w) / pitch) + 1;
        if (count < 1) return;
        var start = (len - (count - 1) * pitch - w) / 2;
        for (var i = 0; i < count; i++)
        {
            var a = o + dir * (start + i * pitch);
            Pane4(a - dir * 0.14f - Up * 0.14f + n * 0.05f, dir, n, w + 0.28f, h + 0.28f, frame);
            Pane4(a + n * 0.1f, dir, n, w, h, Pane(lit));
            if (sill) _k.Beam(a - dir * 0.2f - Up * 0.2f + n * 0.1f, a + dir * (w + 0.2f) - Up * 0.2f + n * 0.1f, 0.3f, 0.14f, frame);
        }
    }

    /// <summary>Window rows on the sides of a rectangle: 1 = +Z, 2 = -Z, 4 = +X, 8 = -X.</summary>
    private static void Wins(float x0, float z0, float x1, float z1, float y, float w, float h, float pitch, int sides, Color frame, float lit = 0.55f, bool sill = true)
    {
        if ((sides & 1) != 0) WinRow(V(x0, y, z1), Vector3.Right, Vector3.Back, x1 - x0, w, h, pitch, frame, lit, sill);
        if ((sides & 2) != 0) WinRow(V(x0, y, z0), Vector3.Right, Vector3.Forward, x1 - x0, w, h, pitch, frame, lit, sill);
        if ((sides & 4) != 0) WinRow(V(x1, y, z0), Vector3.Back, Vector3.Right, z1 - z0, w, h, pitch, frame, lit, sill);
        if ((sides & 8) != 0) WinRow(V(x0, y, z0), Vector3.Back, Vector3.Left, z1 - z0, w, h, pitch, frame, lit, sill);
    }

    private static void Parapet(float x0, float z0, float x1, float z1, float y, float h, float t, Color c)
    {
        Box(x0, y, z0, x1, y + h, z0 + t, c);
        Box(x0, y, z1 - t, x1, y + h, z1, c);
        Box(x0, y, z0, x0 + t, y + h, z1, c);
        Box(x1 - t, y, z0, x1, y + h, z1, c);
    }

    /// <summary>A storeyed block: plinth, walls, floor bands, windows on the chosen sides, parapet and roof deck. Returns the roof height.</summary>
    private static float Block(float x0, float z0, float x1, float z1, float y0, int floors, float fh, Color wall, Color trim, Color roof,
        int sides = 15, float ww = 1.3f, float wh = 1.7f, float pitch = 2.6f, bool parapet = true, bool plinth = true, float lit = 0.55f)
    {
        var top = y0 + floors * fh;
        Box(x0, y0, z0, x1, top, z1, wall);
        if (plinth) Box(x0 - 0.14f, y0, z0 - 0.14f, x1 + 0.14f, y0 + 0.55f, z1 + 0.14f, Mul(As(wall, Concrete), 0.55f));
        for (var f = 0; f < floors; f++)
        {
            if (f > 0) Box(x0 - 0.09f, y0 + f * fh - 0.13f, z0 - 0.09f, x1 + 0.09f, y0 + f * fh + 0.13f, z1 + 0.09f, trim);
            Wins(x0, z0, x1, z1, y0 + f * fh + (fh - wh) * 0.5f + 0.1f, ww, wh, pitch, sides, trim, lit);
        }
        if (parapet)
        {
            Parapet(x0 - 0.12f, z0 - 0.12f, x1 + 0.12f, z1 + 0.12f, top - 0.1f, 0.75f, 0.32f, trim);
            Rect(x0 + 0.2f, z0 + 0.2f, x1 - 0.2f, z1 - 0.2f, top + 0.03f, roof);
        }
        return top;
    }

    private static void AcUnit(float x, float z, float y, float yaw = 0)
    {
        var m = _k.Mark();
        Box(-0.9f, 0.15f, -0.6f, 0.9f, 1.15f, 0.6f, C(0xb9bcc0, Metal));
        Box(-1.0f, 0, -0.7f, 1.0f, 0.15f, 0.7f, DarkSteel);
        _k.Disc(V(-0.35f, 1.17f, 0), 0.42f, 10, C(0x30353b));
        _k.Disc(V(0.45f, 1.17f, 0), 0.3f, 10, C(0x30353b));
        _k.Place(m, V(x, y, z), yaw);
    }

    private static void RoofVent(float x, float z, float y, float r = 0.45f)
    {
        _k.Tube(V(x, y, z), V(x, y + 0.7f, z), r * 0.7f, 8, C(0x9aa0a6, Metal));
        _k.Lathe(V(x, y + 0.7f, z), new[] { (r, 0f), (r * 1.25f, 0.25f), (r * 0.7f, 0.6f), (0f, 0.7f) }, 8, C(0xc4c8cc, Metal), capBottom: true);
    }

    private static void Door(Vector3 o, Vector3 dir, Vector3 n, float w, float h, Color c, bool canopy = true)
    {
        Pane4(o + n * 0.06f - dir * 0.15f, dir, n, w + 0.3f, h + 0.15f, White);
        Pane4(o + n * 0.11f, dir, n, w, h, c);
        if (canopy) _k.Beam(o + Up * (h + 0.35f) + n * 0.7f - dir * 0.4f, o + Up * (h + 0.35f) + n * 0.7f + dir * (w + 0.4f), 1.4f, 0.16f, Mul(c, 0.8f));
    }

    /// <summary>Fence along a line: low concrete footing, posts, rails.</summary>
    private static void Fence(float ax, float az, float bx, float bz, Color c, float h = 2.1f, bool footing = true)
    {
        Vector3 a = V(ax, 0, az), b = V(bx, 0, bz);
        var len = (b - a).Length();
        var n = Mathf.Max(1, Mathf.RoundToInt(len / 2.6f));
        if (footing) _k.Beam(a + Up * 0.2f, b + Up * 0.2f, 0.3f, 0.4f, Conc);
        for (var i = 0; i <= n; i++)
        {
            var p = a.Lerp(b, i / (float)n);
            Box(p.X - 0.09f, 0, p.Z - 0.09f, p.X + 0.09f, h, p.Z + 0.09f, c);
        }
        _k.Beam(a + Up * (h - 0.12f), b + Up * (h - 0.12f), 0.09f, 0.09f, c);
        _k.Beam(a + Up * (h * 0.55f), b + Up * (h * 0.55f), 0.07f, 0.07f, c);
        _k.Beam(a + Up * 0.55f, b + Up * 0.55f, 0.07f, 0.07f, c);
    }

    /// <summary>Fence round the lot with a gap for the gate on the +Z edge, and gate pillars.</summary>
    private static void Perimeter(float half, Color c, float gate0, float gate1, Color pillar, float h = 2.1f)
    {
        Fence(-half, -half, half, -half, c, h);
        Fence(-half, -half, -half, half, c, h);
        Fence(half, -half, half, half, c, h);
        Fence(-half, half, gate0, half, c, h);
        Fence(gate1, half, half, half, c, h);
        foreach (var x in new[] { gate0, gate1 })
        {
            Box(x - 0.35f, 0, half - 0.35f, x + 0.35f, h + 0.5f, half + 0.35f, pillar);
            Box(x - 0.45f, h + 0.5f, half - 0.45f, x + 0.45f, h + 0.68f, half + 0.45f, White);
        }
    }

    private static void Rail(Vector3 a, Vector3 b, Color c, float h = 1.1f)
    {
        var len = (b - a).Length();
        var n = Mathf.Max(1, Mathf.RoundToInt(len / 2.2f));
        for (var i = 0; i <= n; i++)
        {
            var p = a.Lerp(b, i / (float)n);
            _k.Beam(p, p + Up * h, 0.08f, 0.08f, c);
        }
        _k.Beam(a + Up * h, b + Up * h, 0.09f, 0.09f, c);
        _k.Beam(a + Up * h * 0.5f, b + Up * h * 0.5f, 0.06f, 0.06f, c);
    }

    private static (float, float)[] Sc((float r, float y)[] p, float s, float sr = 1)
    {
        var q = new (float, float)[p.Length];
        for (var i = 0; i < p.Length; i++) q[i] = (p[i].r * s * sr, p[i].y * s);
        return q;
    }

    private static readonly (float, float)[] CrownRound = { (0.5f, 1.9f), (2.0f, 2.6f), (2.7f, 3.9f), (2.4f, 5.3f), (1.3f, 6.4f), (0f, 6.8f) };
    private static readonly (float, float)[] CrownSmall = { (0f, 3.4f), (1.4f, 3.9f), (1.7f, 4.9f), (1.0f, 5.8f), (0f, 6.1f) };
    private static readonly (float, float)[] CrownTall = { (0.4f, 1.4f), (1.2f, 2.6f), (1.5f, 5.5f), (1.0f, 8.4f), (0f, 10f) };

    /// <summary>Trees: 0 round broadleaf, 1 conifer, 2 tall poplar, 3 blossom, 4 shrub.</summary>
    private static void Tree(float x, float z, float s = 1f, int type = 0)
    {
        var at = V(x, 0, z);
        var green = C(Greens[_r.Next(Greens.Length)], Leaf);
        var ph = R(0, 6.28f);
        switch (type)
        {
            case 1:
                _k.Tube(at, at + Up * 1.6f * s, 0.26f * s, 6, Trunk, caps: false);
                green = C(_r.Next(2) == 0 ? 0x2a6a42u : 0x23603au, Leaf);
                _k.Lathe(at, Sc(new[] { (0f, 1.0f), (2.3f, 1.2f), (0.9f, 3.6f) }, s), 8, green, phase: ph);
                _k.Lathe(at, Sc(new[] { (0f, 3.0f), (1.8f, 3.1f), (0.6f, 5.6f) }, s), 8, Mul(green, 1.1f), phase: ph + 0.3f);
                _k.Lathe(at, Sc(new[] { (0f, 5.0f), (1.25f, 5.1f), (0f, 8.0f) }, s), 8, Mul(green, 1.2f), phase: ph + 0.6f);
                break;
            case 2:
                _k.Tube(at, at + Up * 1.8f * s, 0.24f * s, 6, Trunk, caps: false);
                _k.Lathe(at, Sc(CrownTall, s), 8, green, phase: ph);
                break;
            case 4:
                _k.Lathe(at, Sc(new[] { (0.7f, 0f), (1.1f, 0.5f), (0.8f, 1.1f), (0f, 1.35f) }, s), 7, green, phase: ph);
                break;
            default:
                _k.Tube(at, at + Up * 2.6f * s, 0.3f * s, 6, Trunk, 0.2f * s, caps: false);
                if (type == 3) green = C(_r.Next(2) == 0 ? 0xe58fb0u : 0xeeaac4u, Leaf);
                _k.Lathe(at, Sc(CrownRound, s), 9, green, phase: ph, sx: R(0.9f, 1.1f), sz: R(0.9f, 1.1f));
                _k.Lathe(at + V(R(-0.9f, 0.9f) * s, R(0.2f, 0.9f) * s, R(-0.9f, 0.9f) * s), Sc(CrownSmall, s), 7, Mul(green, 1.18f), phase: ph + 1f);
                break;
        }
    }

    /// <summary>Street lamp with an arm (pointing along +X before the turn) and its pool of light.</summary>
    private static void StreetLamp(float x, float z, float yaw = 0, float h = 6.5f, bool cool = false)
    {
        var m = _k.Mark();
        _k.Tube(V(0, 0, 0), V(0, h, 0), 0.13f, 6, DarkSteel, 0.08f);
        _k.Beam(V(0, h - 0.05f, 0), V(1.5f, h + 0.25f, 0), 0.1f, 0.1f, DarkSteel);
        Box(1.0f, h + 0.12f, -0.24f, 1.9f, h + 0.34f, 0.24f, cool ? LampCool : LampWarm, bottom: true);
        _k.Place(m, V(x, 0, z), yaw);
        var g = _g.Mark();
        var tint = cool ? new Color(0.42f, 0.5f, 0.6f) : new Color(0.62f, 0.47f, 0.28f);
        _g.Fan(V(1.4f, 0.14f, 0), h * 1.25f, 14, tint, Colors.Black);
        _g.Place(g, V(x, 0, z), yaw);
    }

    /// <summary>Park lamp: a glowing globe on a short post.</summary>
    private static void GlobeLamp(float x, float z, float h = 3.6f)
    {
        _k.Tube(V(x, 0, z), V(x, h, z), 0.1f, 6, DarkSteel, 0.07f);
        _k.Tube(V(x, 0, z), V(x, 0.5f, z), 0.2f, 6, DarkSteel);
        _k.Sphere(V(x, h + 0.3f, z), 0.38f, 8, 5, LampWarm);
        _g.Fan(V(x, 0.14f, z), 5.5f, 14, new Color(0.6f, 0.46f, 0.26f), Colors.Black);
    }

    /// <summary>Tall floodlight mast lighting toward the given yaw.</summary>
    private static void Floodlight(float x, float z, float yaw, float h = 13f)
    {
        var m = _k.Mark();
        _k.Tube(V(0, 0, 0), V(0, h, 0), 0.2f, 6, C(0x8d949b, Metal), 0.12f);
        Box(-0.2f, h, -1.1f, 0.2f, h + 0.25f, 1.1f, DarkSteel);
        for (var i = -1; i <= 1; i++) Box(0.15f, h - 0.35f, i * 0.72f - 0.28f, 0.45f, h + 0.45f, i * 0.72f + 0.28f, LampCool, bottom: true);
        _k.Place(m, V(x, 0, z), yaw);
        var g = _g.Mark();
        _g.Fan(V(7f, 0.14f, 0), 11f, 16, new Color(0.5f, 0.55f, 0.62f), Colors.Black);
        _g.Place(g, V(x, 0, z), yaw);
    }

    private static void Bench(float x, float z, float yaw = 0, uint paint = 0x9a6b3f)
    {
        var m = _k.Mark();
        var c = C(paint);
        Box(-0.95f, 0.42f, -0.28f, 0.95f, 0.54f, 0.28f, c, bottom: true);
        Box(-0.95f, 0.54f, -0.32f, 0.95f, 1.05f, -0.22f, c);
        Box(-0.85f, 0, -0.25f, -0.72f, 0.42f, 0.25f, DarkSteel);
        Box(0.72f, 0, -0.25f, 0.85f, 0.42f, 0.25f, DarkSteel);
        _k.Place(m, V(x, 0, z), yaw);
    }

    /// <summary>Parked car, nose toward +X before the turn.</summary>
    private static void Car(float x, float z, float yaw, uint paint = 0)
    {
        var c = C(paint == 0 ? CarPaints[_r.Next(CarPaints.Length)] : paint, Gloss);
        var m = _k.Mark();
        VehicleModels.AddTo(_k, (paint != 0 ? 2 : (int)Mathf.Abs(x * 3 + z * 7) % 3) switch { 0 => VehicleModels.Hatch, 1 => VehicleModels.Suv, _ => (System.Action)VehicleModels.Sedan }, part => part switch
        {
            VehicleModels.Mat.Paint => c,
            VehicleModels.Mat.Glass => C(0x1c242d, Gloss),
            VehicleModels.Mat.Rim or VehicleModels.Mat.Silver => Steel,
            VehicleModels.Mat.HeadLight => LampWarm,
            VehicleModels.Mat.TailLight => C(0x8c1c14, Gloss),
            VehicleModels.Mat.Plate => White,
            _ => Tyre,
        });
        _k.Place(m, V(x, 0, z), yaw);
    }

    /// <summary>Parking bays along X starting at (x, z), cars nose toward dir (+1/-1 in Z). Returns nothing; some bays stay empty.</summary>
    private static void ParkingRow(float x, float z, int bays, int dirZ, float fill = 0.7f)
    {
        const float w = 2.7f, d = 5.0f;
        for (var i = 0; i <= bays; i++) Box(x + i * w - 0.06f, 0.04f, Mathf.Min(z, z + d * dirZ), x + i * w + 0.06f, 0.075f, Mathf.Max(z, z + d * dirZ), Line);
        for (var i = 0; i < bays; i++)
            if (R(0, 1) < fill) Car(x + i * w + w / 2, z + d * dirZ * 0.5f, dirZ > 0 ? -90 : 90);
    }

    /// <summary>Solid steps climbing toward -Z from z (front edge of the top step) — width x0..x1, rising to height h.</summary>
    private static void Steps(float x0, float x1, float zTop, float h, int n, float run, Color c, int dirZ = 1)
    {
        for (var i = 0; i < n; i++)
        {
            var y = h * (n - i) / n;
            Box(x0, 0, zTop + dirZ * run * i, x1, y, zTop + dirZ * run * (i + 1), c);
        }
    }

    /// <summary>Open steel stair between two points, with handrails.</summary>
    private static void Stair(Vector3 a, Vector3 b, float w, Color c)
    {
        _k.Beam(a, b, w, 0.14f, c);
        var d = (b - a).Normalized();
        var side = d.Cross(Up).Normalized() * (w / 2);
        Rail(a + side, b + side, c, 1.0f);
        Rail(a - side, b - side, c, 1.0f);
    }

    /// <summary>Pipe run through the points with elbows and bolted flanges.</summary>
    private static void Pipe(Vector3[] pts, float r, Color c, bool flanges = true)
    {
        for (var i = 0; i + 1 < pts.Length; i++)
        {
            Vector3 a = pts[i], b = pts[i + 1];
            _k.Tube(a, b, r, 10, c);
            if (i > 0) _k.Sphere(a, r * 1.08f, 8, 5, c);
            var len = (b - a).Length();
            if (!flanges || len < r * 3.2f) continue;
            var d = (b - a).Normalized();
            var fc = Mul(c, 0.7f);
            var n = Mathf.Max(1, Mathf.RoundToInt(len / 4.5f));
            for (var j = 0; j <= n; j++)
            {
                var p = a + d * Mathf.Clamp(len * j / n, r * 1.3f, len - r * 1.3f);
                _k.Tube(p - d * 0.11f, p + d * 0.11f, r * 1.32f, 10, fc);
            }
        }
    }

    /// <summary>Valve on a pipe: body and a hand wheel on a stem.</summary>
    private static void Valve(Vector3 at, float r, Color wheel)
    {
        _k.Sphere(at, r * 1.5f, 8, 5, C(0x3b4a5a, Metal));
        _k.Tube(at, at + Up * (r * 2.6f), r * 0.25f, 6, DarkSteel);
        _k.Lathe(at + Up * (r * 2.6f), new[] { (r * 1.4f, 0f), (r * 1.4f, 0.12f) }, 10, wheel, capTop: true, capBottom: true);
    }

    /// <summary>Lattice mast: four tapering legs with ring and cross bracing.</summary>
    private static void Lattice(Vector3 at, float w0, float w1, float h, int levels, Color c, float t = 0.12f)
    {
        Vector3 Corner(int i, float f)
        {
            var w = Mathf.Lerp(w0, w1, f) / 2;
            return at + V((i is 0 or 3 ? -1 : 1) * w, h * f, (i < 2 ? -1 : 1) * w);
        }
        for (var l = 0; l < levels; l++)
        {
            float f0 = l / (float)levels, f1 = (l + 1) / (float)levels;
            for (var i = 0; i < 4; i++)
            {
                var j = (i + 1) % 4;
                _k.Beam(Corner(i, f0), Corner(i, f1), t, t, c);
                _k.Beam(Corner(i, f1), Corner(j, f1), t * 0.7f, t * 0.7f, c);
                if ((l + i) % 2 == 0) _k.Beam(Corner(i, f0), Corner(j, f1), t * 0.6f, t * 0.6f, c);
                else _k.Beam(Corner(j, f0), Corner(i, f1), t * 0.6f, t * 0.6f, c);
            }
        }
    }

    /// <summary>External steel frame standing just off a block's walls: columns, girts at the given heights, diagonal bracing.</summary>
    private static void Exoframe(float x0, float z0, float x1, float z1, float y0, float y1, int nx, int nz, float[] levels, Color c, float t = 0.34f, int sides = 15)
    {
        const float o = 0.12f;
        float X(int i) => Mathf.Lerp(x0 - o - t / 2, x1 + o + t / 2, i / (float)nx);
        float Z(int i) => Mathf.Lerp(z0 - o - t / 2, z1 + o + t / 2, i / (float)nz);
        void Face(Func<int, float, Vector3> at, int n)
        {
            for (var i = 0; i <= n; i++) _k.Beam(at(i, y0), at(i, y1), t, t, c);
            foreach (var y in levels) _k.Beam(at(0, y), at(n, y), t * 0.8f, t * 0.8f, c);
            for (var l = 0; l + 1 < levels.Length; l++)
                for (var i = 0; i < n; i++)
                    if ((i + l) % 2 == 0) _k.Beam(at(i, levels[l]), at(i + 1, levels[l + 1]), t * 0.5f, t * 0.5f, c);
                    else if (n <= 3) _k.Beam(at(i + 1, levels[l]), at(i, levels[l + 1]), t * 0.5f, t * 0.5f, c);
        }
        if ((sides & 1) != 0) Face((i, y) => V(X(i), y, z1 + o + t / 2), nx);
        if ((sides & 2) != 0) Face((i, y) => V(X(i), y, z0 - o - t / 2), nx);
        if ((sides & 4) != 0) Face((i, y) => V(x1 + o + t / 2, y, Z(i)), nz);
        if ((sides & 8) != 0) Face((i, y) => V(x0 - o - t / 2, y, Z(i)), nz);
    }

    /// <summary>Upright storage tank with a shallow dome, a spiral stair and a top rail.</summary>
    private static void Tank(float x, float z, float r, float h, Color body, Color band, bool stair = true)
    {
        var at = V(x, 0, z);
        _k.Lathe(at, new[] { (r + 0.25f, 0f), (r + 0.25f, 0.3f), (r, 0.3f), (r, h * 0.7f), (r, h * 0.84f), (r, h), (r * 0.7f, h + r * 0.16f), (0f, h + r * 0.24f) }, 18,
            body, new[] { Conc, Conc, body, band, body, body, body });
        _k.Lathe(at, new[] { (r + 0.03f, h), (r + 0.03f, h + 0.7f) }, 18, DarkSteel);
        _k.Lathe(at, new[] { (r + 0.03f, h), (r + 0.03f, h + 0.7f) }, 18, DarkSteel, inside: true);
        _k.Tube(at + Up * (h + r * 0.2f), at + Up * (h + r * 0.2f + 0.6f), 0.25f, 6, DarkSteel);
        if (!stair) return;
        const int n = 9;
        Vector3 P(int i, float rr) { var a = 0.6f + i * 0.5f; return at + V(Mathf.Cos(a) * rr, 0.2f + (h - 0.2f) * i / n, Mathf.Sin(a) * rr); }
        for (var i = 0; i < n; i++)
        {
            _k.Beam(P(i, r + 0.5f), P(i + 1, r + 0.5f), 0.9f, 0.12f, Steel);
            _k.Beam(P(i, r + 0.95f) + Up, P(i + 1, r + 0.95f) + Up, 0.07f, 0.07f, Yellow);
            _k.Beam(P(i, r + 0.95f), P(i, r + 0.95f) + Up, 0.07f, 0.07f, Yellow);
        }
    }

    /// <summary>Flower bed: a soil disc with a low kerb and clumps of blossom.</summary>
    private static void FlowerBed(float x, float z, float r, uint[] blooms, float sx = 1, float sz = 1)
    {
        _k.Lathe(V(x, 0, z), new[] { (r + 0.2f, 0f), (r + 0.2f, 0.28f), (r, 0.28f) }, 14, C(0xa9a294, Concrete), sx: sx, sz: sz);
        _k.Disc(V(x, 0.24f, z), r, 14, Soil, sx, sz);
        var n = Mathf.RoundToInt(r * r * sx * sz * 3.2f) + 3;
        for (var i = 0; i < n; i++)
        {
            float a = R(0, 6.28f), d = Mathf.Sqrt(R(0, 1)) * (r - 0.3f);
            var p = V(x + Mathf.Cos(a) * d * sx, 0.22f, z + Mathf.Sin(a) * d * sz);
            var col = C(blooms[_r.Next(blooms.Length)], Leaf);
            _k.Lathe(p, new[] { (0.28f, 0f), (0.42f, 0.25f), (0.3f, 0.52f), (0f, 0.62f) }, 6, col, phase: a);
        }
    }

    /// <summary>Clipped hedge along a line.</summary>
    private static void Hedge(float ax, float az, float bx, float bz, float h = 1.0f, float w = 0.9f) =>
        _k.Beam(V(ax, h / 2, az), V(bx, h / 2, bz), w, h, C(0x3c7d3a, Leaf));

    private static readonly uint[] Blooms = { 0xe8455a, 0xf2c230, 0xf08ab0, 0xfafafa, 0xe9762b, 0x8f6fd6 };

    // ---------------------------------------------------------------- 1. thermal power plant (48 m)

    private static void Stack(float x, float z, float h, float r0, float r1)
    {
        var at = V(x, 0, z);
        var body = C(0xc9c2b2, Concrete);
        Box(x - r0 - 0.9f, 0, z - r0 - 0.9f, x + r0 + 0.9f, 2.4f, z + r0 + 0.9f, C(0x9c988e, Concrete));
        float Rad(float y) => Mathf.Lerp(r0, r1, y / h);
        var stripe0 = h - 9f;
        var p = new List<(float, float)> { (r0, 2.4f), (Rad(stripe0), stripe0) };
        var bands = new List<Color> { body };
        for (var i = 0; i < 6; i++)
        {
            var y = stripe0 + (i + 1) * 1.5f;
            p.Add((Rad(y), y));
            bands.Add(i % 2 == 0 ? C(0xd23a2a) : C(0xf3f0e8));
        }
        _k.Lathe(at, p.ToArray(), 16, body, bands.ToArray());
        _k.Lathe(at, new[] { (r1 + 0.18f, h - 0.5f), (r1 + 0.18f, h), (r1 - 0.25f, h), (r1 - 0.25f, h - 3f) }, 16, DarkSteel);
        _k.Disc(V(x, h - 2.5f, z), r1 - 0.2f, 16, C(0x141516));
        foreach (var y in new[] { h * 0.5f, stripe0 - 0.4f })
        {
            var rr = Rad(y);
            _k.Lathe(at, new[] { (rr, y - 0.3f), (rr + 1.0f, y), (rr + 1.0f, y + 0.12f), (rr, y + 0.12f) }, 16, Steel);
            _k.Lathe(at, new[] { (rr + 1.0f, y + 0.12f), (rr + 1.0f, y + 1.1f) }, 16, Yellow);
            _k.Lathe(at, new[] { (rr + 1.0f, y + 0.12f), (rr + 1.0f, y + 1.1f) }, 16, Yellow, inside: true);
            for (var i = 0; i < 4; i++)
            {
                var a = i * Mathf.Pi / 2 + 0.4f;
                var q = at + V(Mathf.Cos(a) * (rr + 1.0f), y + 1.1f, Mathf.Sin(a) * (rr + 1.0f));
                Box(q.X - 0.2f, q.Y, q.Z - 0.2f, q.X + 0.2f, q.Y + 0.4f, q.Z + 0.2f, RedLight, bottom: true);
            }
        }
        for (var i = 0; i < 4; i++)
        {
            var a = i * Mathf.Pi / 2;
            var q = at + V(Mathf.Cos(a) * (r1 + 0.3f), h, Mathf.Sin(a) * (r1 + 0.3f));
            Box(q.X - 0.22f, q.Y - 0.1f, q.Z - 0.22f, q.X + 0.22f, q.Y + 0.4f, q.Z + 0.22f, RedLight, bottom: true);
        }
        // ladder cage up the side
        _k.Beam(V(x + r0 + 0.1f, 2.4f, z), V(x + r1 + 0.25f, h - 0.5f, z), 0.5f, 0.12f, Steel);
    }

    private static void CoolingTower(float x, float z)
    {
        var at = V(x, 0, z);
        const float waist = 4.4f, yw = 19f, b = 12.94f, top = 26f, y0 = 1.7f;
        float Rad(float y) => waist * Mathf.Sqrt(1 + (y - yw) * (y - yw) / (b * b));
        var shell = C(0xd3cdbd, Concrete);
        // basin with water, V-shaped leg ring, shell
        _k.Lathe(at, new[] { (8.3f, 0f), (8.3f, 0.7f), (7.9f, 0.7f), (7.9f, 0.35f) }, 28, C(0xa5a196, Concrete));
        _k.Disc(V(x, 0.36f, z), 7.9f, 28, C(0x3f7f8c, Water));
        const int legs = 18;
        for (var i = 0; i < legs; i++)
        {
            float a = Mathf.Tau * i / legs, a0 = a - Mathf.Tau / legs / 2, a1 = a + Mathf.Tau / legs / 2;
            var foot = at + V(Mathf.Cos(a) * 7.7f, 0.3f, Mathf.Sin(a) * 7.7f);
            _k.Tube(foot, at + V(Mathf.Cos(a0) * Rad(y0), y0, Mathf.Sin(a0) * Rad(y0)), 0.2f, 5, C(0x8f8b82, Concrete), caps: false);
            _k.Tube(foot, at + V(Mathf.Cos(a1) * Rad(y0), y0, Mathf.Sin(a1) * Rad(y0)), 0.2f, 5, C(0x8f8b82, Concrete), caps: false);
        }
        const int rings = 14;
        var p = new (float, float)[rings + 1];
        var bands = new Color[rings];
        for (var i = 0; i <= rings; i++)
        {
            var y = Mathf.Lerp(y0, top, i / (float)rings);
            p[i] = (Rad(y), y);
            if (i < rings) bands[i] = i == 0 ? Mul(shell, 0.8f) : i == rings - 2 ? C(0x2f8f86) : i % 2 == 0 ? shell : Mul(shell, 0.94f);
        }
        _k.Lathe(at, p, 28, shell, bands);
        _k.Lathe(at, p, 28, C(0x6d6a63, Concrete), inside: true);
        var rt = Rad(top);
        _k.Lathe(at, new[] { (rt + 0.02f, top - 0.6f), (rt + 0.35f, top - 0.5f), (rt + 0.35f, top), (rt - 0.3f, top), (rt - 0.3f, top - 0.5f) }, 28, C(0xb0aba0, Concrete));
        _k.Disc(V(x, top - 5f, z), Rad(top - 5f), 28, C(0xe9ecec));
        for (var i = 0; i < 6; i++)
        {
            var a = Mathf.Tau * i / 6 + 0.3f;
            var q = at + V(Mathf.Cos(a) * (rt + 0.1f), top, Mathf.Sin(a) * (rt + 0.1f));
            Box(q.X - 0.2f, q.Y, q.Z - 0.2f, q.X + 0.2f, q.Y + 0.4f, q.Z + 0.2f, RedLight, bottom: true);
        }
        // door and a pipe stub at the foot
        Box(x - 0.9f, 0, z + Rad(y0) - 0.4f, x + 0.9f, 2.4f, z + 8.5f, C(0x8f8b82, Concrete));
    }

    private static void Transformer(float x, float z)
    {
        var body = C(0x55726a, Metal);
        Box(x - 1.2f, 0, z - 1.6f, x + 1.2f, 0.25f, z + 1.6f, Conc);
        Box(x - 0.9f, 0.25f, z - 1.2f, x + 0.9f, 2.3f, z + 1.2f, body);
        for (var i = 0; i < 6; i++)
        {
            Box(x - 1.25f, 0.5f, z - 1.05f + i * 0.4f, x - 0.9f, 2.0f, z - 0.95f + i * 0.4f, Mul(body, 0.8f));
            Box(x + 0.9f, 0.5f, z - 1.05f + i * 0.4f, x + 1.25f, 2.0f, z - 0.95f + i * 0.4f, Mul(body, 0.8f));
        }
        _k.Tube(V(x, 2.3f, z + 0.2f), V(x, 2.9f, z + 0.2f), 0.5f, 8, Mul(body, 1.15f));
        for (var i = -1; i <= 1; i++)
            _k.Lathe(V(x + i * 0.6f, 2.3f, z - 0.6f), new[] { (0.2f, 0f), (0.1f, 0.3f), (0.22f, 0.45f), (0.1f, 0.6f), (0.22f, 0.75f), (0.1f, 0.9f), (0.18f, 1.05f), (0.06f, 1.3f) }, 6, C(0xb5653a, Gloss));
    }

    private static void PowerPlant()
    {
        Lot(23.6f, Asph, Conc);
        Rect(-23.3f, 21.3f, 2.3f, 23.3f, 0.07f, Lawn);
        Rect(9.2f, 21.3f, 23.3f, 23.3f, 0.07f, Lawn);
        Rect(-21.5f, -22.5f, 5, 7.2f, 0.06f, C(0xa9a69c, Concrete));
        Rect(5.2f, -22.5f, 22.8f, 12, 0.06f, C(0x9d9a90, Concrete));
        for (var z = 8.5f; z < 22; z += 3.2f) Box(5.65f, 0.04f, z, 5.85f, 0.075f, z + 1.6f, Line);

        // --- boiler house: tall clad block in an external steel frame, bunker penthouse on top
        var clad = C(0x4f6a82, Metal);
        Box(-19, 0, -21, -6, 7, -9, C(0xbdb7a6, Concrete));
        Box(-19, 7, -21, -6, 21, -9, clad);
        Box(-19.05f, 17.2f, -21.05f, -5.95f, 18.6f, -8.95f, C(0xe58a2c));
        Box(-17, 21, -19.5f, -8, 25, -10.5f, C(0x3d5468, Metal));
        Box(-17.3f, 25, -19.8f, -7.7f, 25.4f, -10.2f, C(0xcfd3d6, Metal));
        Exoframe(-19, -21, -6, -9, 0, 21.6f, 4, 3, new[] { 7f, 12f, 17f, 21.4f }, C(0x9b3f2c, Metal));
        Wins(-19, -21, -6, -9, 2.2f, 1.5f, 2.6f, 3.25f, 2 | 8, White, 0.7f, false);
        Wins(-19, -21, -6, -9, 9f, 1.2f, 1.6f, 3.25f, 2 | 4 | 8, White, 0.6f, false);
        Wins(-17, -19.5f, -8, -10.5f, 22.3f, 1.0f, 1.2f, 2.2f, 15, White, 0.8f, false);
        Parapet(-19, -21, -6, -9, 21, 1.0f, 0.12f, Yellow);
        for (var i = 0; i < 3; i++) RoofVent(-15.5f + i * 3f, -15, 25.4f, 0.7f);
        // flue ducts to the stacks
        _k.Beam(V(-6, 13, -17.5f), V(-2.6f, 9, -17.5f), 2.0f, 2.0f, C(0x8a9299, Metal));
        _k.Beam(V(-6, 13, -11.5f), V(-2.6f, 9, -11.5f), 2.0f, 2.0f, C(0x8a9299, Metal));
        Stack(-1.5f, -17.5f, 42, 2.0f, 1.3f);
        Stack(-1.5f, -11.5f, 38, 1.9f, 1.25f);

        // --- turbine hall: long shed with tall glazing, a teal band, a roof monitor
        var hall = C(0xe3d6ac, Metal);
        Box(-19, 0, -9, -3, 10, 3, hall);
        Box(-19.1f, 0, -9.1f, -2.9f, 1.2f, 3.1f, C(0x8f8b80, Concrete));
        Box(-19.08f, 8.2f, -9.08f, -2.92f, 9.3f, 3.08f, C(0x2a9d8f));
        _k.Gable(-19.4f, -9.4f, -2.6f, 3.4f, 10, 1.6f, C(0x6f7f8c, Roof), ends: hall);
        Box(-16.5f, 10.6f, -4.6f, -5.5f, 12.9f, -1.4f, C(0xd9dcd8, Metal));
        _k.Gable(-16.9f, -5f, -5.1f, -1f, 12.9f, 0.8f, C(0x2a9d8f, Roof));
        Wins(-16.5f, -4.6f, -5.5f, -1.4f, 11.2f, 1.5f, 1.1f, 2.1f, 3, White, 0.85f, false);
        for (var i = 0; i < 5; i++)
        {
            var x = -18f + i * 3.1f;
            Pane4(V(x - 0.15f, 2.05f, 3.06f), Vector3.Right, Vector3.Back, 2.3f, 5.6f, White);
            Pane4(V(x, 2.2f, 3.12f), Vector3.Right, Vector3.Back, 2.0f, 5.3f, C(0x7fb6c9, Curtain));
            Box(x + 2.25f, 1.2f, 3, x + 2.75f, 8.2f, 3.3f, Mul(hall, 0.86f));
        }
        Pane4(V(-3 + 0.06f, 0.1f, -7.5f), Vector3.Back, Vector3.Right, 4.6f, 5.6f, White);
        Pane4(V(-3 + 0.12f, 0.1f, -7.2f), Vector3.Back, Vector3.Right, 4.0f, 5.2f, C(0x2f6fb8, Metal));
        Wins(-19, -9, -3, 3, 3f, 1.6f, 3.6f, 3.0f, 8, White, 0.8f, false);
        for (var i = 0; i < 4; i++) RoofVent(-17.5f + i * 4.4f, 1.2f, 10.5f, 0.55f);

        // --- office annex in front of the hall
        Block(-19, 3, -10, 7, 0, 2, 3.4f, C(0xd9d2c0), White, C(0x7d8288, Concrete), sides: 1 | 4 | 8, pitch: 2.2f);
        Door(V(-11.2f, 0.1f, 7), Vector3.Right, Vector3.Back, 1.4f, 2.4f, C(0x2a9d8f));
        AcUnit(-16.5f, 5, 6.85f);
        AcUnit(-13.5f, 5, 6.85f, 90);

        // --- cooling towers and their pipes
        CoolingTower(14, -13.5f);
        CoolingTower(14, 3.5f);
        var blue = C(0x2f6fb8, Gloss);
        var green = C(0x3e9b5a, Gloss);
        Pipe(new[] { V(-3, 1.4f, -1.5f), V(3.5f, 1.4f, -1.5f), V(3.5f, 1.4f, -13.5f), V(6f, 1.4f, -13.5f) }, 0.55f, blue);
        Pipe(new[] { V(-3, 1.4f, 0.5f), V(5f, 1.4f, 0.5f), V(5f, 1.4f, 3.5f), V(6f, 1.4f, 3.5f) }, 0.55f, green);
        Pipe(new[] { V(-3, 3.2f, -0.5f), V(1.5f, 3.2f, -0.5f), V(1.5f, 3.2f, -6.5f), V(-0.5f, 3.2f, -9.6f) }, 0.32f, C(0xe9b93a, Gloss));
        foreach (var (px, pz) in new[] { (0.5f, -1.5f), (3.5f, -7f), (2f, 0.5f), (1.5f, -4f) }) Box(px - 0.7f, 0, pz - 0.35f, px + 0.7f, 0.9f, pz + 0.35f, Conc);
        Valve(V(1f, 1.4f, -1.5f), 0.55f, Red);
        Valve(V(3f, 1.4f, 0.5f), 0.55f, Red);

        // --- coal yard, hopper and the conveyor climbing to the bunkers
        Rect(-23, 8.2f, -7.2f, 21, 0.07f, C(0x3a3a3c, Dirt));
        Box(-23, 0, 8, -7, 0.9f, 8.3f, Conc);
        Box(-7.3f, 0, 8, -7, 0.9f, 21, Conc);
        _k.Lathe(V(-13, 0, 15), new[] { (5.6f, 0f), (4.6f, 1.4f), (2.6f, 3.4f), (0.8f, 4.6f), (0f, 4.8f) }, 12, C(0x26272a, Dirt), sx: 1.15f, sz: 0.9f);
        _k.Lathe(V(-18.5f, 0, 12.5f), new[] { (3.2f, 0f), (2.2f, 1.4f), (0.7f, 2.6f), (0f, 2.8f) }, 10, C(0x2c2d30, Dirt));
        // stacker boom over the pile
        Lattice(V(-10, 0, 19), 1.6f, 1.0f, 7, 4, Yellow);
        _k.Beam(V(-10, 7, 19), V(-14.5f, 6.2f, 15.5f), 0.9f, 0.5f, Yellow);
        Box(-10.8f, 7, 18.2f, -9.2f, 8.4f, 19.8f, C(0xe9b93a));
        // transfer house and inclined gallery on trestles
        var gallery = C(0x5c6f7c, Metal);
        Box(-22.6f, 0, 9, -20, 5.5f, 12, C(0x7a8792, Metal));
        _k.Gable(-22.9f, 8.7f, -19.7f, 12.3f, 5.5f, 0.9f, C(0x9b3f2c, Roof), alongZ: true);
        Vector3 g0 = V(-21.2f, 4.6f, 9), g1 = V(-21.2f, 22.5f, -14);
        _k.Beam(g0, g1, 1.7f, 1.9f, gallery);
        _k.Beam(g0 + Up * 1.0f, g1 + Up * 1.0f, 1.9f, 0.14f, C(0x9b3f2c, Roof));
        foreach (var f in new[] { 0.3f, 0.58f, 0.86f })
        {
            var q = g0.Lerp(g1, f) - Up * 0.9f;
            _k.Beam(V(q.X - 1.3f, 0, q.Z), q, 0.26f, 0.26f, C(0x9b3f2c, Metal));
            _k.Beam(V(q.X + 1.3f, 0, q.Z), q, 0.26f, 0.26f, C(0x9b3f2c, Metal));
            _k.Beam(V(q.X - 0.65f, q.Y * 0.5f, q.Z), V(q.X + 0.65f, q.Y * 0.5f, q.Z), 0.18f, 0.18f, C(0x9b3f2c, Metal));
        }
        Box(-22.2f, 21, -16.5f, -19, 24.5f, -13, C(0x7a8792, Metal));
        _k.Beam(V(-19, 23, -14.8f), V(-16.5f, 24.2f, -14.8f), 1.6f, 1.6f, gallery);
        _k.Beam(V(-20.6f, 0, -14.8f), V(-20.6f, 21, -14.8f), 0.4f, 0.4f, C(0x9b3f2c, Metal));

        // --- fuel oil tanks in a bund
        Parapet(-6.2f, 8.2f, 2.2f, 20.2f, 0, 0.8f, 0.25f, Conc);
        Rect(-6, 8.4f, 2, 20, 0.07f, C(0x8d8a80, Dirt));
        Tank(-2f, 11.3f, 2.5f, 6.2f, C(0xecebe4), C(0xe58a2c));
        Tank(-2f, 17.1f, 2.5f, 5.2f, C(0xecebe4), C(0x2f6fb8));
        Pipe(new[] { V(-2, 0.7f, 8.8f), V(-2, 0.7f, 7.6f), V(-6.5f, 0.7f, 7.6f) }, 0.22f, C(0xe58a2c, Gloss), false);

        // --- switchyard: transformers, gantry, lattice pylon
        Rect(14.2f, 12.6f, 22.8f, 21f, 0.07f, C(0x9c988c, Dirt));
        for (var i = 0; i < 3; i++) Transformer(16f + i * 2.9f, 18.4f);
        var gal = C(0xaeb6bc, Metal);
        Lattice(V(15, 0, 14.4f), 1.1f, 0.6f, 8, 4, gal, 0.1f);
        Lattice(V(22, 0, 14.4f), 1.1f, 0.6f, 8, 4, gal, 0.1f);
        _k.Beam(V(14.6f, 8.2f, 14.4f), V(22.4f, 8.2f, 14.4f), 0.5f, 0.5f, gal);
        Lattice(V(20.2f, 0, 9.4f), 2.4f, 0.7f, 17, 6, gal, 0.13f);
        foreach (var y in new[] { 12f, 14.5f, 17f })
        {
            _k.Beam(V(17.4f, y, 9.4f), V(23f, y, 9.4f), 0.22f, 0.22f, gal);
            foreach (var ax in new[] { 17.6f, 22.8f })
            {
                _k.Tube(V(ax, y - 0.9f, 9.4f), V(ax, y, 9.4f), 0.13f, 5, C(0xb5653a, Gloss));
                _k.Beam(V(ax, y - 0.9f, 9.4f), V(ax < 20 ? 16.6f : 20.9f, 8.3f, 14.4f), 0.05f, 0.05f, Tyre);
            }
        }
        for (var i = 0; i < 3; i++)
        {
            _k.Tube(V(16f + i * 2.9f, 7.2f, 14.4f), V(16f + i * 2.9f, 8f, 14.4f), 0.13f, 5, C(0xb5653a, Gloss));
            _k.Beam(V(16f + i * 2.9f, 7.2f, 14.4f), V(16f + i * 2.9f, 3.5f, 17.8f), 0.05f, 0.05f, Tyre);
        }
        Box(20.05f, 17, 9.25f, 20.35f, 17.5f, 9.55f, RedLight, bottom: true);
        Fence(14.2f, 12.6f, 14.2f, 21, Yellow, 1.6f, false);
        Fence(14.2f, 12.6f, 22.8f, 12.6f, Yellow, 1.6f, false);
        Fence(14.2f, 21, 22.8f, 21, Yellow, 1.6f, false);

        // --- gate, parking, lights, green edge
        Box(9.4f, 0, 21.2f, 12.4f, 3, 23.2f, C(0xe6dcc0));
        Box(9.1f, 3, 20.6f, 12.7f, 3.25f, 23.4f, C(0x2a9d8f));
        Wins(9.4f, 21.2f, 12.4f, 23.2f, 1.1f, 1.0f, 1.2f, 1.5f, 1 | 8, White, 1f, false);
        Box(8.7f, 0, 22.3f, 9.0f, 1.2f, 22.6f, Yellow);
        for (var i = 0; i < 6; i++) Box(3.0f + i * 0.95f, 1.0f, 22.38f, 3.95f + i * 0.95f, 1.16f, 22.52f, i % 2 == 0 ? C(0xd23a2a, Gloss) : Line);
        ParkingRow(8.6f, 12.8f, 2, 1);
        Car(11.2f, 9.5f, 20);
        Perimeter(23.3f, C(0x596068, Metal), 2.6f, 9.0f, C(0xb9b5aa, Concrete));
        Floodlight(-7.6f, 21.5f, 135);
        Floodlight(5f, 6.5f, 200);
        Floodlight(22.6f, -4.5f, 180);
        StreetLamp(2.9f, 12, 0);
        StreetLamp(2.9f, 19, 0);
        Tree(-20, 22.3f, 0.8f, 1);
        Tree(-15, 22.3f, 0.75f, 1);
        Tree(-3, 22.3f, 0.8f, 1);
        Tree(15, 22.4f, 0.7f, 4);
        Tree(18, 22.4f, 0.7f, 4);
        Tree(21, 22.4f, 0.7f, 4);
    }

    // ---------------------------------------------------------------- 2. water works (48 m)

    private static void WaterTower(float x, float z)
    {
        var at = V(x, 0, z);
        var steel = C(0xdfe4e6, Metal);
        Box(x - 6, 0, z - 6, x + 6, 0.25f, z + 6, Conc);
        const int legs = 6;
        Vector3 Leg(int i, float y) { var a = Mathf.Tau * i / legs + 0.26f; var r = Mathf.Lerp(5.2f, 3.9f, y / 15f); return at + V(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); }
        for (var i = 0; i < legs; i++)
        {
            var j = (i + 1) % legs;
            _k.Tube(Leg(i, 0), Leg(i, 15.6f), 0.28f, 6, steel, caps: false);
            Box(Leg(i, 0).X - 0.6f, 0.25f, Leg(i, 0).Z - 0.6f, Leg(i, 0).X + 0.6f, 0.7f, Leg(i, 0).Z + 0.6f, Conc);
            foreach (var y in new[] { 5f, 10f, 14.6f }) _k.Tube(Leg(i, y), Leg(j, y), 0.14f, 5, steel, caps: false);
            _k.Tube(Leg(i, 0.6f), Leg(j, 5), 0.07f, 4, steel, caps: false);
            _k.Tube(Leg(j, 0.6f), Leg(i, 5), 0.07f, 4, steel, caps: false);
            _k.Tube(Leg(i, 5), Leg(j, 10), 0.07f, 4, steel, caps: false);
            _k.Tube(Leg(j, 5), Leg(i, 10), 0.07f, 4, steel, caps: false);
        }
        _k.Tube(at, at + Up * 14.5f, 0.85f, 10, C(0x2f6fb8, Gloss));
        _k.Tube(at + Up * 6.9f, at + Up * 7.2f, 1.15f, 10, C(0x235a96, Gloss));
        var sky = C(0x74bfe8, Gloss);
        var white = C(0xf2f3ef, Gloss);
        var navy = C(0x2463b0, Gloss);
        _k.Lathe(at, new[] { (0.85f, 13.2f), (3.4f, 14.2f), (5.5f, 15.8f), (6.5f, 17.6f), (6.6f, 18.6f), (6.5f, 19.6f), (5.6f, 21.4f), (3.4f, 22.9f), (1.2f, 23.5f), (0f, 23.6f) }, 20,
            sky, new[] { white, sky, sky, navy, white, sky, sky, white, white });
        // catwalk round the equator, vent and beacon on the crown, ladder down a leg
        _k.Lathe(at, new[] { (6.6f, 16.9f), (7.5f, 17.0f), (7.5f, 17.12f), (6.5f, 17.12f) }, 20, Steel);
        _k.Lathe(at, new[] { (7.5f, 17.12f), (7.5f, 18.1f) }, 20, Yellow);
        _k.Lathe(at, new[] { (7.5f, 17.12f), (7.5f, 18.1f) }, 20, Yellow, inside: true);
        _k.Tube(at + Up * 23.5f, at + Up * 24.4f, 0.35f, 6, Steel);
        Box(x - 0.22f, 24.4f, z - 0.22f, x + 0.22f, 24.9f, z + 0.22f, RedLight, bottom: true);
        _k.Beam(Leg(0, 0.3f) + V(0.3f, 0, 0), Leg(0, 16.9f) + V(2.6f, 0, 0.7f), 0.5f, 0.1f, Steel);
    }

    private static void Basin(float x0, float z0, float x1, float z1, float h, Color water, Color wall, float t = 0.45f)
    {
        Parapet(x0, z0, x1, z1, 0, h, t, wall);
        Rect(x0 + t, z0 + t, x1 - t, z1 - t, h - 0.35f, water);
    }

    private static void WaterWorks()
    {
        Lot(23.6f, Lawn, Conc);
        var yard = C(0xbdb8ac, Concrete);
        Rect(-3.2f, -8.5f, 22.4f, 23.3f, 0.06f, yard);
        Rect(-22.5f, -4.2f, -3.2f, 1.6f, 0.06f, yard);
        Rect(-3, 2, 3, 23.3f, 0.07f, Asph);
        Rect(3, 13.2f, 12.2f, 20.4f, 0.07f, Asph);
        for (var z = 4f; z < 22; z += 3.2f) Box(-0.1f, 0.04f, z, 0.1f, 0.085f, z + 1.6f, Line);

        WaterTower(-13, -13);

        // --- pump house: brick hall with a slate gable roof and tall windows
        var brick = C(0xb05a3c, Brick);
        Box(3, 0, -21, 21, 6.6f, -9.5f, brick);
        Box(2.85f, 0, -21.15f, 21.15f, 0.9f, -9.35f, C(0x8d8a80, Concrete));
        Box(2.9f, 6.2f, -21.1f, 21.1f, 6.7f, -9.4f, White);
        _k.Gable(2.4f, -21.6f, 21.6f, -8.9f, 6.7f, 3.0f, C(0x4e6478, Roof), ends: brick);
        Wins(3, -21, 21, -9.5f, 1.7f, 1.5f, 3.4f, 3.4f, 1 | 2, White, 0.8f);
        Wins(3, -21, 21, -9.5f, 1.7f, 1.5f, 3.4f, 3.6f, 4 | 8, White, 0.8f);
        _k.Lathe(V(21.06f, 7.6f, -15.25f), new[] { (0f, 0f), (0.9f, 0f) }, 12, White);
        Door(V(10.5f, 0.1f, -9.5f), Vector3.Right, Vector3.Back, 3.0f, 3.6f, C(0x2463b0, Metal));
        for (var i = 0; i < 4; i++) RoofVent(5.5f + i * 4.3f, -15.25f, 9.45f, 0.6f);
        Box(15.8f, 0, -9.5f, 20.8f, 3.6f, -6.6f, C(0xd9d2c0));
        Box(15.6f, 3.6f, -9.5f, 21f, 3.9f, -6.4f, C(0x4e6478, Roof));
        Wins(15.8f, -9.5f, 20.8f, -6.6f, 1.3f, 1.0f, 1.3f, 1.7f, 1 | 4, White, 0.9f);

        // --- pipe gallery: mains leaving the hall, each with a valve
        var blue = C(0x2f7fd0, Gloss);
        Pipe(new[] { V(5f, 1.1f, -9.5f), V(5f, 1.1f, -1.3f), V(-11f, 1.1f, -1.3f), V(-13f, 1.1f, -3.2f), V(-13f, 1.1f, -12f) }, 0.6f, blue);
        Pipe(new[] { V(7.6f, 1.1f, -9.5f), V(7.6f, 1.1f, -3.4f), V(-19.5f, 1.1f, -3.4f), V(-19.5f, 1.1f, 3.4f) }, 0.5f, C(0x3aa6a0, Gloss));
        Pipe(new[] { V(13f, 1.1f, -9.5f), V(13f, 1.1f, 2.2f) }, 0.6f, blue);
        Valve(V(5f, 1.1f, -6.5f), 0.6f, Red);
        Valve(V(7.6f, 1.1f, -6.5f), 0.5f, Red);
        Valve(V(13f, 1.1f, -4.5f), 0.6f, Red);
        Valve(V(-4f, 1.1f, -1.3f), 0.6f, Yellow);
        foreach (var (px, pz) in new[] { (5f, -4f), (0f, -1.3f), (-8f, -1.3f), (13f, -1.5f), (-12f, -3.4f), (-2f, -3.4f) }) Box(px - 0.8f, 0, pz - 0.4f, px + 0.8f, 0.55f, pz + 0.4f, Conc);

        // --- settling basins with a travelling scraper bridge
        var wall = C(0xc6c1b4, Concrete);
        Basin(-22, 3, -5, 10.6f, 1.5f, C(0x5fa89a, Water), wall);
        Basin(-22, 11.6f, -5, 19.2f, 1.5f, C(0x3f9fd2, Water), wall);
        Rect(-22, 10.6f, -5, 11.6f, 1.5f, C(0x9a968c, Concrete));
        Rail(V(-22, 1.5f, 10.7f), V(-5, 1.5f, 10.7f), Yellow, 1.0f);
        Rail(V(-22, 1.5f, 11.5f), V(-5, 1.5f, 11.5f), Yellow, 1.0f);
        foreach (var (bx, bz0, bz1) in new[] { (-15f, 3f, 10.6f), (-10f, 11.6f, 19.2f) })
        {
            Box(bx - 0.7f, 1.6f, bz0, bx + 0.7f, 1.85f, bz1, C(0x2f7fd0, Metal));
            Rail(V(bx - 0.65f, 1.85f, bz0), V(bx - 0.65f, 1.85f, bz1), Yellow, 0.9f);
            Rail(V(bx + 0.65f, 1.85f, bz0), V(bx + 0.65f, 1.85f, bz1), Yellow, 0.9f);
            Box(bx - 0.5f, 1.85f, (bz0 + bz1) / 2 - 0.6f, bx + 0.5f, 2.7f, (bz0 + bz1) / 2 + 0.6f, C(0xe58a2c, Gloss));
        }
        for (var i = 0; i < 5; i++) Box(-21.4f + i * 3.6f, 1.15f, 3.5f, -21.1f + i * 3.6f, 1.3f, 10.1f, C(0xd9d6cc, Concrete));
        Steps(-4.9f, -3.6f, 10.4f, 1.5f, 5, 0.34f, wall);

        // --- covered clear-water reservoir
        var rz = V(13, 0, 7.6f);
        _k.Lathe(rz, new[] { (5.6f, 0f), (5.6f, 0.4f), (5.2f, 0.4f), (5.2f, 2.6f), (5.2f, 3.3f), (5.2f, 4.0f), (5.4f, 4.0f), (5.4f, 4.3f), (3.6f, 5.3f), (0f, 5.8f) }, 24,
            White, new[] { Conc, Conc, C(0xeef0ee), C(0x2f7fd0), C(0xeef0ee), DarkSteel, DarkSteel, C(0x9fc4dc, Metal), C(0x9fc4dc, Metal) });
        _k.Tube(rz + Up * 5.7f, rz + Up * 6.5f, 0.5f, 8, Steel);
        Stair(V(13 - 6.6f, 0.1f, 12.2f), V(13 - 4.6f, 4.3f, 10.4f), 0.9f, Steel);

        // --- dosing house with chemical tanks
        Block(4, 14.4f, 9.4f, 19.6f, 0, 1, 3.6f, C(0xf0ede2), C(0x3aa6a0), C(0x7d8288, Concrete), sides: 1 | 8 | 4, pitch: 2.0f);
        Door(V(5.2f, 0.1f, 19.6f), Vector3.Right, Vector3.Back, 1.2f, 2.3f, C(0x3aa6a0));
        _k.Lathe(V(10.9f, 0, 15.3f), new[] { (0.9f, 0f), (0.9f, 2.8f), (0.5f, 3.3f), (0f, 3.4f) }, 10, C(0x58b36b, Gloss));
        _k.Lathe(V(10.9f, 0, 17.6f), new[] { (0.9f, 0f), (0.9f, 2.8f), (0.5f, 3.3f), (0f, 3.4f) }, 10, C(0xf0c23a, Gloss));

        ParkingRow(3.4f, 20.6f, 3, -1, 0.7f);
        Perimeter(23.3f, C(0x3f6f9f, Metal), -3.2f, 3.2f, C(0xb05a3c, Brick));
        StreetLamp(-3.6f, 6, 0);
        StreetLamp(-3.6f, 16, 0);
        StreetLamp(12.6f, 13.6f, 90);
        Floodlight(1.5f, -8f, 150, 10);
        GlobeLamp(-21.5f, 1.2f);
        foreach (var (tx, tz, ty) in new[] { (-21f, -21f, 1), (-4f, -21.5f, 0), (-0.5f, -17f, 0), (-21.5f, -6.5f, 0), (21.5f, 0f, 2), (21.5f, 15f, 2), (21.5f, 21f, 2), (-21f, 21.5f, 0), (-15f, 21.5f, 3), (-8f, 21.5f, 0) })
            Tree(tx, tz, R(0.75f, 0.95f), ty);
        FlowerBed(6.5f, 21.9f, 0.9f, Blooms, 2.2f, 1);
    }

    // ---------------------------------------------------------------- 3. sewage treatment plant (48 m)

    private static void Clarifier(float x, float z, float r, Color water, float arm)
    {
        var at = V(x, 0, z);
        var wall = C(0xc4bfb2, Concrete);
        _k.Lathe(at, new[] { (r + 0.55f, 0f), (r + 0.55f, 1.5f), (r, 1.5f), (r, 1.0f) }, 28, wall);
        _k.Disc(V(x, 1.1f, z), r, 28, water);
        _k.Lathe(at, new[] { (r - 0.9f, 1.0f), (r - 0.9f, 1.32f), (r - 1.0f, 1.32f), (r - 1.0f, 1.0f) }, 28, C(0x6d6a62, Concrete));
        _k.Disc(V(x, 1.13f, z), r * 0.42f, 20, Mul(water, 0.82f));
        _k.Lathe(at, new[] { (1.0f, 1.0f), (1.0f, 2.0f), (1.3f, 2.0f), (1.3f, 2.2f), (0f, 2.2f) }, 12, wall);
        var m = _k.Mark();
        Box(-0.3f, 2.2f, -0.65f, r + 0.4f, 2.4f, 0.65f, C(0x4f8fbf, Metal), bottom: true);
        Rail(V(0, 2.4f, -0.6f), V(r + 0.3f, 2.4f, -0.6f), Yellow, 0.9f);
        Rail(V(0, 2.4f, 0.6f), V(r + 0.3f, 2.4f, 0.6f), Yellow, 0.9f);
        Box(-0.7f, 2.4f, -0.7f, 0.7f, 3.4f, 0.7f, C(0x2f6fb8, Gloss));
        Box(-(r - 1.2f), 1.25f, -0.12f, 0, 1.45f, 0.12f, DarkSteel, bottom: true);
        Box(-(r - 1.2f), 1.25f, -0.12f, -(r - 1.4f), 2.3f, 0.12f, DarkSteel);
        _k.Beam(V(-(r - 1.3f), 2.3f, 0), V(0, 3.2f, 0), 0.08f, 0.08f, DarkSteel);
        Box(r - 0.2f, 0.9f, -0.2f, r + 0.1f, 2.2f, 0.2f, DarkSteel);
        _k.Place(m, V(x, 0, z), arm);
    }

    private static void Digester(float x, float z)
    {
        var at = V(x, 0, z);
        var body = C(0xe9c85c);
        var band = C(0x8a6a2c, Metal);
        _k.Lathe(at, new[] { (2.6f, 0f), (2.6f, 0.5f), (3.5f, 1.6f), (4.1f, 3.6f), (4.1f, 4.0f), (4.1f, 6.4f), (4.1f, 6.8f), (3.5f, 8.8f), (2.2f, 10.2f), (1.1f, 10.9f), (1.1f, 11.8f), (0f, 11.9f) }, 18,
            body, new[] { Conc, body, body, band, body, band, body, body, body, C(0xd9dcd8, Metal), C(0xd9dcd8, Metal) });
        _k.Lathe(at, new[] { (1.1f, 10.9f), (2.0f, 10.95f), (2.0f, 11.05f) }, 12, Steel);
        _k.Lathe(at, new[] { (2.0f, 11.05f), (2.0f, 11.95f) }, 12, Yellow);
        _k.Lathe(at, new[] { (2.0f, 11.05f), (2.0f, 11.95f) }, 12, Yellow, inside: true);
    }

    private static void SewagePlant()
    {
        Lot(23.6f, Lawn, Conc);
        var yard = C(0xb9b4a8, Concrete);
        Rect(-5.6f, -22.5f, 22.6f, 23.3f, 0.06f, yard);
        Rect(-22.6f, -5.2f, -5.6f, 10.4f, 0.055f, yard);
        Rect(-3.4f, 10.6f, 3.0f, 23.3f, 0.07f, Asph);
        Rect(-3.4f, 9.2f, 22.4f, 11.4f, 0.07f, Asph);

        var murky = C(0x7c8a52, Water);
        var clear = C(0x5aa3a6, Water);
        Clarifier(-14, -14, 7.2f, murky, 25);
        Clarifier(2.6f, -14.6f, 6.8f, clear, 140);
        Clarifier(-14.4f, 2.6f, 6.4f, clear, -70);

        // --- aeration basins: three lanes of bubbling brown water with walkways
        var wall = C(0xc4bfb2, Concrete);
        var brown = C(0x8f7a4c, Water);
        for (var i = 0; i < 3; i++)
        {
            var z0 = -5.6f + i * 4.6f;
            Basin(-3.6f, z0, 12.4f, z0 + 4.6f, 1.7f, brown, wall, 0.4f);
            for (var j = 0; j < 22; j++)
                _k.Disc(V(R(-2.6f, 11.6f), 1.37f, z0 + R(0.9f, 3.7f)), R(0.25f, 0.6f), 7, C(0xcfc6a2, Water));
            if (i > 0) Rail(V(-3.6f, 1.7f, z0 + 0.3f), V(12.4f, 1.7f, z0 + 0.3f), Yellow, 0.9f);
        }
        Rail(V(-3.4f, 1.7f, -5.4f), V(12.2f, 1.7f, -5.4f), Yellow, 0.9f);
        var airc = C(0x4fa36a, Gloss);
        Pipe(new[] { V(15f, 2.3f, 2f), V(13f, 2.3f, 2f), V(13f, 2.3f, -5.2f) }, 0.32f, airc);
        Pipe(new[] { V(13f, 2.3f, 2f), V(13f, 2.3f, 7.8f) }, 0.32f, airc);
        for (var i = 0; i < 3; i++)
        {
            var z = -3.3f + i * 4.6f;
            _k.Tube(V(13f, 2.3f, z), V(-2.8f, 2.3f, z), 0.16f, 6, airc);
            for (var j = 0; j < 5; j++) _k.Tube(V(-1.5f + j * 3.2f, 1.3f, z), V(-1.5f + j * 3.2f, 2.3f, z), 0.09f, 5, airc);
        }
        Steps(-5.0f, -3.7f, 8.3f, 1.7f, 6, 0.32f, wall);

        // --- blower house
        var bh = C(0x6f9fc4, Metal);
        Box(14.6f, 0, -2.2f, 21.6f, 4.6f, 6.6f, bh);
        Box(14.5f, 0, -2.3f, 21.7f, 0.7f, 6.7f, C(0x8d8a80, Concrete));
        _k.Gable(14.2f, -2.6f, 22f, 7f, 4.6f, 1.5f, C(0xd9dcd8, Roof), alongZ: true, ends: bh);
        Wins(14.6f, -2.2f, 21.6f, 6.6f, 1.6f, 1.6f, 1.4f, 2.6f, 1 | 4 | 8, White, 0.7f);
        Door(V(17f, 0.1f, 6.6f), Vector3.Right, Vector3.Back, 2.2f, 2.8f, C(0x2f6fb8, Metal), false);
        for (var i = 0; i < 3; i++) Box(15.4f + i * 2f, 2.2f, -2.3f, 16.8f + i * 2f, 3.6f, -2.2f, DarkSteel);

        // --- digesters with a link bridge, gas line and flare
        Digester(17.6f, -17.4f);
        Digester(17.6f, -8.6f);
        _k.Beam(V(17.6f, 11.0f, -15.6f), V(17.6f, 11.0f, -10.4f), 1.1f, 0.14f, Steel);
        Rail(V(17.05f, 11.05f, -15.6f), V(17.05f, 11.05f, -10.4f), Yellow, 0.9f);
        Rail(V(18.15f, 11.05f, -15.6f), V(18.15f, 11.05f, -10.4f), Yellow, 0.9f);
        Lattice(V(13.2f, 0, -13f), 1.6f, 1.6f, 11f, 5, C(0x9aa2a8, Metal), 0.1f);
        _k.Beam(V(13.9f, 11f, -13f), V(16.2f, 11f, -13f), 1.0f, 0.12f, Steel);
        var gas = C(0xf0c23a, Gloss);
        Pipe(new[] { V(17.6f, 11.9f, -8.6f), V(21.4f, 11.9f, -8.6f), V(21.4f, 0.8f, -8.6f), V(21.4f, 0.8f, -4.2f) }, 0.16f, gas, false);
        _k.Tube(V(22f, 0, -21.6f), V(22f, 9f, -21.6f), 0.22f, 6, C(0xb9bcc0, Metal));
        _k.Lathe(V(22f, 9f, -21.6f), new[] { (0.22f, 0f), (0.5f, 0.3f), (0.5f, 1.0f) }, 8, DarkSteel);
        _k.Lathe(V(22f, 9.6f, -21.6f), new[] { (0.35f, 0f), (0.42f, 0.5f), (0.2f, 1.3f), (0f, 1.9f) }, 7, C(0xff9a2a, Lamp));
        _g.Fan(V(22f, 0.14f, -21.6f), 6f, 12, new Color(0.6f, 0.36f, 0.14f), Colors.Black);

        // --- sludge pipes between the tanks
        var sludge = C(0x9a6a3a, Gloss);
        Pipe(new[] { V(-6.2f, 0.7f, -14f), V(-4.6f, 0.7f, -14.4f) }, 0.4f, sludge, false);
        Pipe(new[] { V(9.6f, 0.7f, -14.6f), V(11.6f, 0.7f, -14.6f), V(11.6f, 0.7f, -17.4f), V(14.6f, 0.7f, -17.4f) }, 0.35f, sludge);
        Pipe(new[] { V(-14.2f, 0.7f, -6.4f), V(-14.2f, 0.7f, -4.2f) }, 0.4f, sludge, false);
        Pipe(new[] { V(-7.6f, 0.7f, 2.6f), V(-3.8f, 0.7f, 2.6f) }, 0.4f, C(0x3f8fb0, Gloss), false);
        Valve(V(11.6f, 0.7f, -16f), 0.35f, Red);
        Valve(V(-5.4f, 0.7f, -14.2f), 0.4f, Red);

        // --- control and laboratory building
        var top = Block(6.4f, 13, 21.4f, 21, 0, 2, 3.5f, C(0xf0ece0), C(0x2a9d8f), C(0x7d8288, Concrete), pitch: 2.5f);
        Box(11.4f, 0, 21, 15.4f, 3.3f, 22.2f, C(0x9fd2cf, Curtain));
        Box(11.1f, 3.3f, 20.8f, 15.7f, 3.6f, 22.5f, C(0x2a9d8f));
        AcUnit(9f, 16f, top + 0.04f);
        AcUnit(12f, 16f, top + 0.04f);
        Box(16.5f, top, 14.5f, 20f, top + 2.2f, 18f, C(0xd9d2c0));
        _k.Tube(V(8f, top, 19.5f), V(8f, top + 4.5f, 19.5f), 0.07f, 5, Steel);
        _k.Disc(V(18.2f, top + 2.25f, 16.2f), 1.1f, 12, C(0x9aa2a8, Metal));

        // --- sludge drying beds
        var beds = new uint[] { 0x4a3a2a, 0x5e4a33, 0x6f5a3c, 0x3f3226 };
        for (var i = 0; i < 4; i++)
        {
            var x0 = -22.4f + i * 4.5f;
            Parapet(x0, 12.2f, x0 + 4.5f, 22f, 0, 0.6f, 0.25f, wall);
            Rect(x0 + 0.25f, 12.45f, x0 + 4.25f, 21.75f, 0.32f + i * 0.04f, C(beds[i], Dirt));
        }
        _k.Lathe(V(-15.6f, 0.3f, 15.5f), new[] { (1.5f, 0f), (0.9f, 0.7f), (0f, 1.0f) }, 8, C(0x3f3226, Dirt));

        Perimeter(23.3f, C(0x4f7f6a, Metal), -3.6f, 3.2f, C(0xb9b5aa, Concrete));
        ParkingRow(13.2f, 6.6f + 0.2f, 3, 1, 0.0f);
        Car(8.2f, 10.3f, 180);
        StreetLamp(3.4f, 12.5f, 180);
        StreetLamp(3.4f, 20.5f, 180);
        Floodlight(-5.2f, -6.2f, 45, 10);
        Floodlight(12.6f, 8.6f, 200, 10);
        foreach (var (tx, tz, ty) in new[] { (-21.5f, -22f, 2), (-22f, -4.5f, 2), (-22f, 10.6f, 0), (-5.5f, 22.3f, 4), (5f, 22.3f, 4), (22.3f, 11f, 4), (-6.5f, -22.3f, 2), (10.5f, -22.2f, 2), (-21.5f, -6.3f, 0) })
            Tree(tx, tz, R(0.7f, 0.9f), ty);
    }

    // ---------------------------------------------------------------- vehicles shared by several lots

    /// <summary>Box van or light truck, nose toward +X: cab, body, optional stripe and roof light bar.</summary>
    private static void Van(float x, float z, float yaw, Color body, Color? stripe = null, Color? bar = null, float len = 5.6f, float h = 2.5f)
    {
        var m = _k.Mark();
        var half = len / 2;
        Box(-half, 0.4f, -1.05f, half - 1.5f, h, 1.05f, body, bottom: true);
        Box(half - 1.5f, 0.4f, -1.05f, half, 1.35f, 1.05f, body, bottom: true);
        Box(half - 1.5f, 1.35f, -1.0f, half - 0.35f, 2.05f, 1.0f, C(0x1c242d, Gloss));
        Box(half - 1.5f, 2.05f, -1.0f, half - 0.45f, 2.12f, 1.0f, body);
        if (stripe is { } st)
        {
            Box(-half - 0.02f, 1.05f, -1.07f, half - 1.5f, 1.45f, 1.07f, st);
            Box(half - 1.5f, 0.75f, -1.07f, half + 0.02f, 1.05f, 1.07f, st);
        }
        if (bar is { } b) Box(half - 1.3f, 2.12f, -0.7f, half - 0.9f, 2.32f, 0.7f, b, bottom: true);
        foreach (var wx in new[] { -half + 1.1f, half - 1.0f })
        {
            Box(wx - 0.42f, 0, -1.1f, wx + 0.42f, 0.8f, -0.8f, Tyre);
            Box(wx - 0.42f, 0, 0.8f, wx + 0.42f, 0.8f, 1.1f, Tyre);
        }
        Box(half, 0.7f, -0.9f, half + 0.03f, 0.9f, -0.5f, LampWarm);
        Box(half, 0.7f, 0.5f, half + 0.03f, 0.9f, 0.9f, LampWarm);
        _k.Place(m, V(x, 0, z), yaw);
    }

    /// <summary>Patrol-style car: white with a coloured band and a light bar.</summary>
    private static void ServiceCar(float x, float z, float yaw, uint band, Color bar, uint paint = 0xf4f4f0)
    {
        Car(x, z, yaw, paint);
        var m = _k.Mark();
        Box(-1.0f, 0.5f, -0.925f, 0.9f, 0.78f, 0.925f, C(band, Gloss));
        Box(-0.5f, 1.46f, -0.56f, -0.2f, 1.6f, 0.56f, bar, bottom: true);
        _k.Place(m, V(x, 0, z), yaw);
    }

    private static void Bus(float x, float z, float yaw, uint paint)
    {
        var c = C(paint, Gloss);
        var m = _k.Mark();
        Box(-4.6f, 0.45f, -1.25f, 4.6f, 3.0f, 1.25f, c, bottom: true);
        Box(-4.5f, 3.0f, -1.15f, 4.5f, 3.12f, 1.15f, C(0xf4f4ee, Gloss));
        Box(-4.62f, 1.05f, -1.27f, 4.62f, 1.25f, 1.27f, C(0x23262b, Gloss));
        for (var i = 0; i < 7; i++)
        {
            Box(-4.2f + i * 1.15f, 1.7f, -1.28f, -3.3f + i * 1.15f, 2.6f, -1.25f, C(0x1c242d, Gloss));
            Box(-4.2f + i * 1.15f, 1.7f, 1.25f, -3.3f + i * 1.15f, 2.6f, 1.28f, C(0x1c242d, Gloss));
        }
        Box(4.6f, 1.6f, -1.1f, 4.64f, 2.7f, 1.1f, C(0x1c242d, Gloss));
        foreach (var wx in new[] { -3.0f, 3.0f })
        {
            Box(wx - 0.5f, 0, -1.3f, wx + 0.5f, 0.95f, -1.0f, Tyre);
            Box(wx - 0.5f, 0, 1.0f, wx + 0.5f, 0.95f, 1.3f, Tyre);
        }
        _k.Place(m, V(x, 0, z), yaw);
    }

    private static void GarbageTruck(float x, float z, float yaw, uint paint)
    {
        var c = C(paint, Gloss);
        var m = _k.Mark();
        Box(1.9f, 0.5f, -1.2f, 3.9f, 2.7f, 1.2f, C(0xf2f2ee, Gloss), bottom: true);
        Box(2.9f, 1.5f, -1.22f, 3.93f, 2.4f, 1.22f, C(0x1c242d, Gloss));
        Box(-3.6f, 0.9f, -1.25f, 1.7f, 3.2f, 1.25f, c, bottom: true);
        _k.Beam(V(-3.6f, 2.6f, 0), V(-4.5f, 1.3f, 0), 2.5f, 1.7f, Mul(c, 0.8f));
        Box(-3.6f, 1.9f, -1.28f, 1.7f, 2.2f, 1.28f, C(0xf2f2ee, Gloss));
        Box(-4.0f, 0.5f, -1.0f, 3.8f, 0.9f, 1.0f, DarkSteel);
        foreach (var wx in new[] { -2.6f, -1.4f, 2.8f })
        {
            Box(wx - 0.5f, 0, -1.28f, wx + 0.5f, 1.0f, -0.95f, Tyre);
            Box(wx - 0.5f, 0, 0.95f, wx + 0.5f, 1.0f, 1.28f, Tyre);
        }
        Box(2.4f, 2.7f, -0.5f, 2.8f, 2.9f, 0.5f, C(0xffa01e, Lamp), bottom: true);
        _k.Place(m, V(x, 0, z), yaw);
    }

    // ---------------------------------------------------------------- 4. landfill and recycling yard (48 m)

    private static void Skip(float x, float z, float yaw, uint paint, bool full)
    {
        var c = C(paint, Metal);
        var m = _k.Mark();
        Parapet(-2.6f, -1.15f, 2.6f, 1.15f, 0.25f, 1.7f, 0.14f, c);
        Rect(-2.5f, -1.05f, 2.5f, 1.05f, full ? 1.75f : 0.4f, full ? C(0x5a5148, Dirt) : Mul(c, 0.5f));
        for (var i = 0; i < 5; i++)
        {
            Box(-2.3f + i * 1.1f, 0.25f, -1.22f, -2.15f + i * 1.1f, 1.95f, -1.15f, Mul(c, 0.75f));
            Box(-2.3f + i * 1.1f, 0.25f, 1.15f, -2.15f + i * 1.1f, 1.95f, 1.22f, Mul(c, 0.75f));
        }
        Box(-2.4f, 0, -0.9f, 2.4f, 0.25f, 0.9f, DarkSteel);
        _k.Place(m, V(x, 0, z), yaw);
    }

    private static void GarbageDump()
    {
        Lot(23.6f, C(0x968c72, Dirt), Conc);
        Rect(-0.4f, 4.4f, 6.4f, 23.3f, 0.07f, Asph);
        Rect(-0.4f, 4.4f, 22.6f, 13.4f, 0.07f, Asph);
        Rect(-22.4f, 12.4f, -1.4f, 22.4f, 0.06f, C(0xaaa69a, Concrete));

        // --- the mound: grassed lower lifts, raw upper lifts, a working face with litter
        var at = V(-9.5f, 0, -8.5f);
        var slopeOld = C(0x7f9450, Grass);
        var slopeRaw = C(0x7d6a4c, Dirt);
        var bench = C(0xa3916a, Dirt);
        _k.Lathe(at, new[] { (11.2f, 0f), (9.6f, 2.4f), (8.4f, 2.5f), (7.0f, 4.7f), (5.8f, 4.8f), (4.4f, 6.6f), (2.0f, 7.0f), (0f, 7.1f) }, 22,
            slopeRaw, new[] { slopeOld, bench, slopeOld, bench, slopeRaw, C(0x6e6152, Dirt), C(0x6e6152, Dirt) }, sx: 1.14f, sz: 1.08f);
        uint[] litter = { 0xf2f2ee, 0x2f6fb8, 0x23262b, 0xd94a3a, 0xf0c23a, 0x3a9a7a, 0xcfcfc8, 0x7a5a3a };
        for (var i = 0; i < 90; i++)
        {
            float a = R(0, 6.28f), d = R(0, 5.4f);
            var y = d < 2.0f ? 7.0f : d < 4.4f ? Mathf.Lerp(7.0f, 6.6f, (d - 2f) / 2.4f) : Mathf.Lerp(6.6f, 5.0f, d - 4.4f);
            _k.OBox(at + V(Mathf.Cos(a) * d * 1.14f, y - 0.08f, Mathf.Sin(a) * d * 1.08f), V(R(0.3f, 0.8f), R(0.2f, 0.5f), R(0.3f, 0.7f)), R(0, 90), C(litter[_r.Next(litter.Length)]));
        }
        // haul road spiralling up
        var road = C(0xb9a67c, Dirt);
        Vector3 Hp(float a, float rr, float y) => at + V(Mathf.Cos(a) * rr * 1.14f, y, Mathf.Sin(a) * rr * 1.08f);
        _k.Beam(Hp(0.9f, 11.6f, 0.1f), Hp(0.45f, 9.2f, 2.55f), 3.0f, 0.25f, road);
        _k.Beam(Hp(0.1f, 9.0f, 2.5f), Hp(-0.4f, 6.6f, 4.85f), 2.8f, 0.25f, road);
        _k.Beam(Hp(-0.8f, 6.4f, 4.8f), Hp(-1.3f, 3.4f, 6.85f), 2.6f, 0.25f, road);
        // bulldozer on the working face, vent pipes on the old lifts
        var dz = _k.Mark();
        Box(-1.3f, 0.5f, -0.8f, 1.1f, 1.5f, 0.8f, Yellow, bottom: true);
        Box(-0.9f, 1.5f, -0.65f, 0.3f, 2.4f, 0.65f, C(0x23262b, Gloss));
        Box(-0.95f, 2.4f, -0.7f, 0.35f, 2.5f, 0.7f, Yellow);
        Box(-1.5f, 0, -1.15f, 1.4f, 0.75f, -0.75f, Tyre);
        Box(-1.5f, 0, 0.75f, 1.4f, 0.75f, 1.15f, Tyre);
        Box(1.7f, 0.1f, -1.4f, 1.9f, 1.3f, 1.4f, C(0xb9bcc0, Metal));
        _k.Beam(V(1.1f, 0.8f, 0.9f), V(1.7f, 0.5f, 0.9f), 0.15f, 0.15f, DarkSteel);
        _k.Beam(V(1.1f, 0.8f, -0.9f), V(1.7f, 0.5f, -0.9f), 0.15f, 0.15f, DarkSteel);
        _k.Place(dz, at + V(-0.5f, 7.05f, 0.5f), 35);
        foreach (var a in new[] { 1.9f, 3.0f, 4.1f, 5.2f })
        {
            var q = Hp(a, 9.0f, 2.4f);
            _k.Tube(q, q + Up * 1.8f, 0.12f, 5, White);
            _k.Tube(q + Up * 1.8f, q + Up * 1.95f, 0.22f, 5, White);
        }
        GarbageTruck(at.X + 9.8f, at.Z + 5.6f, 150, 0xe58a2c);

        // --- leachate pond and the gas flare
        Parapet(11, -22.4f, 22.2f, -15.4f, 0, 0.7f, 0.5f, C(0x6f6a5c, Dirt));
        Rect(11.5f, -21.9f, 21.7f, -15.9f, 0.42f, C(0x34503f, Water));
        Rail(V(11, 0.7f, -15.4f), V(22.2f, 0.7f, -15.4f), Yellow, 0.9f);
        _k.Tube(V(20.5f, 0, -13.2f), V(20.5f, 8.6f, -13.2f), 0.24f, 6, C(0xb9bcc0, Metal));
        _k.Lathe(V(20.5f, 8.6f, -13.2f), new[] { (0.24f, 0f), (0.55f, 0.35f), (0.55f, 1.1f) }, 8, DarkSteel);
        _k.Lathe(V(20.5f, 9.3f, -13.2f), new[] { (0.38f, 0f), (0.46f, 0.5f), (0.22f, 1.3f), (0f, 1.9f) }, 7, C(0xff9a2a, Lamp));
        _g.Fan(V(20.5f, 0.14f, -13.2f), 6f, 12, new Color(0.6f, 0.36f, 0.14f), Colors.Black);
        Box(18.2f, 0, -14.2f, 19.6f, 1.6f, -12.4f, C(0x4f7f6a, Metal));
        Pipe(new[] { V(13f, 0.5f, -13.6f), V(18.2f, 0.5f, -13.6f) }, 0.18f, C(0xf0c23a, Gloss), false);

        // --- recycling hall: green roof on yellow columns, bays open to the yard, sorted heaps inside
        var roofc = C(0x3f8f5a, Roof);
        var sheet = C(0xaab2b8, Metal);
        Box(7.5f, 0, -11.4f, 22.2f, 6.2f, -11f, sheet);
        Box(21.8f, 0, -11.4f, 22.2f, 6.2f, 3.6f, sheet);
        Box(7.5f, 0, -11.4f, 7.9f, 6.2f, 3.6f, sheet);
        Rect(7.9f, -11f, 21.8f, 3.6f, 0.08f, C(0x9a968c, Concrete));
        _k.Gable(6.9f, -12f, 22.8f, 4.6f, 6.2f, 2.2f, roofc, alongZ: false, ends: sheet);
        for (var i = 0; i < 5; i++) { Pane4(V(8.6f + i * 2.9f, 6.9f, -9.5f), Vector3.Right, V(0, 0.97f, -0.26f), 1.6f, 0, White); _k.QuadAuto(V(8.6f + i * 2.9f, 6.55f, -10.6f), V(10.2f + i * 2.9f, 6.55f, -10.6f), V(10.2f + i * 2.9f, 7.75f, -6.2f), V(8.6f + i * 2.9f, 7.75f, -6.2f), Up, C(0xcfe6ee, Gloss)); }
        Box(7.5f, 8.3f, -4.2f, 22.2f, 8.75f, -3.2f, C(0x2f7048, Metal));
        uint[] heaps = { 0x3f7fc4, 0xb98a52, 0x8f979c, 0x4fa36a };
        for (var i = 0; i < 4; i++)
        {
            var x0 = 7.9f + i * 3.475f;
            Box(x0 - 0.2f, 0, 3.2f, x0 + 0.2f, 6.2f, 3.6f, Yellow);
            if (i > 0) Box(x0 - 0.12f, 0, -11f, x0 + 0.12f, 3.2f, 1.5f, C(0x8d8a80, Concrete));
            _k.Lathe(V(x0 + 1.74f, 0, -7.4f), new[] { (1.7f, 0f), (1.45f, 1.2f), (0.7f, 2.4f), (0f, 2.7f) }, 8, C(heaps[i], Dirt), sz: 1.7f, phase: i);
            for (var j = 0; j < 3; j++) _k.OBox(V(x0 + 0.9f + j * 0.85f, 0.08f, -1.2f + (j % 2) * 0.9f), V(0.8f, 0.8f, 1.1f), 0, C(heaps[i]));
            _k.OBox(V(x0 + 1.3f, 0.88f, -0.8f), V(0.8f, 0.8f, 1.1f), 0, Mul(C(heaps[i]), 0.85f));
        }
        Box(21.6f, 0, 3.2f, 22f, 6.2f, 3.6f, Yellow);
        Box(7.5f, 5.4f, 3.3f, 22.2f, 6.2f, 3.6f, C(0x2f7048, Metal));
        for (var i = 0; i < 4; i++) Box(9.2f + i * 3.475f, 5.5f, 3.6f, 10.1f + i * 3.475f, 5.9f, 3.68f, LampCool);
        _g.Fan(V(14.8f, 0.14f, 6f), 9f, 14, new Color(0.45f, 0.5f, 0.55f), Colors.Black, 1.3f, 0.6f);
        // forklift
        var fk = _k.Mark();
        Box(-0.9f, 0.3f, -0.55f, 0.7f, 1.1f, 0.55f, C(0xe58a2c, Gloss), bottom: true);
        Parapet(-0.6f, -0.5f, 0.5f, 0.5f, 1.1f, 1.0f, 0.08f, DarkSteel);
        Box(0.7f, 0, -0.45f, 0.82f, 2.2f, 0.45f, DarkSteel);
        Box(0.82f, 0.25f, -0.4f, 1.7f, 0.33f, -0.2f, Steel);
        Box(0.82f, 0.25f, 0.2f, 1.7f, 0.33f, 0.4f, Steel);
        _k.OBox(V(1.3f, 0.33f, 0), V(0.8f, 0.8f, 0.9f), 0, C(0x3f7fc4));
        _k.Place(fk, V(12.5f, 0, 6.6f), 100);

        // --- truck park, skip rows, weighbridge and gate hut
        GarbageTruck(10.5f, 10.6f, 90, 0x3f8f5a);
        GarbageTruck(14.4f, 10.4f, 90, 0x3f8f5a);
        GarbageTruck(18.3f, 10.8f, 90, 0x2f7fb8);
        for (var i = 0; i < 4; i++) Box(8.5f + i * 3.9f, 0.04f, 7f, 8.62f + i * 3.9f, 0.085f, 13.2f, Line);
        uint[] skips = { 0x2f6fb8, 0x3f8f5a, 0xe0b030, 0xc8452f, 0x2f6fb8, 0x8a8f96, 0x3f8f5a, 0xe0b030 };
        for (var i = 0; i < 8; i++) Skip(-19.6f + (i % 4) * 5.7f, i < 4 ? 14.6f : 19.6f, 0, skips[i], i % 3 != 1);
        Box(0.4f, 0.04f, 13.6f, 5.6f, 0.3f, 20.6f, C(0x767d84, Metal));
        Box(0.4f, 0.04f, 13.6f, 0.7f, 0.36f, 20.6f, Yellow);
        Box(5.3f, 0.04f, 13.6f, 5.6f, 0.36f, 20.6f, Yellow);
        Box(6.6f, 0, 15.4f, 9.6f, 3, 18.4f, C(0xf0ede2));
        Box(6.3f, 3, 15.1f, 9.9f, 3.25f, 18.7f, roofc);
        Wins(6.6f, 15.4f, 9.6f, 18.4f, 1.1f, 1.1f, 1.2f, 1.6f, 1 | 8 | 2, White, 1f, false);
        Box(6.1f, 0, 21.9f, 6.4f, 1.2f, 22.2f, Yellow);
        for (var i = 0; i < 6; i++) Box(0.1f + i * 1.0f, 1.0f, 21.98f, 1.1f + i * 1.0f, 1.16f, 22.12f, i % 2 == 0 ? C(0xd23a2a, Gloss) : Line);

        // --- screening fence with green boards, lights, a row of poplars along the back
        var board = C(0x4f8058, Metal);
        const float hh = 23.3f;
        void Screen(float ax, float az, float bx, float bz)
        {
            Fence(ax, az, bx, bz, C(0x3a4a40, Metal), 2.6f);
            _k.Beam(V(ax, 1.5f, az), V(bx, 1.5f, bz), 0.06f, 1.9f, board);
        }
        Screen(-hh, -hh, hh, -hh);
        Screen(-hh, -hh, -hh, hh);
        Screen(hh, -hh, hh, hh);
        Screen(-hh, hh, -0.6f, hh);
        Screen(6.6f, hh, hh, hh);
        Floodlight(-1.6f, 12.2f, 60, 11);
        Floodlight(22.4f, 14.2f, 180, 11);
        Floodlight(-22.4f, 8f, -35, 11);
        foreach (var x in new[] { -21.5f, -17f, 2.5f, 6f, 9f }) Tree(x, -22f, R(0.7f, 0.85f), 2);
        Tree(-21.6f, 10.4f, 0.8f, 0);
        Tree(-10.5f, 10.6f, 0.7f, 4);
    }

    // ---------------------------------------------------------------- 5. metro entrance (24 m)

    private static void Bike(float x, float z, float yaw, uint paint)
    {
        var m = _k.Mark();
        var c = C(paint, Gloss);
        foreach (var wx in new[] { -0.5f, 0.5f })
        {
            _k.Lathe(V(wx, 0.33f, 0), new[] { (0.33f, -0.03f), (0.33f, 0.03f) }, 10, Tyre);
        }
        _k.Place(m, Vector3.Zero, 0);
        // wheels were built lying flat: stand them up
        _k.Transform(m, new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2), Vector3.Zero));
        for (var i = m; i < _k.V.Count; i++) _k.V[i] = new Vector3(_k.V[i].X, _k.V[i].Y + 0.33f, _k.V[i].Z - 0.33f);
        _k.Beam(V(-0.5f, 0.33f, 0), V(0.05f, 0.75f, 0), 0.06f, 0.06f, c);
        _k.Beam(V(0.05f, 0.75f, 0), V(0.5f, 0.33f, 0), 0.06f, 0.06f, c);
        _k.Beam(V(-0.25f, 0.55f, 0), V(-0.3f, 0.95f, 0), 0.06f, 0.06f, c);
        _k.Beam(V(0.4f, 0.4f, 0), V(0.3f, 1.05f, 0), 0.06f, 0.06f, c);
        Box(-0.45f, 0.93f, -0.08f, -0.15f, 1.0f, 0.08f, Tyre);
        Box(0.26f, 1.03f, -0.25f, 0.34f, 1.08f, 0.25f, Tyre);
        _k.Place(m, V(x, 0, z), yaw);
    }

    private static void BikeRack(float x, float z, int n, bool alongX = true)
    {
        uint[] paints = { 0xd94a3a, 0x2f6fb8, 0x3a9a7a, 0xe9b93a, 0x23262b };
        for (var i = 0; i < n; i++)
        {
            float px = alongX ? x + i * 0.75f : x, pz = alongX ? z : z + i * 0.75f;
            var a = V(px, 0, pz);
            var d = alongX ? V(0, 0, 0.45f) : V(0.45f, 0, 0);
            _k.Beam(a - d, a - d + Up * 0.8f, 0.06f, 0.06f, Steel);
            _k.Beam(a + d, a + d + Up * 0.8f, 0.06f, 0.06f, Steel);
            _k.Beam(a - d + Up * 0.8f, a + d + Up * 0.8f, 0.06f, 0.06f, Steel);
            if (R(0, 1) < 0.75f) Bike(px + (alongX ? 0.2f : 0), pz + (alongX ? 0 : 0.2f), alongX ? 90 + R(-8, 8) : R(-8, 8), paints[_r.Next(paints.Length)]);
        }
    }

    private static void Planter(float x, float z, float w = 1.4f, int tree = 4)
    {
        Box(x - w / 2, 0, z - w / 2, x + w / 2, 0.6f, z + w / 2, C(0x8d8a80, Concrete));
        Rect(x - w / 2 + 0.12f, z - w / 2 + 0.12f, x + w / 2 - 0.12f, z + w / 2 - 0.12f, 0.62f, Soil);
        var m = _k.Mark();
        Tree(0, 0, tree == 4 ? 0.8f : 0.6f, tree);
        _k.Place(m, V(x, 0.55f, z));
    }

    /// <summary>A tunnel mouth with two tracks running out of it, off the map (+Z).</summary>
    private static void MetroPortal()
    {
        var line = C(0x1f6fd0, Gloss);
        var wall = C(0xb7b2a6, Concrete);
        Rect(-11.6f, -11.6f, 11.6f, 12f, 0.04f, C(0x8f9a7c, Concrete));
        // the headwall and its mouth
        Box(-7.2f, 0, -11f, 7.2f, 6.4f, -5.4f, wall);
        Box(-7.6f, 6.4f, -11.4f, 7.6f, 6.9f, -5f, C(0x8f8a7f, Concrete));
        Pane4(V(-5f, 0.1f, -5.36f), Vector3.Right, Vector3.Back, 10f, 5f, C(0x0d0e10));
        Box(-5.5f, 0, -5.4f, -5f, 5.6f, -4.9f, line);
        Box(5f, 0, -5.4f, 5.5f, 5.6f, -4.9f, line);
        Box(-5.5f, 5.1f, -5.4f, 5.5f, 5.6f, -4.9f, line);
        Box(-2.6f, 6.9f, -8f, 2.6f, 9.1f, -7.4f, C(0x1f6fd0, Sign));
        // the cutting falls away towards the edge
        for (var i = 0; i < 4; i++)
            foreach (var x in new[] { -6.6f, 5.8f })
                Box(x, 0, -5.4f + i * 3.4f, x + 0.8f, 4.6f - i * 1.15f, -2f + i * 3.4f, wall);
        MetroTracks(_k, -5.3f, 12f);
        StreetLamp(-9f, -2f, 0, 5.5f, true);
        StreetLamp(9f, 4f, 180, 5.5f, true);
        Planter(-9.4f, -8.8f);
        Planter(9.4f, -8.8f);
    }

    /// <summary>Two surface tracks along Z, as far as the ballast, sleepers and rails.</summary>
    private static void MetroTracks(MeshKit k, float from, float to)
    {
        k.FlatRect(-4.9f, from, 4.9f, to, 0.1f, C(0x77716a, Concrete));
        foreach (var x in new[] { -2.4f, 2.4f })
        {
            for (var z = from + 0.4f; z < to - 0.3f; z += 1.2f) k.FlatRect(x - 1.3f, z, x + 1.3f, z + 0.35f, 0.13f, C(0x4d463f));
            foreach (var r in new[] { -0.75f, 0.75f }) k.Box(new Vector3(x + r - 0.06f, 0.13f, from), new Vector3(x + r + 0.06f, 0.28f, to), C(0xb9bcc0, Metal));
        }
    }

    private static void MetroStation()
    {
        var line = C(0x1f6fd0, Gloss);
        var lineSign = C(0x1f6fd0, Sign);
        Lot(11.6f, C(0xcfc5b2, Concrete), Conc);
        for (var i = 0; i < 6; i++) Rect(-11.3f, -10.2f + i * 4.1f, 11.3f, -9.9f + i * 4.1f, 0.06f, C(0xa39a8a, Concrete));
        for (var i = 0; i < 6; i++) Rect(-10.2f + i * 4.1f, -11.3f, -9.9f + i * 4.1f, 11.3f, 0.06f, C(0xa39a8a, Concrete));
        Rect(-3.2f, 5.6f, -2.2f, 11.3f, 0.07f, C(0xf0c030));
        Rect(-9.5f, 10.5f, 9.5f, 10.9f, 0.07f, C(0xf0c030));

        // --- podium a few steps above the street (keeps rain out of the stairs), with the stair well cut into it
        var stone = C(0xb7b2a6, Concrete);
        const float ph = 0.66f;
        Box(-8.6f, 0, -9.6f, -6.2f, ph, 4.4f, stone);
        Box(0.2f, 0, -9.6f, 6.4f, ph, 4.4f, stone);
        Box(-6.2f, 0, -9.6f, 0.2f, ph, -7.4f, stone);
        Steps(-8.6f, 6.4f, 4.4f, ph, 3, 0.4f, C(0xa39e92, Concrete));
        _k.Beam(V(6.4f, ph - 0.05f, 1.2f), V(10.4f, 0.02f, 1.2f), 1.6f, 0.12f, stone);
        Rail(V(6.4f, ph, 0.45f), V(10.4f, 0.05f, 0.45f), Steel, 0.9f);
        // the well: steps and two escalators sinking into the dark
        Rect(-6.2f, -7.4f, 0.2f, 4.4f, 0.05f, C(0x0d0e10));
        for (var i = 0; i < 5; i++)
        {
            var y = ph - 0.11f * (i + 1);
            var shade = 0.75f - i * 0.13f;
            Box(-6.2f, 0, 3.9f - i * 0.45f, -3.2f, y, 4.4f - i * 0.45f, Mul(C(0x9a958a, Concrete), shade));
        }
        foreach (var ex in new[] { -2.5f, -1.0f })
        {
            _k.Beam(V(ex, ph, 4.2f), V(ex, 0.08f, 0.4f), 0.9f, 0.06f, C(0x2a2d31, Metal));
            for (var i = 0; i < 7; i++) _k.Beam(V(ex - 0.42f, ph - 0.085f * i + 0.04f, 4.2f - i * 0.55f), V(ex + 0.42f, ph - 0.085f * i + 0.04f, 4.2f - i * 0.55f), 0.07f, 0.03f, Yellow);
            Box(ex - 0.6f, 0, 0.6f, ex - 0.5f, ph + 0.95f, 4.4f, C(0x8fc4d6, Curtain));
            Box(ex + 0.5f, 0, 0.6f, ex + 0.6f, ph + 0.95f, 4.4f, C(0x8fc4d6, Curtain));
            Box(ex - 0.64f, ph + 0.95f, 0.6f, ex - 0.46f, ph + 1.03f, 4.5f, Tyre);
            Box(ex + 0.46f, ph + 0.95f, 0.6f, ex + 0.64f, ph + 1.03f, 4.5f, Tyre);
        }
        _k.Beam(V(-4.7f, ph + 0.9f, 4.3f), V(-4.7f, 0.9f, 1.6f), 0.07f, 0.07f, Steel);
        // glass balustrade round the well
        var glass = C(0x8fc4d6, Curtain);
        Box(-6.3f, ph, -7.5f, -6.2f, ph + 1.1f, 4.4f, glass);
        Box(0.2f, ph, -7.5f, 0.3f, ph + 1.1f, 4.4f, glass);
        Box(-6.3f, ph, -7.5f, 0.3f, ph + 1.1f, -7.4f, glass);

        // --- canopy: blue portal frames carrying a glazed vault
        const float ch = 4.5f;
        for (var i = 0; i < 4; i++)
        {
            var z = -8.2f + i * 4.1f;
            _k.Tube(V(-7.2f, ph, z), V(-7.2f, ch, z), 0.16f, 8, line);
            _k.Tube(V(1.2f, ph, z), V(1.2f, ch, z), 0.16f, 8, line);
            for (var j = 0; j < 8; j++)
            {
                float t0 = j / 8f, t1 = (j + 1) / 8f;
                Vector3 A(float t) => V(-3f - Mathf.Cos(Mathf.Pi * t) * 4.2f, ch + Mathf.Sin(Mathf.Pi * t) * 1.5f, z);
                _k.Beam(A(t0), A(t1), 0.22f, 0.22f, line);
            }
        }
        _k.Vault(-7.1f, -8.6f, 1.1f, 4.5f, ch + 0.1f, 1.45f, 10, C(0x9fd4e6, Curtain), alongZ: true, ends: C(0x9fd4e6, Curtain));
        _k.Beam(V(-7.2f, ch, -8.6f), V(-7.2f, ch, 4.5f), 0.26f, 0.3f, line);
        _k.Beam(V(1.2f, ch, -8.6f), V(1.2f, ch, 4.5f), 0.26f, 0.3f, line);
        Box(-7.1f, ph + 1.1f, -8.3f, 1.1f, ch, -8.2f, C(0x9fd4e6, Curtain));
        for (var i = 0; i < 3; i++) Box(-5.6f + i * 2.4f, ch - 0.3f, 3.6f, -4.4f + i * 2.4f, ch - 0.15f, 3.9f, LampCool, bottom: true);
        _g.Fan(V(-3f, 0.14f, 6.5f), 6.5f, 14, new Color(0.45f, 0.52f, 0.6f), Colors.Black, 1.3f, 0.8f);

        // --- lift tower with a glowing cap, ticket kiosk, machines
        Box(2.3f, ph, -8.4f, 5.3f, 6.6f, -5.4f, C(0x8fc4d6, Curtain));
        foreach (var (cx, cz) in new[] { (2.3f, -8.4f), (5.3f, -8.4f), (2.3f, -5.4f), (5.3f, -5.4f) }) Box(cx - 0.12f, ph, cz - 0.12f, cx + 0.12f, 6.6f, cz + 0.12f, line);
        Box(2.1f, 6.6f, -8.6f, 5.5f, 7.3f, -5.2f, lineSign);
        Box(2.0f, 7.3f, -8.7f, 5.6f, 7.45f, -5.1f, White);
        Pane4(V(3.1f, ph, -5.38f), Vector3.Right, Vector3.Back, 1.4f, 2.2f, C(0xb9bcc0, Metal));
        Box(2.2f, ph, -3.6f, 5.6f, ph + 2.7f, -0.6f, C(0xf0ede2));
        Box(1.9f, ph + 2.7f, -3.9f, 5.9f, ph + 2.95f, 0.5f, line);
        Pane4(V(2.6f, ph + 1.0f, -0.54f), Vector3.Right, Vector3.Back, 2.6f, 1.2f, new Color(1, 0.2f, 0, Alpha(Glass)));
        Box(2.4f, ph + 0.9f, -0.6f, 5.4f, ph + 1.0f, -0.3f, Steel);
        Box(2.5f, ph, 1.0f, 3.3f, ph + 1.9f, 1.7f, C(0xd94a3a, Gloss));
        Pane4(V(2.6f, ph + 0.9f, 1.72f), Vector3.Right, Vector3.Back, 0.6f, 0.8f, C(0xfff0c8, Sign));
        Box(3.5f, ph, 1.0f, 4.3f, ph + 1.9f, 1.7f, C(0x2a9d8f, Gloss));
        Pane4(V(3.6f, ph + 0.9f, 1.72f), Vector3.Right, Vector3.Back, 0.6f, 0.8f, C(0xdff6ff, Sign));

        // --- sign pylon: an abstract mark (two chevrons pointing down) on the line colour
        Box(7.9f, 0, 7.0f, 8.5f, 5.2f, 8.6f, C(0x2a2d31, Metal));
        Box(7.75f, 5.2f, 6.7f, 8.65f, 7.9f, 8.9f, lineSign);
        foreach (var sx in new[] { 7.74f, 8.66f })
            foreach (var cy in new[] { 6.9f, 6.1f })
            {
                _k.Beam(V(sx, cy + 0.6f, 7.15f), V(sx, cy, 7.8f), 0.04f, 0.26f, C(0xffffff, Sign));
                _k.Beam(V(sx, cy + 0.6f, 8.45f), V(sx, cy, 7.8f), 0.04f, 0.26f, C(0xffffff, Sign));
            }
        Box(7.6f, 0, 6.8f, 8.8f, 0.3f, 8.8f, stone);

        // --- vent kiosk, map board, street furniture
        Box(-10.6f, 0, -10.4f, -8.9f, 2.6f, -7.4f, C(0x8f979c, Metal));
        for (var i = 0; i < 5; i++) Box(-8.9f, 0.6f + i * 0.36f, -10.2f, -8.82f, 0.78f + i * 0.36f, -7.6f, DarkSteel);
        Box(-10.75f, 2.6f, -10.55f, -8.75f, 2.8f, -7.25f, line);
        Box(8.0f, 0, -3.5f, 8.2f, 2.3f, -1.5f, Steel);
        Pane4(V(8.21f, 0.8f, -3.4f), Vector3.Back, Vector3.Right, 1.8f, 1.3f, C(0xeaf6ff, Sign));
        Pane4(V(7.99f, 0.8f, -3.4f), Vector3.Back, Vector3.Left, 1.8f, 1.3f, C(0xeaf6ff, Sign));
        Bench(-9.8f, -3f, -90);
        Bench(-9.8f, 1.5f, -90);
        Bench(9.6f, -8.5f, 90);
        BikeRack(-10.4f, 7.6f, 7);
        Planter(6.2f, 6.2f);
        Planter(-10f, -5.6f, 1.4f);
        Planter(9.8f, 3.6f, 1.6f, 0);
        Planter(9.8f, -5.8f, 1.6f, 0);
        for (var i = 0; i < 8; i++)
            if (i != 3) _k.Tube(V(-10f + i * 2.5f, 0, 11.1f), V(-10f + i * 2.5f, 0.9f, 11.1f), 0.13f, 6, i % 2 == 0 ? line : Steel);
        StreetLamp(-7.5f, 8.8f, 0, 5.5f, true);
        StreetLamp(5.5f, 9.6f, 180, 5.5f, true);
        Box(0.9f, 0, 6.2f, 1.5f, 1.0f, 6.8f, C(0x3a9a7a, Gloss));
        Box(1.7f, 0, 6.2f, 2.3f, 1.0f, 6.8f, C(0x2f6fb8, Gloss));
    }

    // ---------------------------------------------------------------- play and sport equipment

    private static void SlideTower(float x, float z, float yaw)
    {
        var m = _k.Mark();
        var post = C(0x2f6fb8, Gloss);
        foreach (var (px, pz) in new[] { (-0.8f, -0.8f), (0.8f, -0.8f), (-0.8f, 0.8f), (0.8f, 0.8f) }) _k.Tube(V(px, 0, pz), V(px, 3.3f, pz), 0.09f, 5, post);
        Box(-0.9f, 1.7f, -0.9f, 0.9f, 1.85f, 0.9f, C(0xe9b93a, Gloss), bottom: true);
        _k.HipRoof(-1.2f, -1.2f, 1.2f, 1.2f, 3.3f, 1.0f, C(0xd94a3a, Gloss));
        _k.Beam(V(0.9f, 1.8f, 0), V(4.0f, 0.25f, 0), 0.9f, 0.1f, C(0xf0c23a, Gloss));
        _k.Beam(V(0.9f, 2.0f, 0.5f), V(4.0f, 0.45f, 0.5f), 0.08f, 0.35f, C(0xd94a3a, Gloss));
        _k.Beam(V(0.9f, 2.0f, -0.5f), V(4.0f, 0.45f, -0.5f), 0.08f, 0.35f, C(0xd94a3a, Gloss));
        _k.Beam(V(-0.9f, 1.75f, 0), V(-1.9f, 0, 0), 0.8f, 0.08f, C(0x3a9a7a, Gloss));
        Rail(V(-0.9f, 1.85f, -0.9f), V(0.9f, 1.85f, -0.9f), post, 0.8f);
        Rail(V(-0.9f, 1.85f, 0.9f), V(0.9f, 1.85f, 0.9f), post, 0.8f);
        _k.Place(m, V(x, 0, z), yaw);
    }

    private static void SwingSet(float x, float z, float yaw)
    {
        var m = _k.Mark();
        var frame = C(0xd94a3a, Gloss);
        foreach (var sx in new[] { -2.2f, 2.2f })
        {
            _k.Tube(V(sx, 0, -1.1f), V(sx, 2.6f, 0), 0.08f, 5, frame);
            _k.Tube(V(sx, 0, 1.1f), V(sx, 2.6f, 0), 0.08f, 5, frame);
        }
        _k.Tube(V(-2.3f, 2.6f, 0), V(2.3f, 2.6f, 0), 0.09f, 6, frame);
        var seats = new[] { (-1.2f, 0.35f, 0x2f6fb8u), (0f, -0.3f, 0xf0c23au), (1.2f, 0.1f, 0x3a9a7au) };
        foreach (var (sx, sw, paint) in seats)
        {
            _k.Beam(V(sx - 0.25f, 2.6f, 0), V(sx - 0.25f, 0.6f, sw), 0.03f, 0.03f, Steel);
            _k.Beam(V(sx + 0.25f, 2.6f, 0), V(sx + 0.25f, 0.6f, sw), 0.03f, 0.03f, Steel);
            Box(sx - 0.32f, 0.55f, sw - 0.14f, sx + 0.32f, 0.62f, sw + 0.14f, C(paint, Gloss), bottom: true);
        }
        _k.Place(m, V(x, 0, z), yaw);
    }

    private static void ClimbDome(float x, float z, float r = 1.7f)
    {
        var c = C(0x3a9a7a, Gloss);
        for (var i = 0; i < 6; i++)
        {
            var a = Mathf.Pi * i / 6;
            Vector3 P(float t) => V(x + Mathf.Cos(a) * Mathf.Cos(t) * r, Mathf.Sin(t) * r, z + Mathf.Sin(a) * Mathf.Cos(t) * r);
            for (var j = 0; j < 6; j++) _k.Tube(P(Mathf.Pi * j / 6), P(Mathf.Pi * (j + 1) / 6), 0.05f, 4, c, caps: false);
        }
        foreach (var t in new[] { 0.5f, 1.0f })
            for (var i = 0; i < 12; i++)
            {
                Vector3 Q(int k) => V(x + Mathf.Cos(Mathf.Tau * k / 12) * Mathf.Cos(t) * r, Mathf.Sin(t) * r, z + Mathf.Sin(Mathf.Tau * k / 12) * Mathf.Cos(t) * r);
                _k.Tube(Q(i), Q(i + 1), 0.045f, 4, C(0xf0c23a, Gloss), caps: false);
            }
    }

    private static void SeeSaw(float x, float z, float yaw)
    {
        var m = _k.Mark();
        Box(-0.15f, 0, -0.25f, 0.15f, 0.55f, 0.25f, C(0x2f6fb8, Gloss));
        _k.Beam(V(-1.7f, 0.35f, 0), V(1.7f, 0.85f, 0), 0.28f, 0.08f, C(0xf0c23a, Gloss));
        Box(-1.7f, 0.38f, -0.2f, -1.3f, 0.46f, 0.2f, C(0xd94a3a, Gloss));
        Box(1.3f, 0.86f, -0.2f, 1.7f, 0.94f, 0.2f, C(0xd94a3a, Gloss));
        _k.Place(m, V(x, 0, z), yaw);
    }

    private static void Carousel(float x, float z)
    {
        _k.Lathe(V(x, 0, z), new[] { (1.3f, 0.2f), (1.3f, 0.32f) }, 12, C(0xd94a3a, Gloss), capTop: true);
        _k.Tube(V(x, 0, z), V(x, 1.1f, z), 0.08f, 5, Steel);
        for (var i = 0; i < 4; i++)
        {
            var a = Mathf.Tau * i / 4;
            var p = V(x + Mathf.Cos(a) * 1.1f, 0.32f, z + Mathf.Sin(a) * 1.1f);
            _k.Tube(p, p + Up * 0.75f, 0.04f, 4, C(0xf0c23a, Gloss));
            _k.Tube(p + Up * 0.75f, V(x, 1.05f, z), 0.04f, 4, C(0xf0c23a, Gloss));
        }
    }

    /// <summary>Basketball hoop on a post; the board faces +X before the turn.</summary>
    private static void Hoop(float x, float z, float yaw)
    {
        var m = _k.Mark();
        _k.Tube(V(0, 0, 0), V(0, 3.2f, 0), 0.1f, 6, Steel);
        _k.Beam(V(0, 3.2f, 0), V(0.9f, 3.4f, 0), 0.1f, 0.1f, Steel);
        Box(0.9f, 2.9f, -0.9f, 0.98f, 4.0f, 0.9f, C(0xf4f4f0, Gloss), bottom: true);
        Box(0.985f, 3.05f, -0.3f, 0.99f, 3.5f, 0.3f, C(0xd94a3a, Gloss));
        _k.Lathe(V(1.3f, 3.05f, 0), new[] { (0.28f, 0f), (0.2f, -0.4f) }, 8, C(0xf2f2ee, Gloss));
        _k.Lathe(V(1.3f, 3.05f, 0), new[] { (0.3f, 0f), (0.3f, 0.06f) }, 8, C(0xe9762b, Gloss));
        _k.Place(m, V(x, 0, z), yaw);
    }

    /// <summary>Painted ball court, long side along Z: surround, playing area, lines, two hoops.</summary>
    private static void BallCourt(float x0, float z0, float x1, float z1, uint surround, uint paint)
    {
        Rect(x0, z0, x1, z1, 0.08f, C(surround, Asphalt));
        float a0 = x0 + 0.9f, a1 = x1 - 0.9f, b0 = z0 + 0.9f, b1 = z1 - 0.9f, xm = (x0 + x1) / 2, zm = (z0 + z1) / 2;
        Rect(a0, b0, a1, b1, 0.1f, C(paint, Asphalt));
        const float y = 0.12f, t = 0.12f;
        Rect(a0, b0, a1, b0 + t, y, Line); Rect(a0, b1 - t, a1, b1, y, Line);
        Rect(a0, b0, a0 + t, b1, y, Line); Rect(a1 - t, b0, a1, b1, y, Line);
        Rect(a0, zm - t / 2, a1, zm + t / 2, y, Line);
        _k.Arc(V(xm, y, zm), 1.5f, 1.5f + t, 0, Mathf.Tau, 20, Line);
        foreach (var (zz, dir) in new[] { (b0, 1f), (b1, -1f) })
        {
            Rect(xm - 1.6f, zz, xm + 1.6f, zz + dir * 3.6f, y - 0.01f, C(surround, Asphalt));
            Rect(xm - 1.6f, zz + dir * 3.6f, xm + 1.6f, zz + dir * (3.6f + t), y, Line);
            Rect(xm - 1.6f, zz, xm - 1.6f + t, zz + dir * 3.6f, y, Line);
            Rect(xm + 1.6f - t, zz, xm + 1.6f, zz + dir * 3.6f, y, Line);
            _k.Arc(V(xm, y, zz + dir * 3.6f), 1.5f, 1.5f + t, dir > 0 ? 0 : Mathf.Pi, dir > 0 ? Mathf.Pi : Mathf.Tau, 10, Line);
            Hoop(xm, zz - dir * 0.6f, dir > 0 ? -90 : 90);
        }
    }

    private static void Flagpole(float x, float z, uint flag, float h = 9f)
    {
        Box(x - 0.4f, 0, z - 0.4f, x + 0.4f, 0.35f, z + 0.4f, Conc);
        _k.Tube(V(x, 0.35f, z), V(x, h, z), 0.08f, 6, C(0xd9dcd8, Metal), 0.05f);
        _k.Sphere(V(x, h + 0.1f, z), 0.14f, 6, 4, Yellow);
        Box(x + 0.06f, h - 1.5f, z - 0.03f, x + 2.2f, h - 0.15f, z + 0.03f, C(flag, Gloss), bottom: true);
        Box(x + 0.06f, h - 1.05f, z - 0.035f, x + 2.2f, h - 0.6f, z + 0.035f, C(0xf4f4f0, Gloss), bottom: true);
    }

    // ---------------------------------------------------------------- 6. elementary school (48 m)

    private static void ElementarySchool()
    {
        Lot(23.6f, Lawn, Conc);
        var pave = C(0xd8c9a8, Concrete);
        Rect(-11, -12, 10.6f, 6.2f, 0.06f, pave);
        Rect(-2.2f, 6.2f, 2.2f, 23.3f, 0.06f, pave);
        Rect(-9.5f, 16.6f, 19f, 23.3f, 0.07f, Asph);
        Rect(-9.5f, 16.3f, 19f, 16.6f, 0.2f, Conc);
        for (var i = 0; i < 6; i++) Rect(-8f + i * 4.6f, 19.9f, -5.6f + i * 4.6f, 20.1f, 0.09f, Yellow);

        // --- classroom wing: two storeys, red gable roof, a coloured panel under every window
        uint[] panels = { 0xe8553f, 0x2f7fd0, 0x4fae5a, 0xf0b92e };
        var wall = C(0xf6dc8c);
        var roof = C(0xa9432f, Roof);
        void Wing(float x0, float z0, float x1, float z1, Color w, bool alongZ, int sides)
        {
            Box(x0, 0, z0, x1, 7.4f, z1, w);
            Box(x0 - 0.12f, 0, z0 - 0.12f, x1 + 0.12f, 0.6f, z1 + 0.12f, C(0x9c6a4a, Brick));
            Box(x0 - 0.08f, 3.55f, z0 - 0.08f, x1 + 0.08f, 3.8f, z1 + 0.08f, White);
            _k.Gable(x0 - 0.7f, z0 - 0.7f, x1 + 0.7f, z1 + 0.7f, 7.4f, 2.6f, roof, alongZ, w);
            for (var f = 0; f < 2; f++)
            {
                Wins(x0, z0, x1, z1, 1.25f + f * 3.7f, 1.7f, 1.6f, 2.7f, sides, White, 0.5f);
                // panels under the windows repeat the same spacing
                void Row(Vector3 o, Vector3 dir, Vector3 n, float len)
                {
                    var count = Mathf.FloorToInt((len - 1.2f - 1.7f) / 2.7f) + 1;
                    var start = (len - (count - 1) * 2.7f - 1.7f) / 2;
                    for (var i = 0; i < count; i++) Pane4(o + dir * (start + i * 2.7f) + n * 0.06f - Up * 0.75f, dir, n, 1.7f, 0.5f, C(panels[(i + f) % 4]));
                }
                var y = 1.25f + f * 3.7f;
                if ((sides & 1) != 0) Row(V(x0, y, z1), Vector3.Right, Vector3.Back, x1 - x0);
                if ((sides & 2) != 0) Row(V(x0, y, z0), Vector3.Right, Vector3.Forward, x1 - x0);
                if ((sides & 4) != 0) Row(V(x1, y, z0), Vector3.Back, Vector3.Right, z1 - z0);
                if ((sides & 8) != 0) Row(V(x0, y, z0), Vector3.Back, Vector3.Left, z1 - z0);
            }
        }
        Wing(-21.5f, -21.5f, 9, -12.5f, wall, false, 15);
        Wing(-21.5f, -12.5f, -12.5f, 3.5f, C(0xa9d8ee), true, 1 | 4 | 8);
        _k.Gable(-22.2f, -17f, -11.8f, -13.1f, 7.4f, 2.6f, roof, true);
        Box(-22.4f, 9.9f, -17.15f, 9.9f, 10.12f, -16.85f, C(0x7a2f22, Roof));
        Box(-17.15f, 9.9f, -17f, -16.85f, 10.12f, 4.4f, C(0x7a2f22, Roof));
        for (var i = 0; i < 5; i++)
            _k.QuadAuto(V(-9f + i * 3.6f, 8.2f, -13.3f), V(-7.4f + i * 3.6f, 8.2f, -13.3f), V(-7.4f + i * 3.6f, 9.0f, -14.75f), V(-9f + i * 3.6f, 9.0f, -14.75f), V(0, 1, 1), C(0x9fd4e6, Gloss));
        // chimney, roof lights
        Box(4, 8, -19, 5.2f, 11.2f, -17.8f, C(0x9c6a4a, Brick));
        Box(3.85f, 11.2f, -19.15f, 5.35f, 11.45f, -17.65f, White);
        // --- entrance porch with four coloured columns, a gablet and a clock
        for (var i = 0; i < 4; i++) _k.Tube(V(-7.6f + i * 2.4f, 0, -9.6f), V(-7.6f + i * 2.4f, 3.6f, -9.6f), 0.24f, 8, C(panels[i], Gloss));
        Box(-8.4f, 3.6f, -12.5f, 0.4f, 3.95f, -9.1f, White);
        _k.Gable(-8.6f, -12.5f, 0.6f, -8.9f, 3.95f, 1.5f, roof, true, C(0xf6dc8c));
        _k.Tube(V(-4f, 4.55f, -8.92f), V(-4f, 4.55f, -8.8f), 0.55f, 14, White);
        _k.Beam(V(-4f, 4.55f, -8.78f), V(-4f, 4.95f, -8.78f), 0.07f, 0.05f, Tyre);
        _k.Beam(V(-4f, 4.55f, -8.78f), V(-3.72f, 4.55f, -8.78f), 0.07f, 0.05f, Tyre);
        Pane4(V(-5.3f, 0.1f, -12.42f), Vector3.Right, Vector3.Back, 2.6f, 2.6f, C(0x8fc4d6, Curtain));
        Steps(-8.2f, 0.2f, -9.4f, 0.3f, 2, 0.4f, Conc);

        // --- assembly hall with a teal barrel roof
        var hall = C(0xf2a65a);
        Box(11, 0, -21.5f, 22, 6.2f, -9.5f, hall);
        Box(10.88f, 0, -21.62f, 22.12f, 0.6f, -9.38f, C(0x9c6a4a, Brick));
        _k.Vault(10.6f, -22f, 22.4f, -9f, 6.2f, 2.6f, 10, C(0x2a9d8f, Roof), alongZ: true, ends: hall);
        Wins(11, -21.5f, 22, -9.5f, 2.2f, 1.2f, 2.6f, 2.4f, 1 | 4 | 8 | 2, White, 0.4f);
        Door(V(15.2f, 0.1f, -9.5f), Vector3.Right, Vector3.Back, 2.4f, 2.5f, C(0x2a9d8f));
        // covered way between the wings
        Box(9, 2.9f, -11.6f, 11.4f, 3.1f, -9.6f, C(0x2a9d8f));
        _k.Tube(V(10.2f, 0, -9.9f), V(10.2f, 2.9f, -9.9f), 0.12f, 6, C(0xf0b92e, Gloss));

        // --- playground on soft rubber, sand pit
        Rect(-10.6f, -8.2f, 2.6f, 5.4f, 0.08f, C(0xd9694a, Asphalt));
        _k.Disc(V(-7f, 0.1f, 2f), 2.6f, 16, C(0x4f9fd0, Asphalt));
        _k.Disc(V(-0.6f, 0.1f, -5.6f), 2.3f, 16, C(0xf0c23a, Asphalt));
        Parapet(-2.6f, 0.2f, 2.2f, 5f, 0, 0.3f, 0.2f, Wood);
        Rect(-2.4f, 0.4f, 2f, 4.8f, 0.2f, Sand);
        SlideTower(-7.6f, -5f, -20);
        SwingSet(-0.2f, 2.6f, 0);
        ClimbDome(-7f, 2f);
        SeeSaw(-3.4f, -1.4f, 30);
        Carousel(-0.6f, -5.6f);
        for (var i = 0; i < 5; i++) Rect(4.2f + (i % 2) * 0.9f, -6f + i * 0.9f, 5.1f + (i % 2) * 0.9f, -5.1f + i * 0.9f, 0.09f, C(panels[i % 4], Asphalt));
        Bench(4.5f, 3.2f, -90, 0x2f7fd0);
        Bench(-9.8f, -9.6f, 0, 0xe8553f);

        // --- sports court, flag, bus bay, garden
        BallCourt(10.4f, -6.6f, 22.2f, 14.6f, 0x3f8f5a, 0x3f7fc4);
        Flagpole(3.6f, 12.5f, 0x2a9d8f);
        Bus(4.5f, 18.3f, 0, 0xf2b61e);
        Car(-6.5f, 18.2f, 0);
        Rect(-21.5f, 6, -4, 15.2f, 0.06f, LawnLight);
        for (var i = 0; i < 3; i++)
        {
            Parapet(-20.5f + i * 5.2f, 7.2f, -16.6f + i * 5.2f, 9.4f, 0, 0.4f, 0.15f, Wood);
            Rect(-20.35f + i * 5.2f, 7.35f, -16.75f + i * 5.2f, 9.25f, 0.3f, Soil);
            for (var j = 0; j < 4; j++) _k.Lathe(V(-19.9f + i * 5.2f + j * 0.9f, 0.3f, 8.3f), new[] { (0.3f, 0f), (0.38f, 0.3f), (0f, 0.6f) }, 6, C(i == 1 ? 0xe8553fu : 0x4fae5au, Leaf));
        }
        FlowerBed(-3.6f, 14f, 1.0f, Blooms);
        FlowerBed(3.6f, 9f, 0.9f, Blooms);
        Perimeter(23.3f, C(0x2a9d8f, Gloss), -2.6f, 2.6f, C(0xf6dc8c), 1.5f);
        foreach (var (tx, tz, ty) in new[] { (-19.5f, 12.4f, 0), (-13.5f, 12.8f, 3), (-7.2f, 12.2f, 0), (-21.5f, 19.5f, 0), (-14f, 20.5f, 0), (21f, 19.5f, 0), (9.6f, -7.2f, 0), (21.6f, -8f, 4), (-10.6f, 3.6f, 4) })
            Tree(tx, tz, R(0.75f, 0.95f), ty);
        GlobeLamp(-2.8f, 9.5f);
        GlobeLamp(2.8f, 14.8f);
        GlobeLamp(5.6f, -8.2f);
        StreetLamp(-9f, 16f, 90);
        StreetLamp(15f, 16f, 90);
    }

    // ---------------------------------------------------------------- 7. high school (48 m)

    private static void SolarRow(float x0, float z0, float x1, float y, int rows)
    {
        for (var i = 0; i < rows; i++)
        {
            var z = z0 + i * 1.9f;
            _k.QuadAuto(V(x0, y + 0.25f, z + 1.3f), V(x1, y + 0.25f, z + 1.3f), V(x1, y + 0.95f, z), V(x0, y + 0.95f, z), V(0, 1, 1), C(0x1f3a6a, Gloss));
            _k.Quad(V(x0, y, z), V(x1, y, z), V(x1, y + 0.95f, z), V(x0, y + 0.95f, z), Vector3.Forward, Steel);
        }
    }

    private static void HighSchool()
    {
        Lot(23.6f, Lawn, Conc);
        var pave = C(0xcfc3ad, Concrete);
        Rect(-14.5f, -14, 5.6f, 3.4f, 0.06f, pave);
        Rect(13.6f, -8.6f, 23.3f, 23.3f, 0.07f, Asph);
        Rect(3, -8.6f, 13.6f, -6f, 0.06f, pave);

        // --- three-storey teaching wings round a courtyard
        var brick = C(0xb65a40, Brick);
        var roofc = C(0x7d8288, Concrete);
        var t = Block(-22.5f, -22.5f, 3, -14, 0, 3, 3.6f, brick, White, roofc, sides: 1 | 2 | 4 | 8, pitch: 2.55f);
        Block(-22.5f, -14, -14.5f, -0.5f, 0, 3, 3.6f, brick, White, roofc, sides: 1 | 4 | 8, pitch: 2.55f);
        Block(-4.5f, -14, 3, -0.5f, 0, 3, 3.6f, brick, White, roofc, sides: 1 | 4 | 8, pitch: 2.55f);
        // glazed stair hall with a clock, canopy over the doors
        Box(-12.2f, 0, -14, -6.8f, 12.6f, -11.6f, C(0x8fc4d6, Curtain));
        Box(-12.4f, 12.6f, -14.2f, -6.6f, 13f, -11.4f, White);
        foreach (var x in new[] { -12.2f, -6.8f }) Box(x - 0.15f, 0, -11.75f, x + 0.15f, 12.6f, -11.45f, White);
        Box(-12.8f, 3.3f, -11.6f, -6.2f, 3.6f, -9.4f, C(0xe9b93a));
        _k.Tube(V(-12.4f, 0, -9.7f), V(-12.4f, 3.3f, -9.7f), 0.12f, 6, White);
        _k.Tube(V(-6.6f, 0, -9.7f), V(-6.6f, 3.3f, -9.7f), 0.12f, 6, White);
        _k.Tube(V(-9.5f, 11.2f, -11.58f), V(-9.5f, 11.2f, -11.46f), 0.8f, 16, White);
        _k.Beam(V(-9.5f, 11.2f, -11.44f), V(-9.5f, 11.8f, -11.44f), 0.09f, 0.05f, Tyre);
        _k.Beam(V(-9.5f, 11.2f, -11.44f), V(-9.1f, 11.0f, -11.44f), 0.09f, 0.05f, Tyre);
        // roofs: plant, solar arrays
        AcUnit(-19f, -18.2f, t + 0.04f);
        AcUnit(-16f, -18.2f, t + 0.04f);
        AcUnit(-0.8f, -18.2f, t + 0.04f, 90);
        Box(-13f, t, -21f, -9.5f, t + 2.4f, -17.5f, C(0xd9d2c0));
        SolarRow(-21.4f, -12.6f, -15.6f, t, 6);
        SolarRow(-3.4f, -12.6f, 1.9f, t, 6);
        // courtyard: tree, benches, planters
        _k.Lathe(V(-9.5f, 0, -5f), new[] { (2.2f, 0f), (2.2f, 0.5f), (1.9f, 0.5f) }, 14, C(0x8d8a80, Concrete));
        _k.Disc(V(-9.5f, 0.45f, -5f), 1.9f, 14, Soil);
        var tm = _k.Mark();
        Tree(0, 0, 1.0f, 3);
        _k.Place(tm, V(-9.5f, 0.4f, -5f));
        Bench(-9.5f, -1.6f, 180);
        Bench(-12.6f, -5f, 90);
        Bench(-6.4f, -5f, -90);
        Planter(-13.6f, 0.4f);
        Planter(-5.4f, 0.4f);

        // --- gymnasium: steel hall with a barrel roof and high strip windows
        var gym = C(0xdde3e6, Metal);
        Box(6, 0, -22.5f, 22.5f, 7.5f, -9, gym);
        Box(5.9f, 0, -22.6f, 22.6f, 1.4f, -8.9f, C(0x2f6fb8, Metal));
        _k.Vault(5.5f, -23f, 23f, -8.5f, 7.5f, 3.4f, 12, C(0x2f7fb8, Roof), alongZ: false, ends: gym);
        foreach (var z in new[] { -22.56f, -8.94f })
            Pane4(V(7.2f, 4.6f, z), Vector3.Right, z < -10 ? Vector3.Forward : Vector3.Back, 14.1f, 1.8f, C(0x8fc4d6, Curtain));
        Door(V(12.6f, 0.1f, -9), Vector3.Right, Vector3.Back, 3.2f, 2.8f, C(0xe9b93a));
        for (var i = 0; i < 4; i++) RoofVent(8.5f + i * 3.8f, -15.75f, 10.75f, 0.5f);

        // --- running track and pitch
        var cz = 12.6f;
        var cx = -5.4f;
        const float half = 8.6f, ro = 8.3f, ri = 5.3f;
        var track = C(0xc9583c, Asphalt);
        Rect(cx - half, cz - ro, cx + half, cz + ro, 0.07f, track);
        _k.Arc(V(cx + half, 0.07f, cz), 0, ro, -Mathf.Pi / 2, Mathf.Pi / 2, 16, track);
        _k.Arc(V(cx - half, 0.07f, cz), 0, ro, Mathf.Pi / 2, Mathf.Pi * 1.5f, 16, track);
        Rect(cx - half, cz - ri, cx + half, cz + ri, 0.09f, C(0x58a043, Grass));
        _k.Arc(V(cx + half, 0.09f, cz), 0, ri, -Mathf.Pi / 2, Mathf.Pi / 2, 16, C(0x58a043, Grass));
        _k.Arc(V(cx - half, 0.09f, cz), 0, ri, Mathf.Pi / 2, Mathf.Pi * 1.5f, 16, C(0x58a043, Grass));
        for (var i = 0; i < 6; i += 2) Rect(cx - half + i * 2.87f, cz - ri + 0.5f, cx - half + (i + 1) * 2.87f, cz + ri - 0.5f, 0.1f, C(0x66b04c, Grass));
        foreach (var rr in new[] { ri, ri + 1.0f, ri + 2.0f, ro - 0.1f })
        {
            Rect(cx - half, cz - rr - 0.06f, cx + half, cz - rr + 0.06f, 0.11f, Line);
            Rect(cx - half, cz + rr - 0.06f, cx + half, cz + rr + 0.06f, 0.11f, Line);
            _k.Arc(V(cx + half, 0.11f, cz), rr - 0.06f, rr + 0.06f, -Mathf.Pi / 2, Mathf.Pi / 2, 16, Line);
            _k.Arc(V(cx - half, 0.11f, cz), rr - 0.06f, rr + 0.06f, Mathf.Pi / 2, Mathf.Pi * 1.5f, 16, Line);
        }
        Rect(cx - half + 0.5f, cz - ri + 0.5f, cx + half - 0.5f, cz - ri + 0.6f, 0.12f, Line);
        Rect(cx - half + 0.5f, cz + ri - 0.6f, cx + half - 0.5f, cz + ri - 0.5f, 0.12f, Line);
        Rect(cx - half + 0.5f, cz - ri + 0.5f, cx - half + 0.6f, cz + ri - 0.5f, 0.12f, Line);
        Rect(cx + half - 0.6f, cz - ri + 0.5f, cx + half - 0.5f, cz + ri - 0.5f, 0.12f, Line);
        Rect(cx - 0.05f, cz - ri + 0.5f, cx + 0.05f, cz + ri - 0.5f, 0.12f, Line);
        _k.Arc(V(cx, 0.12f, cz), 1.5f, 1.6f, 0, Mathf.Tau, 20, Line);
        foreach (var gx in new[] { cx - half + 0.5f, cx + half - 0.5f })
        {
            _k.Beam(V(gx, 0, cz - 1.4f), V(gx, 1.6f, cz - 1.4f), 0.1f, 0.1f, White);
            _k.Beam(V(gx, 0, cz + 1.4f), V(gx, 1.6f, cz + 1.4f), 0.1f, 0.1f, White);
            _k.Beam(V(gx, 1.6f, cz - 1.4f), V(gx, 1.6f, cz + 1.4f), 0.1f, 0.1f, White);
        }
        // bleachers stepping up toward the courtyard
        for (var i = 0; i < 4; i++)
        {
            Box(-12.5f, 0, 3.4f - i * 0.75f, 1.7f, 0.45f + i * 0.5f, 4.15f - i * 0.75f, C(0x9a968c, Concrete));
            Box(-12.3f, 0.45f + i * 0.5f, 3.55f - i * 0.75f, 1.5f, 0.62f + i * 0.5f, 3.95f - i * 0.75f, C(i % 2 == 0 ? 0x2f6fb8u : 0xe9b93au, Gloss));
        }
        Rail(V(-12.5f, 2.0f, 1.1f), V(1.7f, 2.0f, 1.1f), Steel, 1.0f);
        Floodlight(-21.6f, 3.8f, 40, 12);
        Floodlight(11.5f, 3.8f, 140, 12);

        // --- parking, gate, edges
        for (var i = 0; i < 9; i++)
        {
            var z = -7.4f + i * 2.8f;
            Box(18f, 0.04f, z - 0.06f, 23f, 0.085f, z + 0.06f, Line);
            if (i < 8 && R(0, 1) < 0.7f) Car(20.6f, z + 1.4f, 0);
        }
        Bus(15.9f, 6f, 90, 0xf2b61e);
        Flagpole(5.4f, 1.6f, 0xb6402e);
        Perimeter(23.3f, C(0x3d4650, Metal), 14.2f, 18.2f, brick);
        StreetLamp(13.9f, 0f, 0);
        StreetLamp(13.9f, 16f, 0);
        GlobeLamp(-14f, 2.6f);
        GlobeLamp(4.8f, -2.4f);
        foreach (var (tx, tz, ty) in new[] { (4.6f, -12f, 2), (4.6f, -16f, 2), (4.6f, -20f, 2), (-22f, 21.8f, 0), (12.4f, 21.8f, 0), (5.4f, -4.6f, 0), (-22f, 1.4f, 4), (9f, -7.3f, 4), (11.6f, -7.3f, 4) })
            Tree(tx, tz, R(0.7f, 0.9f), ty);
    }

    // ---------------------------------------------------------------- 8. university campus (72 m)

    private static void Fountain(float x, float z, float r)
    {
        var at = V(x, 0, z);
        var stone = C(0xcfc8b8, Concrete);
        _k.Lathe(at, new[] { (r + 0.4f, 0f), (r + 0.4f, 0.6f), (r, 0.6f), (r, 0.35f) }, 20, stone);
        _k.Disc(V(x, 0.42f, z), r, 20, C(0x4fa9d6, Water));
        _k.Lathe(at, new[] { (0.5f, 0.3f), (0.35f, 1.3f), (1.3f, 1.7f), (1.3f, 1.85f), (1.1f, 1.85f), (1.1f, 1.75f) }, 12, stone);
        _k.Disc(V(x, 1.78f, z), 1.1f, 12, C(0x4fa9d6, Water));
        _k.Lathe(at, new[] { (0.22f, 1.7f), (0.16f, 2.5f), (0.5f, 2.7f), (0.5f, 2.8f), (0f, 2.8f) }, 8, stone);
        _k.Lathe(at, new[] { (0.1f, 2.8f), (0.28f, 3.3f), (0f, 3.9f) }, 6, C(0xd6f0fa, Gloss));
        for (var i = 0; i < 6; i++)
        {
            var a = Mathf.Tau * i / 6;
            _k.Beam(V(x + Mathf.Cos(a) * 1.2f, 1.8f, z + Mathf.Sin(a) * 1.2f), V(x + Mathf.Cos(a) * (r * 0.72f), 0.5f, z + Mathf.Sin(a) * (r * 0.72f)), 0.1f, 0.1f, C(0xd6f0fa, Gloss));
        }
    }

    private static void Columns(float x0, float x1, float z, int n, float h, float r, Color c)
    {
        for (var i = 0; i < n; i++)
        {
            var x = Mathf.Lerp(x0, x1, i / (float)(n - 1));
            Box(x - r * 1.5f, 0, z - r * 1.5f, x + r * 1.5f, 0.3f, z + r * 1.5f, c);
            _k.Lathe(V(x, 0, z), new[] { (r * 1.2f, 0.3f), (r, 0.6f), (r * 0.88f, h - 0.5f), (r * 1.25f, h - 0.3f) }, 10, c);
            Box(x - r * 1.5f, h - 0.3f, z - r * 1.5f, x + r * 1.5f, h, z + r * 1.5f, c);
        }
    }

    private static void University()
    {
        Lot(35.6f, Lawn, Conc);
        var pave = C(0xd9ccb0, Concrete);
        var stone = C(0xe6d3a0);
        var slate = C(0x55667a, Roof);
        // --- paths of the quad: main axis, diagonals, ring round the fountain
        Rect(-2.4f, -12, 2.4f, 35.3f, 0.06f, pave);
        Rect(-17, -13.4f, 17, -10.4f, 0.06f, pave);
        _k.Strip(new[] { new Vector2(-16.5f, -10), new Vector2(0, 8), new Vector2(15.5f, 25) }, 2.0f, 0.065f, pave);
        _k.Strip(new[] { new Vector2(15.5f, -10), new Vector2(0, 8), new Vector2(-16.5f, 25) }, 2.0f, 0.065f, pave);
        _k.Disc(V(0, 0.07f, 8), 6.4f, 28, pave);
        _k.Arc(V(0, 0.075f, 8), 6.0f, 6.4f, 0, Mathf.Tau, 28, C(0xb98a6a, Brick));
        Rect(-34, 23.6f, 34, 26.2f, 0.06f, pave);
        Rect(17.5f, -6.4f, 21, 23.6f, 0.06f, pave);
        Rect(-20.5f, -3, -17.5f, 23.6f, 0.06f, pave);
        Fountain(0, 8, 3.2f);

        // --- main hall: three storeys, portico of six columns under a pediment, dome on a drum
        var top = Block(-15, -33.5f, 15, -19.5f, 0, 3, 4.2f, stone, White, slate, pitch: 2.9f, ww: 1.4f, wh: 2.4f, parapet: false);
        Box(-15.3f, top - 0.2f, -33.8f, 15.3f, top + 0.5f, -19.2f, White);
        _k.HipRoof(-15.6f, -34.1f, 15.6f, -18.9f, top + 0.5f, 3.2f, slate);
        Steps(-8.5f, 8.5f, -15.4f, 1.2f, 5, 0.55f, C(0xcfc8b8, Concrete));
        Box(-8.5f, 0, -19.5f, 8.5f, 1.2f, -15.4f, C(0xcfc8b8, Concrete));
        var cm = _k.Mark();
        Columns(-7.4f, 7.4f, 0, 6, 9.2f, 0.55f, White);
        _k.Place(cm, V(0, 1.2f, -16.2f));
        Box(-8.6f, 10.4f, -19.5f, 8.6f, 11.6f, -15.3f, White);
        _k.Gable(-9f, -19.5f, 9f, -15.0f, 11.6f, 2.8f, slate, true, stone);
        _k.Tube(V(0, 12.7f, -14.98f), V(0, 12.7f, -14.9f), 0.75f, 14, C(0x55667a));
        Pane4(V(-1.6f, 1.3f, -19.42f), Vector3.Right, Vector3.Back, 3.2f, 4.2f, C(0x6a4a30, Gloss));
        Pane4(V(-1.35f, 1.3f, -19.38f), Vector3.Right, Vector3.Back, 2.7f, 3.9f, C(0x8fc4d6, Curtain));
        var copper = C(0x5fb39c, Gloss);
        var dc = V(0, 0, -26.5f);
        _k.Lathe(dc, new[] { (5.4f, top + 2.2f), (5.4f, top + 3.4f), (5.0f, top + 3.4f), (5.0f, top + 6.6f), (5.3f, top + 6.6f), (5.3f, top + 7.0f) }, 20, White);
        for (var i = 0; i < 10; i++)
        {
            var a = Mathf.Tau * i / 10;
            var p = dc + V(Mathf.Cos(a) * 5.02f, top + 4.0f, Mathf.Sin(a) * 5.02f);
            var dir = V(-Mathf.Sin(a), 0, Mathf.Cos(a));
            Pane4(p - dir * 0.5f, dir, V(Mathf.Cos(a), 0, Mathf.Sin(a)), 1.0f, 2.0f, Pane(0.8f));
        }
        var dome = new (float, float)[9];
        for (var i = 0; i <= 8; i++) { var a = Mathf.Pi / 2 * i / 8; dome[i] = (Mathf.Cos(a) * 5.1f, top + 7.0f + Mathf.Sin(a) * 5.0f); }
        dome[8].Item1 = 0.7f;
        _k.Lathe(dc, dome, 20, copper);
        _k.Lathe(dc, new[] { (0.9f, top + 11.8f), (0.9f, top + 13.4f), (1.2f, top + 13.4f), (0.8f, top + 14.2f), (0f, top + 15.4f) }, 8, White, new[] { As(LampWarm, Lamp), White, copper, copper });
        _k.Tube(dc + Up * (top + 15.4f), dc + Up * (top + 17f), 0.07f, 5, Yellow);
        _k.Sphere(dc + Up * (top + 15.6f), 0.28f, 6, 4, Yellow);

        // --- clock tower
        var brick = C(0xb65a40, Brick);
        Box(-21.5f, 0, -18.5f, -17.5f, 19, -14.5f, brick);
        Box(-21.8f, 0, -18.8f, -17.2f, 1.2f, -14.2f, C(0xcfc8b8, Concrete));
        Box(-21.8f, 19, -18.8f, -17.2f, 19.6f, -14.2f, White);
        Box(-21.3f, 19.6f, -18.3f, -17.7f, 23.4f, -14.7f, stone);
        foreach (var (px, pz, n) in new[] { (-19.5f, -14.68f, Vector3.Back), (-19.5f, -18.32f, Vector3.Forward), (-17.68f, -16.5f, Vector3.Right), (-21.32f, -16.5f, Vector3.Left) })
        {
            var c0 = V(px, 21.5f, pz);
            _k.Tube(c0, c0 + n * 0.1f, 1.35f, 16, White);
            _k.Tube(c0 + n * 0.1f, c0 + n * 0.14f, 1.15f, 16, As(C(0xfff4d6), Sign));
            var side = n.Cross(Up);
            _k.Beam(c0 + n * 0.17f, c0 + n * 0.17f + Up * 0.9f, 0.05f, 0.12f, Tyre);
            _k.Beam(c0 + n * 0.17f, c0 + n * 0.17f + side * 0.65f + Up * 0.2f, 0.05f, 0.12f, Tyre);
            Pane4(V(px, 9, pz) - side * 0.5f - n * 0.1f, side, n, 1.0f, 2.2f, Pane(0.7f));
            Pane4(V(px, 14, pz) - side * 0.5f - n * 0.1f, side, n, 1.0f, 2.2f, Pane(0.7f));
        }
        Box(-21.6f, 23.4f, -18.6f, -17.4f, 23.9f, -14.4f, White);
        _k.HipRoof(-21.8f, -18.8f, -17.2f, -14.2f, 23.9f, 4.6f, copper);
        _k.Tube(V(-19.5f, 28.3f, -16.5f), V(-19.5f, 30f, -16.5f), 0.06f, 5, Yellow);
        Box(-19.7f, 28.6f, -16.7f, -19.3f, 29f, -16.3f, RedLight, bottom: true);

        // --- humanities wing: brick, hipped roofs
        var t2 = Block(-34.5f, -33, -23, -4, 0, 3, 3.8f, brick, White, slate, pitch: 2.7f, parapet: false);
        Box(-34.8f, t2 - 0.15f, -33.3f, -22.7f, t2 + 0.35f, -3.7f, White);
        _k.HipRoof(-35f, -33.5f, -22.5f, -3.5f, t2 + 0.35f, 3.4f, C(0x7a4a3a, Roof));
        foreach (var z in new[] { -27f, -18.5f, -10f })
        {
            Box(-23.4f, t2 + 0.6f, z - 1f, -22.2f, t2 + 2.2f, z + 1f, brick);
            _k.Gable(-25.4f, z - 1.2f, -22f, z + 1.2f, t2 + 2.2f, 0.9f, C(0x7a4a3a, Roof));
            Pane4(V(-22.18f, t2 + 0.9f, z - 0.6f), Vector3.Back, Vector3.Right, 1.2f, 1.1f, Pane());
        }
        Door(V(-23f, 0.1f, -19.6f), Vector3.Back, Vector3.Right, 2.2f, 2.8f, C(0x6a4a30, Gloss));
        Box(-28, t2 + 2f, -30, -26.6f, t2 + 5f, -28.6f, brick);

        // --- science wing: white bands, strip glazing, roof observatory
        var sci = C(0xeef0ee);
        Box(22.5f, 0, -33, 34.5f, 15.2f, -9, sci);
        Box(22.4f, 0, -33.1f, 34.6f, 0.8f, -8.9f, C(0x6f7a84, Concrete));
        for (var f = 0; f < 4; f++)
        {
            var y = 1.5f + f * 3.7f;
            Pane4(V(22.44f, y, -32.2f), Vector3.Back, Vector3.Left, 22.4f, 1.8f, C(0x7fb6c9, Curtain));
            Pane4(V(34.56f, y, -32.2f), Vector3.Back, Vector3.Right, 22.4f, 1.8f, C(0x7fb6c9, Curtain));
            Pane4(V(23.3f, y, -8.94f), Vector3.Right, Vector3.Back, 10.4f, 1.8f, C(0x7fb6c9, Curtain));
            Pane4(V(23.3f, y, -33.06f), Vector3.Right, Vector3.Forward, 10.4f, 1.8f, C(0x7fb6c9, Curtain));
        }
        Parapet(22.4f, -33.1f, 34.6f, -8.9f, 15.1f, 0.8f, 0.3f, C(0x2a9d8f));
        Rect(22.7f, -32.8f, 34.3f, -9.2f, 15.25f, C(0x7d8288, Concrete));
        Box(21.4f, 0, -16, 22.5f, 16.4f, -12, C(0x2a9d8f));
        Door(V(22.44f, 0.1f, -22f), Vector3.Back, Vector3.Left, 2.6f, 2.8f, C(0x8fc4d6, Curtain));
        _k.Lathe(V(28.5f, 0, -27), new[] { (3.2f, 15.2f), (3.2f, 17f) }, 16, sci);
        var obs = new (float, float)[7];
        for (var i = 0; i <= 6; i++) { var a = Mathf.Pi / 2 * i / 6; obs[i] = (Mathf.Cos(a) * 3.3f, 17f + Mathf.Sin(a) * 3.3f); }
        _k.Lathe(V(28.5f, 0, -27), obs, 16, C(0xf4f6f6, Gloss));
        _k.Beam(V(28.5f, 17.3f, -27) + V(2.4f, 0, 2.4f), V(28.5f, 20.35f, -27), 0.9f, 0.1f, C(0x30353b));
        AcUnit(26f, -14f, 15.3f);
        AcUnit(29f, -14f, 15.3f);
        AcUnit(32f, -14f, 15.3f, 90);
        SolarRow(24f, -21.5f, 33f, 15.25f, 3);

        // --- library: a glass hall under a floating roof
        var terra = C(0xc8683f);
        Box(21.5f, 0, -3.5f, 34.5f, 9.6f, 21, terra);
        Pane4(V(21.44f, 0.6f, -2.5f), Vector3.Back, Vector3.Left, 22.5f, 8.4f, C(0x86bfd2, Curtain));
        Pane4(V(22.5f, 0.6f, 21.06f), Vector3.Right, Vector3.Back, 11f, 8.4f, C(0x86bfd2, Curtain));
        Wins(21.5f, -3.5f, 34.5f, 21, 2f, 1.0f, 5.5f, 2.6f, 4, White, 0.7f, false);
        Box(19.6f, 9.6f, -4.6f, 35.2f, 10.3f, 22.6f, White);
        Rect(20.2f, -4f, 34.8f, 22f, 10.33f, C(0x7d8288, Concrete));
        for (var i = 0; i < 6; i++) _k.Tube(V(20.2f, 0, -3.6f + i * 5f), V(20.2f, 9.6f, -3.6f + i * 5f), 0.2f, 8, White);
        for (var i = 0; i < 4; i++)
        {
            Box(25f, 10.3f, -1.5f + i * 5.6f, 31f, 10.9f, 1.5f + i * 5.6f, White);
            _k.Gable(25f, -1.5f + i * 5.6f, 31f, 1.5f + i * 5.6f, 10.9f, 0.9f, C(0x9fd4e6, Curtain));
        }
        Steps(19.3f, 21.4f, 4f, 0.3f, 1, 0.01f, pave);

        // --- student hall: four floors with coloured balconies
        var cream = C(0xf2e6c4);
        var t4 = Block(-34.5f, 3, -22, 21, 0, 4, 3.3f, cream, White, C(0x7d8288, Concrete), pitch: 2.5f, parapet: false);
        _k.Gable(-35.1f, 2.4f, -21.4f, 21.6f, t4, 3.0f, C(0x2a9d8f, Roof), true, cream);
        uint[] bal = { 0xe8553f, 0xf0b92e, 0x2f7fd0, 0x4fae5a };
        for (var f = 1; f < 4; f++)
            for (var i = 0; i < 6; i++)
            {
                var z = 4.3f + i * 2.85f;
                Box(-22, f * 3.3f - 0.1f, z, -20.9f, f * 3.3f + 0.05f, z + 2.0f, White, bottom: true);
                Box(-21.0f, f * 3.3f + 0.05f, z, -20.9f, f * 3.3f + 1.0f, z + 2.0f, C(bal[(i + f) % 4]), bottom: true);
            }
        Door(V(-22f, 0.1f, 10.8f), Vector3.Back, Vector3.Right, 2.4f, 2.6f, C(0x2a9d8f));

        // --- front: gate, hedges, bike racks, a few parking bays, a ball court
        foreach (var gx in new[] { -3.6f, 3.6f })
        {
            Box(gx - 0.8f, 0, 33.2f, gx + 0.8f, 4.2f, 34.8f, brick);
            Box(gx - 1f, 4.2f, 33f, gx + 1f, 4.6f, 35f, White);
            _k.Sphere(V(gx, 5f, 34), 0.45f, 8, 5, LampWarm);
            _g.Fan(V(gx, 0.14f, 34), 5f, 12, new Color(0.6f, 0.46f, 0.26f), Colors.Black);
        }
        foreach (var s in new[] { -1f, 1f })
        {
            Box(s * 4.4f, 0, 33.7f, s * 35f, 0.9f, 34.3f, brick);
            Box(s * 4.4f, 0.9f, 33.6f, s * 35f, 1.05f, 34.4f, White);
            Hedge(s * 5f, 32.6f, s * 34.5f, 32.6f, 1.2f, 1.0f);
        }
        Fence(-35.3f, -35.3f, 35.3f, -35.3f, DarkSteel);
        Fence(-35.3f, -35.3f, -35.3f, 35.3f, DarkSteel);
        Fence(35.3f, -35.3f, 35.3f, 35.3f, DarkSteel);
        BikeRack(5.5f, 27.4f, 9);
        BikeRack(-12f, 27.4f, 9);
        Rect(21, 26.2f, 34.6f, 32f, 0.07f, Asph);
        ParkingRow(21.2f, 26.6f, 5, 1, 0.75f);
        BallCourt(-33.5f, 23.4f + 3f, -22.5f, 23.4f + 3f + 5.6f, 0x3f8f5a, 0x3f8f5a);

        // --- quad furniture: avenue trees, lamps, benches, flower beds, a statue
        for (var i = 0; i < 4; i++)
        {
            Tree(-4.6f, 15.5f + i * 4.6f, 0.95f, 2);
            Tree(4.6f, 15.5f + i * 4.6f, 0.95f, 2);
        }
        foreach (var (tx, tz, ty) in new[] { (-13f, 2f, 0), (-9f, -5f, 3), (12f, 1f, 0), (9f, -6f, 0), (-12f, 16f, 0), (11f, 17f, 3), (-14f, 10f, 1), (14f, 9f, 1), (-15.5f, 21f, 0), (15f, 21.5f, 0),
                     (-30f, 0f, 0), (-26f, -1f, 2), (20f, -8f, 4), (-33f, 30.5f, 0), (16f, 30f, 0), (-17f, 30.5f, 3), (33.5f, -5.6f, 2), (-21f, -30f, 1), (19f, -30f, 1), (18.6f, -22f, 0), (-18.6f, -24f, 0) })
            Tree(tx, tz, R(0.85f, 1.1f), ty);
        foreach (var (lx, lz) in new[] { (-3.2f, -8f), (3.2f, -8f), (-3.2f, 20f), (3.2f, 20f), (-3.2f, 29f), (3.2f, 29f), (-7.6f, 8f), (7.6f, 8f), (-16f, -9.4f), (16f, -9.4f), (18.2f, 10f), (-18.2f, 12f) })
            GlobeLamp(lx, lz, 4f);
        Bench(-6.9f, 4.5f, 135);
        Bench(6.9f, 4.5f, -135);
        Bench(-6.9f, 11.5f, 45);
        Bench(6.9f, 11.5f, -45);
        Bench(-3.4f, -3f, -90);
        Bench(3.4f, -3f, 90);
        FlowerBed(-8.5f, 8f, 1.2f, Blooms, 1, 2.2f);
        FlowerBed(8.5f, 8f, 1.2f, Blooms, 1, 2.2f);
        FlowerBed(-6f, -8f, 1.3f, Blooms, 1.8f, 1);
        FlowerBed(6f, -8f, 1.3f, Blooms, 1.8f, 1);
        Box(-0.9f, 0, -6.4f, 0.9f, 1.6f, -4.6f, C(0xcfc8b8, Concrete));
        _k.Lathe(V(0, 1.6f, -5.5f), new[] { (0.45f, 0f), (0.3f, 1.0f), (0.42f, 1.5f), (0.3f, 2.0f), (0.22f, 2.2f), (0.3f, 2.5f), (0f, 2.8f) }, 8, C(0x4f8f7a, Metal));
    }

    // ---------------------------------------------------------------- 9. pocket park (24 m)

    private static void PicnicTable(float x, float z, float yaw)
    {
        var m = _k.Mark();
        Box(-0.9f, 0.7f, -0.4f, 0.9f, 0.78f, 0.4f, Wood, bottom: true);
        Box(-0.9f, 0.4f, -0.95f, 0.9f, 0.47f, -0.65f, Wood, bottom: true);
        Box(-0.9f, 0.4f, 0.65f, 0.9f, 0.47f, 0.95f, Wood, bottom: true);
        foreach (var sx in new[] { -0.7f, 0.7f })
        {
            _k.Beam(V(sx, 0, -0.9f), V(sx, 0.72f, 0.25f), 0.08f, 0.08f, DarkSteel);
            _k.Beam(V(sx, 0, 0.9f), V(sx, 0.72f, -0.25f), 0.08f, 0.08f, DarkSteel);
        }
        _k.Place(m, V(x, 0, z), yaw);
    }

    private static void SmallPark()
    {
        Lot(11.6f, Lawn, C(0xa9a294, Concrete));
        var gravel = C(0xe0cc9c, Dirt);
        Rect(-11.3f, -11.3f, 11.3f, 11.3f, 0.05f, Lawn);
        _k.Disc(V(-4.5f, 0.055f, -5), 5.5f, 18, LawnLight, 1.2f, 0.8f);
        _k.Disc(V(6f, 0.055f, 5.5f), 4.2f, 18, LawnLight, 0.9f, 1.1f);
        _k.Strip(new[] { new Vector2(0, 11.5f), new Vector2(0.2f, 8.5f), new Vector2(-1.8f, 6f), new Vector2(-2.6f, 3.6f), new Vector2(-0.8f, 1.2f), new Vector2(1.5f, 0.5f) }, 1.9f, 0.07f, gravel);
        _k.Strip(new[] { new Vector2(1.5f, 0.5f), new Vector2(4.4f, -2.2f), new Vector2(5f, -5f), new Vector2(3.2f, -7.6f), new Vector2(0f, -8.6f), new Vector2(-4f, -8.2f), new Vector2(-7.4f, -9.2f) }, 1.7f, 0.07f, gravel);
        _k.Strip(new[] { new Vector2(-0.8f, 1.2f), new Vector2(-5f, 1.4f), new Vector2(-8f, 3.4f), new Vector2(-11.4f, 4.2f) }, 1.5f, 0.07f, gravel);
        _k.Disc(V(1.6f, 0.08f, 0.4f), 3.7f, 22, C(0xd6c8ac, Concrete));
        _k.Arc(V(1.6f, 0.085f, 0.4f), 3.4f, 3.7f, 0, Mathf.Tau, 22, C(0xb98a6a, Brick));
        Fountain(1.6f, 0.4f, 1.9f);
        _k.Disc(V(-7.6f, 0.08f, -9.2f), 2.1f, 14, C(0xd6c8ac, Concrete));
        PicnicTable(-7.8f, -9.3f, 25);

        Bench(5.0f, 2.2f, -115);
        Bench(-1.6f, 3.0f, 40);
        Bench(1.2f, -3.2f, 175);
        Bench(-6.4f, 2.8f, 15, 0x3a7a5a);
        FlowerBed(3.6f, 8.6f, 1.2f, Blooms, 1.7f, 1);
        FlowerBed(-4.6f, 8.8f, 1.1f, new uint[] { 0xf2c230, 0xfafafa, 0xe9762b }, 1.6f, 1);
        FlowerBed(7.4f, -6.6f, 1.3f, new uint[] { 0xe8455a, 0xf08ab0, 0x8f6fd6 }, 1, 1.4f);
        FlowerBed(-6.6f, -2.6f, 1.0f, Blooms);
        Tree(-8.2f, 8f, 0.8f, 0);
        Tree(8.4f, 8.6f, 0.72f, 3);
        Tree(8.6f, 0.2f, 0.72f, 0);
        Tree(-9f, -4.6f, 0.8f, 1);
        Tree(-3.2f, -4.6f, 0.68f, 3);
        Tree(9f, -9.6f, 0.75f, 1);
        Tree(1.6f, -10f, 0.7f, 2);
        Tree(-10f, 10.2f, 0.6f, 4);
        Tree(5.6f, 10.6f, 0.6f, 4);
        Tree(-4.2f, -10.4f, 0.6f, 4);
        Tree(10.2f, 4.4f, 0.6f, 4);
        GlobeLamp(-1.6f, 8.6f);
        GlobeLamp(4.6f, -2.6f);
        GlobeLamp(-5.2f, -7f);
        // hedge and low rail round the edge, gate posts on the front
        Hedge(-11f, -11f, 11f, -11f, 0.9f, 0.8f);
        Hedge(11f, -11f, 11f, 11f, 0.9f, 0.8f);
        Hedge(-11f, -11f, -11f, 3.2f, 0.9f, 0.8f);
        Hedge(-11f, 5.2f, -11f, 11f, 0.9f, 0.8f);
        Hedge(-11f, 11f, -1.3f, 11f, 0.9f, 0.8f);
        Hedge(1.3f, 11f, 11f, 11f, 0.9f, 0.8f);
        foreach (var gx in new[] { -1.4f, 1.4f })
        {
            Box(gx - 0.3f, 0, 10.7f, gx + 0.3f, 1.8f, 11.3f, C(0xb98a6a, Brick));
            Box(gx - 0.38f, 1.8f, 10.62f, gx + 0.38f, 1.95f, 11.38f, White);
            _k.Sphere(V(gx, 2.2f, 11f), 0.26f, 6, 4, LampWarm);
        }
        Box(-6.2f, 0, 5.2f, -5.7f, 0.9f, 5.7f, C(0x3a7a5a, Gloss));
    }

    // ---------------------------------------------------------------- 10. large park (48 m)

    private static void Gazebo(float x, float z)
    {
        var at = V(x, 0, z);
        _k.Lathe(at, new[] { (3.6f, 0f), (3.6f, 0.25f), (3.3f, 0.25f), (3.3f, 0.5f) }, 6, C(0xcfc8b8, Concrete), capTop: true, facet: true);
        for (var i = 0; i < 6; i++)
        {
            float a = Mathf.Tau * i / 6, a1 = Mathf.Tau * (i + 1) / 6;
            Vector3 p = at + V(Mathf.Cos(a) * 3f, 0.5f, Mathf.Sin(a) * 3f), q = at + V(Mathf.Cos(a1) * 3f, 0.5f, Mathf.Sin(a1) * 3f);
            _k.Tube(p, p + Up * 3f, 0.14f, 6, White);
            _k.Beam(p + Up * 2.85f, q + Up * 2.85f, 0.14f, 0.22f, White);
            if (i != 1) { _k.Beam(p + Up * 0.9f, q + Up * 0.9f, 0.08f, 0.08f, White); _k.Beam(p + Up * 0.45f, q + Up * 0.45f, 0.06f, 0.06f, White); }
        }
        _k.Lathe(at, new[] { (4.0f, 3.4f), (2.2f, 4.5f), (0.9f, 5.0f), (0.9f, 5.6f), (1.3f, 5.6f), (0f, 6.7f) }, 6, C(0xb8482f, Roof), facet: true);
        _k.Lathe(at, new[] { (4.0f, 3.4f), (0f, 3.6f) }, 6, C(0xe6d3a0), inside: true, facet: true);
        _k.Sphere(at + Up * 6.8f, 0.2f, 6, 4, Yellow);
        _k.Sphere(at + Up * 3.2f, 0.25f, 6, 4, LampWarm);
        _g.Fan(V(x, 0.6f, z), 6f, 12, new Color(0.6f, 0.46f, 0.26f), Colors.Black);
    }

    private static void LargePark()
    {
        Lot(23.6f, Lawn, C(0xa9a294, Concrete));
        var gravel = C(0xe0cc9c, Dirt);
        var pc = V(-6f, 0, -4.5f);
        float PondR(float a) => 9.3f + 1.6f * Mathf.Sin(2 * a + 0.5f) + 1.0f * Mathf.Sin(3 * a + 1.3f);
        foreach (var (lx, lz, lr) in new[] { (12f, 14f, 7f), (-14f, 16f, 6f), (14f, -14f, 7f), (-16f, -17f, 6f) }) _k.Disc(V(lx, 0.055f, lz), lr, 18, LawnLight, 1.2f, 0.9f);
        // loop path round the pond, spurs to the gate, the gazebo and the play corner
        var loop = new Vector2[33];
        for (var i = 0; i <= 32; i++) { var a = Mathf.Tau * i / 32; var r = PondR(a) + 3.0f; loop[i] = new Vector2(pc.X + Mathf.Cos(a) * r, pc.Z + Mathf.Sin(a) * r); }
        _k.Strip(loop, 2.0f, 0.07f, gravel);
        _k.Strip(new[] { new Vector2(0, 23.5f), new Vector2(0, 17f), new Vector2(-2.5f, 12f), new Vector2(-4.5f, 8.4f) }, 2.6f, 0.07f, gravel);
        _k.Strip(new[] { new Vector2(8.6f, -6f), new Vector2(12f, -10f), new Vector2(13.5f, -13.5f) }, 1.8f, 0.07f, gravel);
        _k.Strip(new[] { new Vector2(0, 17f), new Vector2(6f, 15f), new Vector2(10f, 12f) }, 1.8f, 0.07f, gravel);
        _k.Strip(new[] { new Vector2(0, 17f), new Vector2(-6f, 16.5f), new Vector2(-10f, 15f) }, 1.8f, 0.07f, gravel);
        _k.Strip(new[] { new Vector2(7.8f, -1f), new Vector2(14f, 1f), new Vector2(23.4f, 1.5f) }, 1.8f, 0.07f, gravel);
        // pond: sandy rim, water, reeds, lily pads, island, boat
        _k.Blob(pc + Up * 0.08f, a => PondR(a) + 0.7f, 40, Sand);
        _k.Blob(pc + Up * 0.11f, PondR, 40, C(0x3f93b8, Water));
        _k.Blob(pc + Up * 0.12f, a => PondR(a) * 0.6f, 30, C(0x3a8aad, Water));
        var isle = pc + V(-1.5f, 0, 0.5f);
        _k.Lathe(isle, new[] { (3.3f, 0.05f), (3.0f, 0.3f), (2.6f, 0.55f), (1.4f, 0.8f), (0f, 0.85f) }, 14, Lawn, new[] { Sand, Lawn, Lawn, Lawn }, sx: 1.1f, sz: 0.9f);
        var im = _k.Mark();
        Tree(0, 0, 0.9f, 3);
        _k.Place(im, isle + V(-0.6f, 0.75f, 0.2f));
        Tree(isle.X + 1.6f, isle.Z - 0.9f, 0.5f, 4);
        for (var i = 0; i < 9; i++)
        {
            float a = R(0, 6.28f), d = R(0.62f, 0.9f) * PondR(a);
            _k.Disc(pc + V(Mathf.Cos(a) * d, 0.14f, Mathf.Sin(a) * d), R(0.3f, 0.5f), 7, C(0x4f9a4a, Leaf));
        }
        for (var i = 0; i < 12; i++)
        {
            float a = 2.2f + i * 0.09f, d = PondR(a) - 0.4f;
            var q = pc + V(Mathf.Cos(a) * d, 0.1f, Mathf.Sin(a) * d);
            _k.Tube(q, q + V(R(-0.1f, 0.1f), R(1.0f, 1.6f), R(-0.1f, 0.1f)), 0.05f, 4, C(0x6a8f3a, Leaf), 0.02f, false);
        }
        var bm = _k.Mark();
        _k.Lathe(V(0, 0, 0), new[] { (0.5f, 0f), (0.75f, 0.45f), (0.68f, 0.45f), (0.45f, 0.08f) }, 8, C(0xc8452f, Gloss), sx: 2.2f, capBottom: false);
        Box(-0.9f, 0.08f, -0.4f, 0.9f, 0.12f, 0.4f, Wood);
        Box(-0.15f, 0.28f, -0.65f, 0.15f, 0.33f, 0.65f, Wood, bottom: true);
        _k.Place(bm, pc + V(2.5f, 0.1f, 4.6f), 35);
        // arched bridge to the island
        var bx0 = isle.X + 2.6f;
        var bx1 = pc.X + PondR(0) + 0.9f;
        Vector3 Bp(float t) => V(Mathf.Lerp(bx0, bx1, t), 0.5f + Mathf.Sin(Mathf.Pi * t) * 1.3f, isle.Z - 0.2f);
        var redc = C(0xc8402f, Gloss);
        for (var i = 0; i < 8; i++)
        {
            Vector3 p = Bp(i / 8f), q = Bp((i + 1) / 8f);
            _k.Beam(p, q, 1.8f, 0.16f, Wood);
            foreach (var s in new[] { -0.85f, 0.85f })
            {
                _k.Beam(p + V(0, 0.95f, s), q + V(0, 0.95f, s), 0.09f, 0.09f, redc);
                _k.Beam(p + V(0, 0, s), p + V(0, 0.95f, s), 0.09f, 0.09f, redc);
            }
        }
        foreach (var s in new[] { -0.85f, 0.85f }) _k.Beam(Bp(1) + V(0, -0.4f, s), Bp(1) + V(0, 1.1f, s), 0.14f, 0.14f, redc);

        Gazebo(14.5f, -15f);
        PicnicTable(8.6f, -17.5f, 20);
        PicnicTable(19.5f, -9.6f, 80);
        PicnicTable(8.2f, -12.6f, -30);

        // --- play corner on rubber, half ball court
        _k.Disc(V(15.5f, 0.08f, 12.5f), 6.6f, 22, C(0xd9694a, Asphalt), 1.0f, 0.95f);
        _k.Disc(V(17f, 0.1f, 14.6f), 2.4f, 16, C(0x4f9fd0, Asphalt));
        SlideTower(12.6f, 10.6f, 20);
        SwingSet(17.6f, 9.2f, -15);
        ClimbDome(17f, 14.6f);
        SeeSaw(12.6f, 15.4f, 70);
        Carousel(14.6f, 13.2f);
        BallCourt(-21.4f, 9.4f, -12f, 21.6f, 0x3f8f5a, 0xc9583c);

        // --- planting: groves, avenue, beds; lamps, benches; gates and railings
        foreach (var (tx, tz, ty) in new[] { (-20f, -20f, 1), (-16.5f, -21f, 1), (-21f, -15.5f, 1), (-17.6f, -17f, 0), (-13f, -20.5f, 0), (-21f, -10.5f, 0), (-8f, -21f, 3), (-2f, -21.2f, 0), (4f, -20.5f, 2), (7.5f, -21.5f, 2),
                     (21f, -21f, 0), (21.2f, -4f, 0), (20.5f, 4.6f, 3), (9.4f, 4f, 0), (10.6f, 20.6f, 0), (21f, 20.8f, 1), (4.2f, 20.4f, 3), (-4.4f, 20.4f, 3), (-10.4f, 21f, 0), (-21.4f, 5.4f, 0), (-10.6f, 9.6f, 0), (6.6f, 9.6f, 3), (21.4f, 9f, 2), (11f, -3.4f, 0), (3.4f, -18f, 4), (-12f, 6.4f, 4) })
            Tree(tx, tz, R(0.85f, 1.15f), ty);
        FlowerBed(3.2f, 14f, 1.3f, Blooms, 1.5f, 1);
        FlowerBed(-3.6f, 19f, 1.1f, new uint[] { 0xe8455a, 0xfafafa }, 1.5f, 1);
        FlowerBed(3.6f, 19.6f, 1.1f, new uint[] { 0xf2c230, 0xe9762b }, 1.5f, 1);
        FlowerBed(10.6f, -7f, 1.2f, Blooms);
        FlowerBed(-19f, 0f, 1.4f, new uint[] { 0x8f6fd6, 0xf08ab0, 0xfafafa }, 1, 1.6f);
        foreach (var (lx, lz) in new[] { (-1.9f, 20.5f), (1.9f, 13f), (9.6f, 0.6f), (-6f, -17.2f), (-19.4f, -6f), (-10f, 12.6f), (9.6f, -10.6f), (19f, 2.8f), (9.4f, 17.4f) }) GlobeLamp(lx, lz);
        Bench(7.6f, 3.2f, -110);
        Bench(-1f, 9.4f, 170);
        Bench(-17.6f, 2f, 60);
        Bench(-9f, -16.6f, 10);
        Bench(1.4f, -15.4f, -25);
        Bench(1.8f, 16.6f, -90);
        Bench(11f, 6.4f, 0, 0x3a7a5a);
        Bench(-11.4f, 16f, 90, 0x3a7a5a);
        var rail = C(0x2f4a3a, Metal);
        Fence(-23.3f, -23.3f, 23.3f, -23.3f, rail, 1.5f);
        Fence(-23.3f, -23.3f, -23.3f, 23.3f, rail, 1.5f);
        Fence(23.3f, -23.3f, 23.3f, 0.2f, rail, 1.5f);
        Fence(23.3f, 2.8f, 23.3f, 23.3f, rail, 1.5f);
        Fence(-23.3f, 23.3f, -2.6f, 23.3f, rail, 1.5f);
        Fence(2.6f, 23.3f, 23.3f, 23.3f, rail, 1.5f);
        foreach (var gx in new[] { -2.6f, 2.6f })
        {
            Box(gx - 0.5f, 0, 22.7f, gx + 0.5f, 3.6f, 23.7f, C(0xb98a6a, Brick));
            Box(gx - 0.62f, 3.6f, 22.58f, gx + 0.62f, 3.85f, 23.82f, White);
            _k.Sphere(V(gx, 4.25f, 23.2f), 0.36f, 8, 5, LampWarm);
            _g.Fan(V(gx, 0.14f, 23.2f), 4.5f, 12, new Color(0.6f, 0.46f, 0.26f), Colors.Black);
        }
        for (var i = 0; i < 8; i++)
        {
            Vector3 A(float t) => V(-2.6f + 5.2f * t, 3.85f + Mathf.Sin(Mathf.Pi * t) * 1.2f, 23.2f);
            _k.Beam(A(i / 8f), A((i + 1) / 8f), 0.16f, 0.16f, rail);
        }
        Hedge(-22.4f, 22.2f, -4f, 22.2f, 1.0f, 0.9f);
        Hedge(4f, 22.2f, 22.4f, 22.2f, 1.0f, 0.9f);
    }

    // ---------------------------------------------------------------- 11. police station (48 m)

    private static void RollerDoor(float x, float z, float w, float h, Color c, bool windows = true)
    {
        Pane4(V(x - 0.2f, 0.05f, z + 0.05f), Vector3.Right, Vector3.Back, w + 0.4f, h + 0.25f, White);
        Pane4(V(x, 0.05f, z + 0.1f), Vector3.Right, Vector3.Back, w, h, c);
        for (var y = 0.7f; y < h - 0.2f; y += 0.7f) Box(x, y, z + 0.1f, x + w, y + 0.07f, z + 0.15f, Mul(c, 0.7f));
        if (windows) for (var i = 0; i < 4; i++) Pane4(V(x + 0.35f + i * (w - 0.7f) / 4 + 0.1f, h * 0.55f, z + 0.16f), Vector3.Right, Vector3.Back, (w - 0.7f) / 4 - 0.2f, 0.75f, Pane(0.6f));
    }

    private static void PoliceStation()
    {
        var navy = C(0x254a84);
        var stone = C(0xdfd3b4);
        var blueLamp = C(0x3d86ff, Lamp);
        Lot(23.6f, Lawn, Conc);
        var pave = C(0xcfc5b0, Concrete);
        Rect(-9, 7, 9, 23.3f, 0.06f, pave);
        Rect(-16, 5, 11.6f, 7.4f, 0.06f, pave);
        Rect(11.6f, -8, 22.6f, 23.3f, 0.07f, Asph);
        Rect(-22.6f, -22.6f, 22.6f, -8, 0.07f, Asph);
        for (var z = 9.5f; z < 22; z += 3.2f) Box(14.15f, 0.04f, z, 14.35f, 0.085f, z + 1.6f, Line);

        // --- main block: stone ground floor, navy trim, parapet; taller entrance bay
        var top = Block(-15, -8, 10, 5, 0, 3, 3.7f, stone, navy, C(0x7d8288, Concrete), pitch: 2.75f, ww: 1.4f, wh: 1.9f);
        Box(-15.1f, 0, -8.1f, 10.1f, 3.6f, 5.1f, C(0xb9ad92, Concrete));
        Wins(-15.1f, -8.1f, 10.1f, 5.1f, 1.0f, 1.4f, 1.9f, 2.75f, 15, navy, 0.7f);
        Box(-4.2f, 0, 5, 4.2f, top + 1.8f, 7, navy);
        Box(-4.5f, top + 1.8f, 4.8f, 4.5f, top + 2.3f, 7.2f, White);
        Pane4(V(-1.6f, 4.4f, 7.06f), Vector3.Right, Vector3.Back, 3.2f, top - 3.4f, C(0x8fc4d6, Curtain));
        Box(-4.22f, top + 0.5f, 7.0f, 4.22f, top + 1.3f, 7.08f, As(C(0x3d86ff), Sign));
        Box(-3.2f, top + 0.75f, 7.08f, 3.2f, top + 1.05f, 7.12f, As(C(0xffffff), Sign));
        // landing, steps, canopy on two pillars, blue lamps
        Box(-4.6f, 0, 7, 4.6f, 1.0f, 9.2f, C(0xb9ad92, Concrete));
        Steps(-4.6f, 4.6f, 9.2f, 1.0f, 5, 0.42f, C(0xcfc8b8, Concrete));
        Pane4(V(-1.5f, 1.0f, 7.07f), Vector3.Right, Vector3.Back, 3.0f, 2.8f, White);
        Pane4(V(-1.3f, 1.0f, 7.12f), Vector3.Right, Vector3.Back, 2.6f, 2.6f, C(0x6aa7c0, Curtain));
        Box(-5f, 4.1f, 7, 5f, 4.5f, 10.2f, White);
        Box(-5.05f, 4.2f, 10.1f, 5.05f, 4.4f, 10.25f, navy);
        foreach (var sx in new[] { -4.2f, 4.2f })
        {
            Box(sx - 0.3f, 1.0f, 8.6f, sx + 0.3f, 4.1f, 9.2f, stone);
            _k.Tube(V(sx, 0, 11.6f), V(sx, 2.6f, 11.6f), 0.1f, 6, navy);
            _k.Sphere(V(sx, 2.9f, 11.6f), 0.36f, 8, 5, blueLamp);
            _g.Fan(V(sx, 0.14f, 11.6f), 5f, 12, new Color(0.2f, 0.36f, 0.75f), Colors.Black);
        }
        Rail(V(-4.6f, 1.0f, 7.1f), V(-4.6f, 1.0f, 9.1f), navy, 0.9f);
        Rail(V(4.6f, 1.0f, 7.1f), V(4.6f, 1.0f, 9.1f), navy, 0.9f);
        // roof: plant, skylight, radio mast with dishes and whip aerials
        AcUnit(-12f, 1.5f, top + 0.04f);
        AcUnit(-9f, 1.5f, top + 0.04f);
        AcUnit(6.5f, -5f, top + 0.04f, 90);
        Box(-2f, top, -6f, 2.5f, top + 2.3f, -2.5f, C(0xd9d2c0));
        _k.Gable(2.5f + 1f, -1f, 8f, 2.6f, top + 0.2f, 0.8f, C(0x9fd4e6, Curtain));
        Lattice(V(-10.5f, top, -4f), 2.0f, 0.5f, 13f, 6, C(0xc9ced2, Metal), 0.11f);
        _k.Tube(V(-10.5f, top + 13f, -4f), V(-10.5f, top + 16.5f, -4f), 0.05f, 4, Steel);
        _k.Tube(V(-10.2f, top + 13f, -3.7f), V(-10.2f, top + 15f, -3.7f), 0.04f, 4, Steel);
        Box(-10.65f, top + 13f, -4.15f, -10.35f, top + 13.4f, -3.85f, RedLight, bottom: true);
        _k.Tube(V(-10.0f, top + 9f, -4f), V(-9.7f, top + 9f, -4f), 0.7f, 10, C(0xeef0ee, Gloss));
        _k.Tube(V(-10.6f, top + 7f, -3.5f), V(-10.6f, top + 7f, -3.2f), 0.55f, 10, C(0xeef0ee, Gloss));

        // --- custody wing
        Block(-22, -6, -15, 4, 0, 1, 4.2f, C(0xc9bfa6), navy, C(0x7d8288, Concrete), sides: 1 | 8, ww: 0.9f, wh: 0.8f, pitch: 1.9f);

        // --- vehicle yard behind: garage with three doors, patrol cars, a van, fuel pump
        Box(-22.4f, 0, -22.6f, -2, 4.6f, -16.6f, stone);
        Box(-22.6f, 4.6f, -22.8f, -1.8f, 5.0f, -16.2f, navy);
        for (var i = 0; i < 3; i++) RollerDoor(-21.4f + i * 6.6f, -16.6f, 5.2f, 3.6f, C(0x3d6aa8, Metal));
        Wins(-22.4f, -22.6f, -2, -16.6f, 2.4f, 1.6f, 0.9f, 3.3f, 2 | 4, navy, 0.5f, false);
        for (var i = 0; i < 3; i++) RoofVent(-18.5f + i * 6.4f, -19.6f, 5.0f, 0.5f);
        ServiceCar(-18.6f, -12.6f, -90, 0x2a5cb0, blueLamp);
        ServiceCar(-12.2f, -12.9f, -90, 0x2a5cb0, blueLamp);
        ServiceCar(1.6f, -19.6f, 0, 0x2a5cb0, blueLamp);
        ServiceCar(1.4f, -22f + 5.6f, 0, 0x2a5cb0, blueLamp);
        Van(9.2f, -20.4f, 180, C(0xf4f4f0, Gloss), C(0x2a5cb0, Gloss), blueLamp, 6f, 2.6f);
        ServiceCar(17f, -2f, 90, 0x2a5cb0, blueLamp);
        Box(14.6f, 0, -21.6f, 17.2f, 0.25f, -19.6f, Conc);
        Box(15.4f, 0.25f, -21f, 16.4f, 1.9f, -20.2f, C(0xf0c23a, Gloss));
        Box(14.4f, 3.4f, -22f, 17.4f, 3.65f, -19.2f, navy);
        _k.Tube(V(14.8f, 0, -21.6f), V(14.8f, 3.4f, -21.6f), 0.1f, 5, White);
        _k.Tube(V(17f, 0, -19.6f), V(17f, 3.4f, -19.6f), 0.1f, 5, White);
        var fc = C(0x3d4650, Metal);
        Fence(-23.3f, -23.3f, 23.3f, -23.3f, fc, 2.4f);
        Fence(-23.3f, -23.3f, -23.3f, -8f, fc, 2.4f);
        Fence(23.3f, -23.3f, 23.3f, -8f, fc, 2.4f);
        Fence(-23.3f, -8f, -22f, -8f, fc, 2.4f);
        Fence(10f, -8f, 12f, -8f, fc, 2.4f);
        Fence(18.4f, -8f, 23.3f, -8f, fc, 2.4f);
        Box(11.8f, 0, -8.3f, 12.2f, 1.3f, -7.9f, Yellow);
        for (var i = 0; i < 6; i++) Box(12.2f + i * 1.0f, 1.05f, -8.17f, 13.2f + i * 1.0f, 1.21f, -8.03f, i % 2 == 0 ? C(0xd23a2a, Gloss) : Line);
        Floodlight(22.4f, -16f, 180, 10);
        Floodlight(-22.4f, -9.4f, -40, 10);

        // --- visitors' parking, flag, lawn and planting
        for (var i = 0; i < 6; i++)
        {
            var z = 6f + i * 2.8f;
            Box(17.2f, 0.04f, z - 0.06f, 22.4f, 0.085f, z + 0.06f, Line);
            if (i < 5 && R(0, 1) < 0.6f) Car(19.9f, z + 1.4f, 0);
        }
        Flagpole(-7.2f, 12.5f, 0x254a84, 10f);
        Box(6.4f, 0, 14f, 8.6f, 0.4f, 15f, C(0xb9ad92, Concrete));
        Box(6.7f, 0.4f, 14.3f, 8.3f, 2.0f, 14.7f, As(C(0x3d86ff), Sign));
        Box(6.9f, 1.0f, 14.71f, 8.1f, 1.3f, 14.74f, As(C(0xffffff), Sign));
        Hedge(-22.6f, 22.4f, -9.6f, 22.4f, 0.9f, 0.9f);
        Hedge(9.6f, 22.4f, 11.2f, 22.4f, 0.9f, 0.9f);
        Hedge(-22.6f, 5.6f, -22.6f, 22.4f, 0.9f, 0.9f);
        foreach (var (tx, tz, ty) in new[] { (-19f, 18f, 0), (-13.5f, 12f, 0), (-19.5f, 9.4f, 3), (-12f, 20f, 2), (10.4f, 11f, 0), (10.4f, 19f, 0), (-17f, 6.6f, 4), (-11.5f, 6.6f, 4), (8f, 6.6f, 4) })
            Tree(tx, tz, R(0.75f, 0.95f), ty);
        Bench(-10f, 15f, 90);
        Bench(-5.2f, 20f, 90, 0x254a84);
        FlowerBed(-15.5f, 15.5f, 1.2f, new uint[] { 0xfafafa, 0x2f7fd0, 0xf2c230 }, 1.5f, 1);
        StreetLamp(-8.6f, 21.5f, 0);
        StreetLamp(11.9f, 14f, 0);
        for (var i = 0; i < 7; i++) _k.Tube(V(-7.5f + i * 2.5f, 0, 23f), V(-7.5f + i * 2.5f, 0.9f, 23f), 0.13f, 6, navy);
    }

    // ---------------------------------------------------------------- 12. fire station (48 m)

    private static void FireEngine(float x, float z, float yaw)
    {
        var red = C(0xd2362a, Gloss);
        var m = _k.Mark();
        Box(-4.2f, 0.55f, -1.25f, 1.9f, 3.0f, 1.25f, red, bottom: true);
        Box(1.9f, 0.55f, -1.25f, 4.2f, 2.9f, 1.25f, red, bottom: true);
        Box(2.5f, 1.7f, -1.27f, 4.23f, 2.6f, 1.27f, C(0x1c242d, Gloss));
        Box(1.95f, 2.9f, -1.2f, 4.15f, 3.0f, 1.2f, C(0xf4f4f0, Gloss));
        Box(2.6f, 3.0f, -0.8f, 3.0f, 3.22f, 0.8f, C(0x3d86ff, Lamp), bottom: true);
        Box(-4.22f, 1.15f, -1.27f, 4.22f, 1.4f, 1.27f, C(0xf2c230, Gloss));
        for (var i = 0; i < 3; i++)
        {
            Box(-3.9f + i * 1.9f, 1.5f, -1.28f, -2.3f + i * 1.9f, 2.8f, -1.25f, C(0xb9bcc0, Metal));
            Box(-3.9f + i * 1.9f, 1.5f, 1.25f, -2.3f + i * 1.9f, 2.8f, 1.28f, C(0xb9bcc0, Metal));
        }
        _k.Beam(V(-4.4f, 3.25f, -0.4f), V(2.2f, 3.5f, -0.4f), 0.08f, 0.14f, C(0xc9ced2, Metal));
        _k.Beam(V(-4.4f, 3.25f, 0.4f), V(2.2f, 3.5f, 0.4f), 0.08f, 0.14f, C(0xc9ced2, Metal));
        for (var i = 0; i < 9; i++) _k.Beam(V(-4.2f + i * 0.78f, 3.27f + i * 0.03f, -0.4f), V(-4.2f + i * 0.78f, 3.27f + i * 0.03f, 0.4f), 0.07f, 0.07f, C(0xc9ced2, Metal));
        Box(-3.6f, 3.0f, -0.7f, -2.6f, 3.3f, 0.7f, C(0x8a8f96, Metal));
        foreach (var wx in new[] { -3.0f, -1.8f, 3.0f })
        {
            Box(wx - 0.52f, 0, -1.3f, wx + 0.52f, 1.05f, -0.95f, Tyre);
            Box(wx - 0.52f, 0, 0.95f, wx + 0.52f, 1.05f, 1.3f, Tyre);
        }
        Box(4.2f, 0.8f, -1.1f, 4.24f, 1.05f, -0.6f, LampWarm);
        Box(4.2f, 0.8f, 0.6f, 4.24f, 1.05f, 1.1f, LampWarm);
        Box(4.2f, 0.4f, -1.25f, 4.45f, 0.75f, 1.25f, C(0xc9ced2, Metal));
        _k.Place(m, V(x, 0, z), yaw);
    }

    /// <summary>One wide hall with the buses under its roof: they drive out between the columns of the open front.</summary>
    private static void BusDepot()
    {
        var blue = C(0x2f6fb0, Metal);
        var sheet = C(0xd9dcdc, Metal);
        Lot(23.6f, C(0xb0ab9e, Concrete), Conc);
        Rect(-22.8f, -20, 22.8f, 23.3f, 0.06f, Asph);
        // --- walls at the back and the sides, dark inside
        Box(-22.6f, 0, -21, 22.6f, 6.4f, -20.4f, sheet);
        Box(-22.6f, 0, -20.4f, -22, 6.4f, 20, sheet);
        Box(22, 0, -20.4f, 22.6f, 6.4f, 20, sheet);
        // --- the open front: columns, a deep blue fascia with the sign of a bus on it
        for (var i = 0; i < 5; i++) Box(-22.6f + i * 11.15f, 0, 19.2f, -22 + i * 11.15f, 6.4f, 20, White);
        Box(-23, 5.2f, 19.6f, 23, 7.6f, 20.4f, blue);
        Box(-23, 5.9f, 20.4f, 23, 6.2f, 20.46f, White);
        for (var i = 0; i < 4; i++)
        {
            var x = -16.7f + i * 11.15f;
            for (var j = 0; j < 4; j++) Rect(x - 2.2f + j * 1.2f, 20.6f, x - 1.6f + j * 1.2f, 22.8f, 0.08f, Yellow);
            Box(x - 1.2f, 5.0f, 19.2f, x + 1.2f, 5.2f, 19.5f, LampCool, bottom: true);
            _g.Fan(V(x, 0.14f, 21), 5f, 12, new Color(0.4f, 0.44f, 0.5f), Colors.Black, 1.2f, 0.8f);
        }
        // --- four saw-tooth roofs with glass to the north
        Box(-23, 6.4f, -21.4f, 23, 7, 20, C(0x8f979c, Concrete));
        for (var i = 0; i < 4; i++)
        {
            float z0 = -20 + i * 9.6f, z1 = z0 + 8.8f;
            _k.QuadAuto(V(-22, 7, z1), V(22, 7, z1), V(22, 9.6f, z0), V(-22, 9.6f, z0), Up, C(0xc3ccd2, Metal));
            _k.QuadAuto(V(-22, 7, z0), V(22, 7, z0), V(22, 9.6f, z0), V(-22, 9.6f, z0), Vector3.Forward, C(0x9fc6d8, Gloss));
            foreach (var x in new[] { -22f, 22f }) _k.Tri(V(x, 7, z0), V(x, 9.6f, z0), V(x, 7, z1), x < 0 ? Vector3.Left : Vector3.Right, sheet);
        }
        // --- the sign on the roof edge
        Box(-5.2f, 7.6f, 19.8f, 5.2f, 11.4f, 20.3f, blue);
        Box(-4, 8.4f, 20.3f, 4, 10.7f, 20.36f, As(C(0xffffff), Sign));
        for (var i = 0; i < 4; i++) Box(-3.6f + i * 1.8f, 9.4f, 20.36f, -2.1f + i * 1.8f, 10.4f, 20.4f, As(C(0x2f6fb0), Sign));
        foreach (var x in new[] { -2.5f, 2.5f }) _k.Tube(V(x, 8.4f, 20.2f), V(x, 8.4f, 20.45f), 0.6f, 10, DarkSteel);
    }

    // ---- car parks: where the bays are, for the cars that CarParkRenderer puts in them

    public const float BayWidth = 2.7f, BayDepth = 5f;
    public const int CarParkBays = 16, GarageBays = 15, GarageFloors = 4;
    private const float FloorHeight = 3.3f;
    /// <summary>Rows of bays: where cars drive in, and whether towards the street (1) or away from it (-1).</summary>
    public static readonly (float From, int In)[] CarParkRows = [(-17.6f, -1), (-6.6f, -1), (-6.6f, 1), (9.4f, -1), (9.4f, 1)], GarageRows = [(-15.6f, -1), (-4.6f, -1), (-4.6f, 1), (6.4f, 1)];

    public static float FloorAt(bool garage, int floor) => garage ? 0.12f + floor * FloorHeight : 0.05f;

    /// <summary>A mast with the white P on blue.</summary>
    private static void ParkingSign(float x, float z, float top)
    {
        Color blue = As(C(0x2456b8), Sign), white = As(C(0xffffff), Sign);
        Box(x - 0.2f, 0, z - 0.2f, x + 0.2f, top - 3, z + 0.2f, Steel);
        Box(x - 1.7f, top - 3.4f, z - 0.25f, x + 1.7f, top, z + 0.25f, blue, bottom: true);
        foreach (var s in new[] { 1, -1 })
        {
            float a = z + s * 0.25f, b = z + s * 0.3f;
            void Part(float x0, float y0, float x1, float y1) => Box(x + x0 * s, top - 3.4f + y0, a, x + x1 * s, top - 3.4f + y1, b, white);
            Part(-0.75f, 0.45f, -0.3f, 2.95f);
            Part(-0.3f, 2.5f, 0.55f, 2.95f);
            Part(-0.3f, 1.3f, 0.55f, 1.75f);
            Part(0.4f, 1.5f, 0.85f, 2.75f);
        }
    }

    /// <summary>The barrier and the pay booth at the way in and out.</summary>
    private static void ParkingGate(float z)
    {
        Box(-1.1f, 0, z - 1.6f, 1.1f, 0.2f, z + 1.6f, Conc);
        Box(-0.7f, 0.2f, z - 0.9f, 0.7f, 2.5f, z + 0.9f, C(0xe9e6dc));
        Box(-0.74f, 1.1f, z - 0.6f, 0.74f, 2, z + 0.6f, C(0x9fc6d8, Gloss));
        Box(-1, 2.5f, z - 1.2f, 1, 2.7f, z + 1.2f, C(0x2456b8, Metal));
        foreach (var s in new[] { -1, 1 })
        {
            Box(s * 0.95f, 0, z - 0.15f, s * 1.2f, 1.1f, z + 0.15f, Yellow);
            for (var i = 0; i < 4; i++) Box(s * (1.2f + i * 0.9f), 0.95f, z - 0.05f, s * (2.1f + i * 0.9f), 1.07f, z + 0.05f, i % 2 == 0 ? Red : White);
        }
    }

    private static void CarPark()
    {
        Lot(23.6f, Asph, Conc);
        const float side = CarParkBays * BayWidth / 2;
        foreach (var (from, dir) in CarParkRows) ParkingRow(-side, from, CarParkBays, dir, 0);
        // a kerb where two rows meet nose to nose
        foreach (var z in new[] { -6.6f, 9.4f }) Box(-side, 0, z - 0.12f, side, 0.14f, z + 0.12f, Conc);
        // the lamps stand between the rows
        foreach (var x in new[] { -13.5f, 0, 13.5f })
            foreach (var z in new[] { -6.6f, 9.4f })
            {
                Box(x - 0.12f, 0, z - 0.12f, x + 0.12f, 6.6f, z + 0.12f, Steel);
                Box(x - 0.25f, 6.45f, z - 1.6f, x + 0.25f, 6.65f, z + 1.6f, LampCool, bottom: true);
                _g.Fan(V(x, 0.09f, z), 9f, 12, new Color(0.42f, 0.45f, 0.48f), Colors.Black, 1.2f, 0.8f);
            }
        // arrows on the way in and out
        foreach (var s in new[] { -1, 1 })
        {
            Box(s * 2.7f - 0.1f, 0.04f, 16.5f, s * 2.7f + 0.1f, 0.07f, 18.7f, Line);
            for (var i = 0; i < 3; i++) Box(s * 2.7f - 0.6f + i * 0.2f, 0.04f, (s > 0 ? 16.5f : 18.7f) - s * i * 0.25f, s * 2.7f + 0.6f - i * 0.2f, 0.07f, (s > 0 ? 16.5f : 18.7f) - s * (i + 1) * 0.25f, Line);
        }
        foreach (var s in new[] { -1, 1 })
        {
            Box(s * 6.2f, 0, 21.4f, s * 23, 0.3f, 23.2f, Soil);
            Box(s * 6.4f, 0.3f, 21.7f, s * 19.6f, 1.1f, 22.9f, C(0x4f8f45, Grass));
        }
        Tree(21.6f, 21.8f, 0.7f);
        ParkingGate(21.8f);
        ParkingSign(-21.2f, 22.2f, 8.4f);
    }

    /// <summary>Three storeys and the roof, open on all sides behind white fins, with a stair tower at the front.</summary>
    private static void ParkingGarage()
    {
        Lot(23.6f, C(0xb0ab9e, Concrete), Conc);
        const float side = GarageBays * BayWidth / 2, x0 = -side - 0.6f, x1 = side + 0.6f, z0 = -21.4f, z1 = 12.2f;
        var slab = C(0xcfcbc0, Concrete);
        var blue = C(0x2456b8, Metal);
        Rect(-6, 12, 6, 23.3f, 0.07f, Asph);
        for (var floor = 0; floor < GarageFloors; floor++)
        {
            var y = FloorAt(true, floor);
            if (floor > 0) Box(x0, y - 0.45f, z0, x1, y - 0.02f, z1, slab, bottom: true);
            Rect(x0 + 0.2f, z0 + 0.2f, x1 - 0.2f, z1 - 0.2f, y, C(0x74777a, Concrete));
            foreach (var (from, dir) in GarageRows)
                for (var i = 0; i <= GarageBays; i++) Box(-side + i * BayWidth - 0.05f, y, from, -side + i * BayWidth + 0.05f, y + 0.025f, from + dir * BayDepth, Line);
            // a low wall all round, with the way in left open on the ground
            const float wall = 0.95f;
            Box(x0, y, z0, x1, y + wall, z0 + 0.25f, slab);
            Box(x0, y, z0, x0 + 0.25f, y + wall, z1, slab);
            Box(x1 - 0.25f, y, z0, x1, y + wall, z1, slab);
            if (floor > 0) Box(x0, y, z1 - 0.25f, x1, y + wall, z1, slab);
            else foreach (var s in new[] { -1, 1 }) Box(s * 5.4f, y, z1 - 0.25f, s * x1, y + wall, z1, slab);
            if (floor > 0) Box(x0 - 0.05f, y - 0.45f, z1, x1 + 0.05f, y - 0.1f, z1 + 0.12f, blue);
            if (floor == GarageFloors - 1) break;
            foreach (var x in new[] { -13.5f, 0, 13.5f }) Box(x - 0.15f, y + FloorHeight - 0.62f, -13, x + 0.15f, y + FloorHeight - 0.5f, 4, LampCool, bottom: true);
            for (var i = 0; i <= 5; i++)
                foreach (var z in new[] { z0 + 0.3f, -10.1f, 0.9f, z1 - 0.8f }) Box(-side + i * 8.1f - 0.25f, y, z, -side + i * 8.1f + 0.25f, y + FloorHeight, z + 0.5f, slab);
        }
        // white fins on both sides
        var top = FloorAt(true, GarageFloors - 1) + 0.6f;
        for (var i = 0; i < 12; i++)
            foreach (var x in new[] { x0 - 0.35f, x1 + 0.05f }) Box(x, 3, z0 + 1.2f + i * 2.8f, x + 0.3f, top, z0 + 1.6f + i * 2.8f, White);
        // the roof has lamps of its own
        var roof = FloorAt(true, GarageFloors - 1);
        foreach (var x in new[] { -10f, 10f })
        {
            Box(x - 0.12f, roof, -4.7f, x + 0.12f, roof + 5, -4.5f, Steel);
            Box(x - 0.25f, roof + 4.9f, -6.2f, x + 0.25f, roof + 5.1f, -3, LampCool, bottom: true);
        }
        // the stairs, glass towards the street
        Box(15.4f, 0, 12.2f, 21, roof + 3.4f, 17.4f, C(0xe6e3da, Concrete));
        for (var i = 0; i < GarageFloors; i++) Box(16, 0.5f + i * FloorHeight, 17.4f, 20.4f, 3 + i * FloorHeight, 17.5f, C(0x9fc6d8, Gloss));
        Box(15.2f, roof + 3.4f, 12, 21.2f, roof + 3.8f, 17.6f, blue);
        foreach (var s in new[] { -1, 1 }) Box(s * 6.4f, 0, 20.6f, s * 22.8f, 0.7f, 22.9f, C(0x4f8f45, Grass));
        Tree(-12, 17, 0.9f);
        Tree(-19.5f, 16.5f, 0.8f);
        Tree(11, 17.5f, 0.75f);
        ParkingGate(18.6f);
        ParkingSign(-8.2f, 21.8f, 9.5f);
    }

    /// <summary>Three platforms side by side under one curved white roof, open all round, with coaches between them and a hall at the back.</summary>
    private static void CoachTerminal()
    {
        const uint coach = 0x1b6272;
        var petrol = C(coach, Metal);
        Lot(23.6f, C(0xb0ab9e, Concrete), Conc);
        Rect(-22.8f, -11, 22.8f, 23.3f, 0.06f, Asph);
        // --- the hall where people wait: glass to the platforms, a petrol band along its edge
        Box(-22, 0, -22, 22, 5.2f, -13, C(0xe6e3da, Concrete));
        Box(-22.4f, 5.2f, -22.4f, 22.4f, 5.9f, -12.2f, petrol);
        for (var i = 0; i < 11; i++) Box(-21.2f + i * 3.9f, 0.5f, -13, -17.9f + i * 3.9f, 4.4f, -12.9f, C(0x9fc6d8, Gloss));
        Rect(-22.8f, -12.9f, 22.8f, -10.6f, 0.1f, Paver);
        // --- three platforms, each with its columns, benches and a sign
        for (var i = 0; i < 3; i++)
        {
            var x = -14f + i * 14f;
            Box(x - 1.7f, 0, -10.6f, x + 1.7f, 0.3f, 17, Paver);
            Box(x - 1.75f, 0.3f, -10.6f, x - 1.5f, 0.34f, 17, Yellow);
            Box(x + 1.5f, 0.3f, -10.6f, x + 1.75f, 0.34f, 17, Yellow);
            foreach (var z in new[] { -7f, 3f, 13f })
            {
                Box(x - 0.25f, 0.3f, z - 0.25f, x + 0.25f, 7.4f, z + 0.25f, White);
                Box(x - 0.45f, 6.9f, z - 1.6f, x + 0.45f, 7.1f, z + 1.6f, LampCool, bottom: true);
            }
            foreach (var z in new[] { -2f, 8f }) Box(x - 0.4f, 0.75f, z - 1.8f, x + 0.4f, 0.9f, z + 1.8f, C(0x9a6b3f));
            Box(x - 1.1f, 4.2f, 16.2f, x + 1.1f, 6, 16.5f, As(C(coach), Sign));
            for (var n = 0; n <= i; n++) Box(x - 0.2f * i - 0.1f + n * 0.4f, 4.6f, 16.5f, x - 0.2f * i + 0.1f + n * 0.4f, 5.6f, 16.54f, As(C(0xffffff), Sign));
            _g.Fan(V(x, 0.36f, 3), 8f, 12, new Color(0.42f, 0.45f, 0.48f), Colors.Black, 1.2f, 0.8f);
        }
        // --- one roof over all three, a shallow wave from platform to platform
        const int steps = 24;
        float Wave(float x) => 7.6f + 1.1f * Mathf.Cos(x / 14f * Mathf.Tau);
        for (var i = 0; i < steps; i++)
        {
            float x0 = -21 + i * 42f / steps, x1 = -21 + (i + 1) * 42f / steps, y0 = Wave(x0), y1 = Wave(x1);
            // glass over the lanes, so the coaches show
            var sheet = Mathf.Abs(Mathf.PosMod((x0 + x1) / 2 + 7, 14) - 7) > 4.4f ? C(0xb9d6de, Gloss) : White;
            var n = new Vector3(y0 - y1, x1 - x0, 0).Normalized();
            _k.QuadAuto(V(x0, y0, 15.5f), V(x1, y1, 15.5f), V(x1, y1, -9.5f), V(x0, y0, -9.5f), n, sheet);
            _k.QuadAuto(V(x0, y0 - 0.35f, 15.5f), V(x1, y1 - 0.35f, 15.5f), V(x1, y1 - 0.35f, -9.5f), V(x0, y0 - 0.35f, -9.5f), -n, C(0xd9dcdc, Metal));
            _k.QuadAuto(V(x0, y0 - 0.35f, 15.5f), V(x1, y1 - 0.35f, 15.5f), V(x1, y1, 15.5f), V(x0, y0, 15.5f), Vector3.Back, petrol);
        }
        // --- coaches in two of the lanes, nose to the street
        Bus(-7, 9.5f, 90, coach);
        Bus(7, 4.5f, 90, coach);
        // --- a mast to be seen from afar
        Box(20.2f, 0, 19.6f, 20.8f, 12.5f, 20.2f, White);
        Box(18.6f, 8.8f, 19.5f, 22.4f, 12.4f, 20.3f, petrol);
        Box(19.2f, 9.7f, 20.3f, 21.8f, 11.6f, 20.36f, As(C(0xffffff), Sign));
        for (var i = 0; i < 3; i++) Box(19.4f + i * 0.8f, 10.6f, 20.36f, 20f + i * 0.8f, 11.3f, 20.4f, As(C(coach), Sign));
    }

    private static void FireStation()
    {
        var red = C(0xc23a2c, Brick);
        var trim = C(0xf0ece0);
        Lot(23.6f, Lawn, Conc);
        var apron = C(0xc2bdb0, Concrete);
        Rect(-18.5f, 4, 6, 23.3f, 0.06f, apron);
        Rect(6, 4, 22.6f, 12.4f, 0.07f, Asph);
        Rect(-22.6f, -22.6f, 22.6f, -12, 0.06f, C(0xb0ab9e, Concrete));
        // --- engine hall: three tall bays, the middle one open with an engine nosing out
        Box(-17.5f, 0, -12, 5, 7.8f, 4, red);
        Box(-17.65f, 0, -12.15f, 5.15f, 0.7f, 4.15f, C(0x8d8a80, Concrete));
        Box(-17.7f, 6.6f, -12.2f, 5.2f, 7.2f, 4.2f, trim);
        Parapet(-17.7f, -12.2f, 5.2f, 4.2f, 7.8f, 0.7f, 0.35f, trim);
        Rect(-17.3f, -11.8f, 4.8f, 3.8f, 7.85f, C(0x7d8288, Concrete));
        Box(-9.6f, 7.8f, 3.6f, -2.9f, 9.6f, 4.2f, trim);
        Box(-8.2f, 8.2f, 4.2f, -4.3f, 9.2f, 4.28f, As(C(0xd2362a), Sign));
        Box(-7.6f, 8.55f, 4.28f, -4.9f, 8.85f, 4.32f, As(C(0xffffff), Sign));
        const float dw = 5.6f, dh = 5.6f;
        for (var i = 0; i < 3; i++)
        {
            var x0 = -16.3f + i * 6.9f;
            if (i == 1)
            {
                Pane4(V(x0 - 0.2f, 0.05f, 4.05f), Vector3.Right, Vector3.Back, dw + 0.4f, dh + 0.25f, White);
                Pane4(V(x0, 0.05f, 4.1f), Vector3.Right, Vector3.Back, dw, dh, C(0x17191c));
                Box(x0, dh - 0.9f, 4.0f, x0 + dw, dh, 4.3f, C(0xd9412f, Metal));
            }
            else RollerDoor(x0, 4, dw, dh, C(0xd9412f, Metal));
            if (i < 2) Box(x0 + dw + 0.3f, 0, 4, x0 + dw + 1.0f, 6.6f, 4.25f, trim);
            for (var j = 0; j < 5; j++) _k.QuadAuto(V(x0 + 0.3f + j * 1.1f, 0.075f, 4.6f), V(x0 + 0.6f + j * 1.1f, 0.075f, 4.6f), V(x0 + 1.4f + j * 1.1f, 0.075f, 9f), V(x0 + 1.1f + j * 1.1f, 0.075f, 9f), Up, Yellow);
            Box(x0 + 0.5f + dw / 2 - 1f, dh + 0.5f, 4.2f, x0 + dw / 2 + 0.5f, dh + 0.7f, 4.5f, LampCool, bottom: true);
        }
        _g.Fan(V(-6.3f, 0.14f, 9f), 10f, 16, new Color(0.48f, 0.5f, 0.52f), Colors.Black, 1.4f, 0.7f);
        FireEngine(-6.6f, 6.4f, -90);
        Wins(-17.5f, -12, 5, 4, 2.2f, 1.4f, 3.0f, 3.2f, 8 | 2, trim, 0.6f);
        for (var i = 0; i < 3; i++) RoofVent(-14f + i * 7f, -5f, 7.9f, 0.6f);
        // siren on a post, aerial
        _k.Tube(V(1.5f, 7.85f, -9f), V(1.5f, 10.4f, -9f), 0.12f, 6, Steel);
        _k.Lathe(V(1.5f, 10.4f, -9f), new[] { (0.75f, 0f), (0.45f, 0.25f), (0.45f, 0.6f), (0.75f, 0.85f), (0.2f, 1.0f), (0f, 1.3f) }, 10, Yellow);
        _k.Tube(V(-15f, 7.85f, -9f), V(-15f, 12.5f, -9f), 0.05f, 4, Steel);

        // --- hose and drill tower
        var tw = C(0xeeebe2);
        Box(7, 0, -12, 11.4f, 19, -7.6f, tw);
        Box(6.9f, 0, -12.1f, 11.5f, 1.0f, -7.5f, C(0x8d8a80, Concrete));
        for (var i = 0; i < 4; i++)
        {
            var y = 4.6f + i * 3.8f;
            Box(6.92f, y - 0.9f, -12.08f, 11.48f, y - 0.5f, -7.52f, C(0xd2362a));
            Pane4(V(8.5f, y, -7.54f), Vector3.Right, Vector3.Back, 1.4f, 1.8f, Pane(0.4f));
            Pane4(V(11.46f, y, -10.5f), Vector3.Back, Vector3.Right, 1.4f, 1.8f, Pane(0.4f));
            Box(8.3f, y - 0.25f, -7.6f, 10.1f, y - 0.1f, -6.9f, Steel, bottom: true);
            Rail(V(8.3f, y - 0.1f, -6.95f), V(10.1f, y - 0.1f, -6.95f), Yellow, 0.9f);
        }
        foreach (var (cx, cz) in new[] { (7.2f, -11.8f), (11.2f, -11.8f), (7.2f, -7.8f), (11.2f, -7.8f) }) Box(cx - 0.2f, 19, cz - 0.2f, cx + 0.2f, 21.6f, cz + 0.2f, tw);
        Parapet(7, -12, 11.4f, -7.6f, 19, 1.0f, 0.15f, C(0xd2362a));
        _k.HipRoof(6.5f, -12.5f, 11.9f, -7.1f, 21.6f, 2.2f, C(0xa8382a, Roof));
        Box(9.05f, 23.8f, -9.95f, 9.35f, 24.2f, -9.65f, RedLight, bottom: true);
        uint[] hoses = { 0xe9d9a0, 0xd9c98a, 0xe9d9a0, 0xc23a2c };
        for (var i = 0; i < 4; i++) Box(6.9f, 6f, -11.4f + i * 0.9f, 6.97f, 18.6f, -10.9f + i * 0.9f, C(hoses[i]));

        // --- crew wing: two storeys, mess terrace on the roof
        var crew = C(0xf2e4c4);
        var t = Block(11.4f, -8, 21.6f, 4, 0, 2, 3.6f, crew, C(0xd2362a), C(0x7d8288, Concrete), sides: 1 | 4 | 2, pitch: 2.5f);
        Block(5, -7.6f, 11.4f, 4, 0, 2, 3.6f, crew, C(0xd2362a), C(0x7d8288, Concrete), sides: 1, pitch: 2.3f);
        Door(V(7.2f, 0.1f, 4), Vector3.Right, Vector3.Back, 1.6f, 2.5f, C(0xd2362a));
        AcUnit(14f, -5f, t + 0.04f);
        AcUnit(17f, -5f, t + 0.04f);
        Box(13f, t + 0.04f, 0f, 19.6f, t + 0.2f, 3f, Wood);
        Box(15f, t + 0.2f, 1f, 17.4f, t + 0.9f, 2f, Wood);
        _k.Tube(V(16.2f, t + 0.9f, 1.5f), V(16.2f, t + 2.6f, 1.5f), 0.05f, 4, Steel);
        _k.Lathe(V(16.2f, t + 2.3f, 1.5f), new[] { (1.5f, 0f), (0f, 0.6f) }, 8, C(0xd2362a, Gloss));

        // --- forecourt: command car, bays, flag, sign
        ServiceCar(10f, 8.4f, -90, 0xf4f4f0, C(0x3d86ff, Lamp), 0xd2362a);
        Car(15.6f, 8.6f, -90);
        for (var i = 0; i < 5; i++) Box(8.5f + i * 2.8f - 0.06f, 0.04f, 5.6f, 8.5f + i * 2.8f + 0.06f, 0.085f, 11f, Line);
        Flagpole(9.5f, 16f, 0xd2362a, 10f);
        Rect(6.2f, 12.6f, 22.6f, 23.2f, 0.065f, LawnLight);
        FlowerBed(15f, 17.5f, 1.3f, new uint[] { 0xe8455a, 0xf2c230, 0xfafafa }, 1.8f, 1);
        Tree(20.5f, 20.5f, 0.9f, 0);
        Tree(19.6f, 14.6f, 0.8f, 0);
        Tree(12f, 21.4f, 0.8f, 3);
        Bench(15f, 20.6f, 180);
        Rect(-22.6f, 4.2f, -18.6f, 23.2f, 0.065f, LawnLight);
        Tree(-21f, 8f, 0.85f, 2);
        Tree(-21f, 14f, 0.85f, 2);
        Tree(-21f, 20f, 0.85f, 2);
        // hydrants and a row of cones on the apron edge
        foreach (var hx in new[] { -18f, 5.4f })
        {
            _k.Tube(V(hx, 0, 12f), V(hx, 0.8f, 12f), 0.16f, 6, C(0xd2362a, Gloss));
            _k.Sphere(V(hx, 0.85f, 12f), 0.2f, 6, 4, C(0xd2362a, Gloss));
            Box(hx - 0.3f, 0.45f, 11.92f, hx + 0.3f, 0.6f, 12.08f, C(0xf2c230, Gloss));
        }

        // --- drill yard behind: practice block, tank, hose rack, cones
        Box(-21.6f, 0, -22, -15.6f, 6.4f, -17, C(0x6f7378, Concrete));
        Box(-21.6f, 6.4f, -22, -15.6f, 6.6f, -17, C(0x4a4d52, Concrete));
        foreach (var y in new[] { 1.2f, 4.2f })
            for (var i = 0; i < 2; i++)
            {
                Pane4(V(-20.6f + i * 2.8f, y, -16.96f), Vector3.Right, Vector3.Back, 1.4f, 1.6f, C(0x141516));
                Pane4(V(-20.7f + i * 2.8f, y + 1.6f, -16.95f), Vector3.Right, Vector3.Back, 1.6f, 0.7f, C(0x2a2622));
            }
        for (var i = 0; i < 2; i++)
        {
            Pane4(V(-20.6f + i * 2.8f, 4.2f, -22.04f), Vector3.Right, Vector3.Forward, 1.4f, 1.6f, C(0x141516));
            Pane4(V(-21.64f, 1.2f + i * 3f, -20.4f), Vector3.Back, Vector3.Left, 1.4f, 1.6f, C(0x141516));
        }
        Box(-21.7f, 3.0f, -22.1f, -15.5f, 3.2f, -16.9f, C(0x4a4d52, Concrete));
        Stair(V(-15.3f, 0.1f, -21.5f), V(-15.3f, 6.5f, -17.4f), 0.9f, Steel);
        Tank(-9.5f, -18.6f, 2.3f, 4.6f, C(0xecebe4), C(0xd2362a), false);
        Pipe(new[] { V(-7.2f, 0.6f, -18.6f), V(-4.5f, 0.6f, -18.6f), V(-4.5f, 0.6f, -13.4f) }, 0.2f, C(0xd2362a, Gloss), false);
        for (var i = 0; i < 2; i++) _k.Beam(V(0f, 0, -21.5f + i * 4f), V(0f, 2.4f, -21.5f + i * 4f), 0.14f, 0.14f, Steel);
        _k.Beam(V(0f, 2.4f, -21.5f), V(0f, 2.4f, -17.5f), 0.14f, 0.14f, Steel);
        for (var i = 0; i < 6; i++) Box(-0.2f, 0.5f, -21.2f + i * 0.6f, 0.2f, 2.35f, -20.9f + i * 0.6f, C(hoses[i % 4]), bottom: true);
        for (var i = 0; i < 6; i++) _k.Lathe(V(5f + i * 2.4f, 0.06f, -15.6f - (i % 2) * 3f), new[] { (0.28f, 0f), (0.28f, 0.06f), (0.16f, 0.06f), (0.04f, 0.7f) }, 6, C(0xf07a1e, Gloss));
        Van(15.5f, -20.4f, 180, C(0xd2362a, Gloss), C(0xf2c230, Gloss), C(0x3d86ff, Lamp), 6f, 2.6f);
        var fc = C(0x7a2f26, Metal);
        Fence(-23.3f, -23.3f, 23.3f, -23.3f, fc);
        Fence(-23.3f, -23.3f, -23.3f, 4f, fc);
        Fence(23.3f, -23.3f, 23.3f, 4f, fc);
        Fence(-23.3f, 4f, -17.6f, 4f, fc);
        Floodlight(-22.4f, -13f, -45, 10);
        Floodlight(22.4f, -14f, 200, 10);
        StreetLamp(-18.3f, 18f, 0);
        StreetLamp(6.2f, 20f, 180);
    }

    // ---------------------------------------------------------------- 13. clinic (48 m)

    /// <summary>A plain cross on a white board, lit from within; faces along n.</summary>
    private static void CrossSign(Vector3 c, Vector3 n, float size, uint paint)
    {
        var side = n.Cross(Up).Normalized();
        var board = As(C(0xffffff), Sign);
        var col = As(C(paint), Sign);
        var h = size / 2;
        _k.Beam(c - side * h, c + side * h, 0.16f, size, board);
        foreach (var s in new[] { 1f, -1f })
        {
            _k.Beam(c + n * s * 0.1f - side * h * 0.72f, c + n * s * 0.1f + side * h * 0.72f, 0.06f, size * 0.24f, col);
            _k.Beam(c + n * s * 0.1f - side * h * 0.24f, c + n * s * 0.1f + side * h * 0.24f, 0.06f, size * 0.72f, col);
        }
    }

    private static void Clinic()
    {
        var teal = C(0x2fb3a0);
        var white = C(0xf5f6f2);
        const uint cross = 0x1faa59;
        Lot(23.6f, Lawn, Conc);
        var pave = C(0xd6ccb6, Concrete);
        Rect(-12.4f, 3, 10.4f, 11, 0.07f, Asph);
        Rect(-12.4f, 11, -8f, 23.3f, 0.07f, Asph);
        Rect(6f, 11, 10.4f, 23.3f, 0.07f, Asph);
        Rect(10.4f, 3, 22.6f, 23.3f, 0.07f, Asph);
        Rect(-8f, 11, 6f, 23.3f, 0.065f, LawnLight);
        Rect(-16.4f, 1, -12.4f, 5, 0.06f, pave);
        Rect(-16.4f, -22.6f, 22.6f, -17.2f, 0.07f, Asph);
        Rect(12, -17.2f, 22.6f, 3, 0.06f, pave);

        // --- main building: two bright storeys with teal bands, glazed lobby
        var top = Block(-16, -17, 12, 1, 0, 2, 4.0f, white, teal, C(0x7d8288, Concrete), pitch: 2.8f, ww: 1.8f, wh: 2.0f);
        Box(-16.1f, 0, -17.1f, 12.1f, 0.9f, 1.1f, C(0x2fb3a0, Concrete));
        Box(-5.5f, 0, 1, 3.5f, top + 1.2f, 3.2f, C(0x8fd0cf, Curtain));
        Box(-5.8f, top + 1.2f, 0.8f, 3.8f, top + 1.6f, 3.4f, white);
        foreach (var x in new[] { -5.5f, 3.5f }) Box(x - 0.2f, 0, 3.0f, x + 0.2f, top + 1.2f, 3.4f, teal);
        Pane4(V(-2.4f, 0.05f, 3.22f), Vector3.Right, Vector3.Back, 2.8f, 2.7f, white);
        Pane4(V(-2.2f, 0.05f, 3.27f), Vector3.Right, Vector3.Back, 2.4f, 2.5f, C(0x5fa6b0, Curtain));
        // --- ambulance bay: canopy on four columns, lit from below
        Box(-9f, 4.0f, 3.2f, 7f, 4.5f, 10.6f, white);
        Box(-9.1f, 4.1f, 10.5f, 7.1f, 4.4f, 10.7f, teal);
        Box(-9.1f, 4.1f, 3.2f, -9f, 4.4f, 10.6f, teal);
        Box(7f, 4.1f, 3.2f, 7.1f, 4.4f, 10.6f, teal);
        foreach (var (cx, cz) in new[] { (-8.4f, 10f), (6.4f, 10f), (-8.4f, 3.8f), (6.4f, 3.8f) }) _k.Tube(V(cx, 0, cz), V(cx, 4.0f, cz), 0.22f, 8, teal);
        for (var i = 0; i < 4; i++) Box(-7f + i * 4f, 3.9f, 6.4f, -5.6f + i * 4f, 4.0f, 7.2f, LampCool, bottom: true);
        _g.Fan(V(-1f, 0.14f, 7f), 8f, 16, new Color(0.5f, 0.55f, 0.58f), Colors.Black, 1.3f, 0.7f);
        Van(-10.4f, 6.4f, 180, C(0xf6f6f2, Gloss), C(cross, Gloss), C(0x3d86ff, Lamp), 6f, 2.7f);
        Van(8.2f, 14.6f, 90, C(0xf6f6f2, Gloss), C(cross, Gloss), C(0x3d86ff, Lamp), 6f, 2.7f);
        for (var i = 0; i < 4; i++) Rect(-4f + i * 0.9f, 3.6f, -3.6f + i * 0.9f, 10.4f, 0.09f, Line);
        // --- the cross: on the roof edge and on a pylon by the street
        _k.Beam(V(-2.2f, top + 1.6f, 2.2f), V(-2.2f, top + 2.4f, 2.2f), 0.14f, 0.14f, Steel);
        _k.Beam(V(0.2f, top + 1.6f, 2.2f), V(0.2f, top + 2.4f, 2.2f), 0.14f, 0.14f, Steel);
        CrossSign(V(-1f, top + 4.2f, 2.2f), Vector3.Back, 3.6f, cross);
        Box(-1.5f, 0, 20.4f, -0.5f, 3.4f, 20.9f, white);
        CrossSign(V(-1f, 4.6f, 20.65f), Vector3.Back, 2.2f, cross);
        // --- rooftop plant
        Box(-14f, top, -15f, -9.5f, top + 2.6f, -11f, C(0xe6e4dc));
        Box(-14.2f, top + 2.6f, -15.2f, -9.3f, top + 2.85f, -10.8f, teal);
        Box(2f, top + 0.3f, -14.5f, 9f, top + 2.2f, -10.5f, C(0xb9bcc0, Metal));
        for (var i = 0; i < 3; i++) _k.Disc(V(3.3f + i * 2.2f, top + 2.22f, -12.5f), 0.85f, 12, C(0x30353b));
        Box(1.8f, top, -14.7f, 9.2f, top + 0.3f, -10.3f, DarkSteel);
        AcUnit(-6f, -13f, top + 0.04f);
        AcUnit(-3f, -13f, top + 0.04f);
        AcUnit(-6f, -9.6f, top + 0.04f, 90);
        _k.Tube(V(5f, top + 1.2f, -6.5f), V(9.5f, top + 1.2f, -6.5f), 1.0f, 12, C(0xe6e4dc, Gloss));
        Box(5.6f, top, -7.2f, 6f, top + 0.5f, -5.8f, Steel);
        Box(8.5f, top, -7.2f, 8.9f, top + 0.5f, -5.8f, Steel);
        SolarRow(-14.5f, -8f, -8.5f, top + 0.03f, 4);
        RoofVent(0f, -4f, top + 0.04f);
        RoofVent(-9f, -3f, top + 0.04f);

        // --- pharmacy wing with a striped awning
        Block(12, -15, 21.5f, -4, 0, 1, 4.4f, C(0xe9f3ee), teal, C(0x7d8288, Concrete), sides: 4 | 2, pitch: 2.6f);
        Pane4(V(13f, 0.6f, -3.94f), Vector3.Right, Vector3.Back, 7.5f, 2.6f, C(0x8fd0cf, Curtain));
        for (var i = 0; i < 8; i++) _k.QuadAuto(V(12.6f + i * 1.05f, 3.6f, -4f), V(13.65f + i * 1.05f, 3.6f, -4f), V(13.65f + i * 1.05f, 3.0f, -2.4f), V(12.6f + i * 1.05f, 3.0f, -2.4f), Up, i % 2 == 0 ? C(0x2fb3a0, Gloss) : C(0xf5f6f2, Gloss));
        CrossSign(V(21.7f, 3.2f, -9.5f), Vector3.Right, 1.6f, cross);
        Bench(15f, 0.4f, 180);
        Planter(19.6f, -1.6f);
        Planter(13.2f, -1.2f);

        // --- service yard: oxygen tank, generator, bins, staff cars
        _k.Lathe(V(-13.5f, 0, -20.2f), new[] { (1.3f, 0f), (1.3f, 0.3f), (1.0f, 0.3f), (1.0f, 5.2f), (0.6f, 5.9f), (0f, 6.0f) }, 12, C(0xf4f6f6, Gloss), new[] { Conc, Conc, C(0xf4f6f6, Gloss), C(0xf4f6f6, Gloss), C(0xf4f6f6, Gloss) });
        _k.Lathe(V(-13.5f, 0, -20.2f), new[] { (1.02f, 3.4f), (1.02f, 4.0f) }, 12, C(cross));
        Fence(-15.6f, -22.2f, -15.6f, -18.2f, Yellow, 1.6f, false);
        Fence(-15.6f, -18.2f, -11.4f, -18.2f, Yellow, 1.6f, false);
        Box(-9.5f, 0, -22f, -5.5f, 2.2f, -19.6f, C(0x5d6b63, Metal));
        Box(-9.3f, 2.2f, -21f, -8.7f, 3.4f, -20.4f, DarkSteel);
        for (var i = 0; i < 3; i++) Box(-3.6f + i * 1.5f, 0, -22f, -2.4f + i * 1.5f, 1.3f, -20.9f, C(i == 1 ? 0xf2c230u : 0x3a9a7au, Gloss));
        Car(6f, -20f, 0);
        Car(12f, -20f, 180);
        Car(18f, -19.8f, 0);

        // --- visitors' parking, garden with benches and a little fountain
        for (var i = 0; i < 7; i++)
        {
            var z = 4f + i * 2.75f;
            Box(17.4f, 0.04f, z - 0.06f, 22.4f, 0.085f, z + 0.06f, Line);
            if (i < 6 && R(0, 1) < 0.65f) Car(19.9f, z + 1.37f, 0);
        }
        Rect(18.4f, 4.2f, 21.6f, 6.6f, 0.085f, C(0x3d86ff, Asphalt));
        var gravel = C(0xe0cc9c, Dirt);
        _k.Strip(new[] { new Vector2(-12.4f, 3f), new Vector2(-15f, 6f), new Vector2(-17.5f, 10f), new Vector2(-17.5f, 14f) }, 1.6f, 0.07f, gravel);
        _k.Disc(V(-17.5f, 0.075f, 14.2f), 3.4f, 20, pave);
        Fountain(-17.5f, 14.2f, 1.4f);
        Bench(-14.6f, 14.2f, -90, 0x2fb3a0);
        Bench(-17.5f, 17.3f, 180, 0x2fb3a0);
        Bench(-20.4f, 14.2f, 90, 0x2fb3a0);
        FlowerBed(-20.5f, 7.6f, 1.2f, new uint[] { 0xfafafa, 0xf08ab0, 0x8f6fd6 }, 1, 1.5f);
        FlowerBed(-13f, 20.6f, 1.2f, new uint[] { 0xf2c230, 0xfafafa, 0xe8455a }, 1.6f, 1);
        FlowerBed(-1f, 14.5f, 1.3f, Blooms, 2.2f, 1);
        foreach (var (tx, tz, ty) in new[] { (-21.4f, 20.6f, 0), (-14f, 9.4f, 3), (-21.6f, 2f, 0), (-5.6f, 18.6f, 3), (3.6f, 18.6f, 0), (-20.6f, -6f, 2), (-20.6f, -12f, 2), (-20.6f, -18f, 2), (-18.4f, 21.6f, 4), (-9.6f, 21.6f, 4) })
            Tree(tx, tz, R(0.75f, 0.95f), ty);
        Hedge(-22.6f, 22.4f, -13.2f, 22.4f, 0.9f, 0.9f);
        Hedge(-22.6f, 2f, -22.6f, 22.4f, 0.9f, 0.9f);
        Hedge(-7.2f, 22.4f, 5.2f, 22.4f, 0.7f, 0.8f);
        var fc = C(0x2f8f80, Metal);
        Fence(-23.3f, -23.3f, 23.3f, -23.3f, fc, 1.8f);
        Fence(-23.3f, -23.3f, -23.3f, 1f, fc, 1.8f);
        Fence(23.3f, -23.3f, 23.3f, 2f, fc, 1.8f);
        StreetLamp(-12.8f, 16f, 0, 6f, true);
        StreetLamp(10.8f, 16f, 180, 6f, true);
        StreetLamp(17f, -17.6f, 90, 6f, true);
        GlobeLamp(-15f, 10.6f);
        GlobeLamp(-20.6f, 17.6f);
    }

    // ---------------------------------------------------------------- fairground and playground kit

    private static readonly uint[] Candy = { 0xe8455a, 0xf2b61e, 0x2f8fd0, 0x3fae6a, 0xf08a3c, 0x9a6fd6, 0x22b3a6, 0xf07aa8 };

    /// <summary>Ground-glow tint for a coloured lamp.</summary>
    private static Color GlowTint(uint hex, float f = 0.6f) =>
        new((((hex >> 16) & 255) / 255f * 0.75f + 0.25f) * f, (((hex >> 8) & 255) / 255f * 0.75f + 0.25f) * f, ((hex & 255) / 255f * 0.75f + 0.25f) * f);

    /// <summary>Repaint a round shape added since <paramref name="from"/> in wedges about the vertical through c (tent and canopy stripes).</summary>
    private static void Wedges(int from, Vector3 c, int sides, Color[] cols, float phase = 0)
    {
        for (var i = from; i + 2 < _k.V.Count; i += 3)
        {
            var m = (_k.V[i] + _k.V[i + 1] + _k.V[i + 2]) / 3 - c;
            var s = Mathf.PosMod(Mathf.FloorToInt((Mathf.Atan2(m.Z, m.X) - phase) / Mathf.Tau * sides), sides);
            _k.C[i] = _k.C[i + 1] = _k.C[i + 2] = cols[s % cols.Length];
        }
    }

    private static void Bulb(Vector3 p, Color c, float s = 0.2f) => _k.Box(p - new Vector3(s, s, s), p + new Vector3(s, s, s), c);

    /// <summary>A sagging wire of coloured bulbs between two points.</summary>
    private static void StringLights(Vector3 a, Vector3 b, int n, float sag, int first = 0)
    {
        Vector3 P(float t) => a.Lerp(b, t) - Up * (sag * 4 * t * (1 - t));
        const int segs = 4;
        for (var i = 0; i < segs; i++) _k.Beam(P(i / (float)segs), P((i + 1) / (float)segs), 0.05f, 0.05f, Tyre);
        for (var i = 0; i < n; i++) Bulb(P((i + 0.5f) / n) - Up * 0.18f, C(Candy[(first + i) % Candy.Length], Lamp), 0.17f);
    }

    /// <summary>A sagging line of little pennants between two points.</summary>
    private static void Bunting(Vector3 a, Vector3 b, int n, float sag, float drop = 0.85f)
    {
        Vector3 P(float t) => a.Lerp(b, t) - Up * (sag * 4 * t * (1 - t));
        var side = (b - a).Cross(Up).Normalized();
        for (var i = 0; i < n; i++)
        {
            Vector3 p = P(i / (float)n), q = P((i + 1) / (float)n), tip = (p + q) / 2 - Up * drop;
            var c = C(Candy[i % Candy.Length], Gloss);
            _k.Tri(p, q, tip, side, c);
            _k.Tri(p, q, tip, -side, c);
        }
        for (var i = 0; i < 4; i++) _k.Beam(P(i / 4f), P((i + 1) / 4f), 0.05f, 0.05f, White);
    }

    /// <summary>Fairground lamp: a coloured glowing globe on a white post.</summary>
    private static void FunLamp(float x, float z, uint paint, float h = 4.2f)
    {
        _k.Tube(V(x, 0, z), V(x, h, z), 0.11f, 5, White, 0.08f, false);
        _k.Tube(V(x, 0, z), V(x, 0.55f, z), 0.22f, 5, C(paint, Gloss));
        _k.Sphere(V(x, h + 0.36f, z), 0.46f, 6, 4, C(paint, Lamp));
        _g.Fan(V(x, 0.14f, z), 6.5f, 10, GlowTint(paint), Colors.Black);
    }

    /// <summary>Low fence of coloured pickets along an axis-aligned line.</summary>
    private static void Pickets(float ax, float az, float bx, float bz, uint[] cols, float h = 0.95f)
    {
        Vector3 a = V(ax, 0, az), b = V(bx, 0, bz);
        var len = (b - a).Length();
        var n = Mathf.Max(1, Mathf.RoundToInt(len / 0.62f));
        var d = (b - a) / len;
        var alongX = Mathf.Abs(d.X) > Mathf.Abs(d.Z);
        float wx = alongX ? 0.2f : 0.05f, wz = alongX ? 0.05f : 0.2f;
        for (var i = 0; i < n; i++)
        {
            var p = a + d * ((i + 0.5f) * len / n);
            Box(p.X - wx, 0.1f, p.Z - wz, p.X + wx, h, p.Z + wz, C(cols[i % cols.Length], Gloss));
        }
        _k.Beam(a + Up * (h * 0.78f), b + Up * (h * 0.78f), 0.07f, 0.09f, White);
        _k.Beam(a + Up * (h * 0.34f), b + Up * (h * 0.34f), 0.07f, 0.09f, White);
    }

    private static void SpringRider(float x, float z, float yaw, uint paint)
    {
        var m = _k.Mark();
        var c = C(paint, Gloss);
        _k.Lathe(V(0, 0, 0), new[] { (0.16f, 0f), (0.24f, 0.12f), (0.14f, 0.24f), (0.24f, 0.36f), (0.14f, 0.5f) }, 6, DarkSteel);
        _k.Sphere(V(0, 0.78f, 0), 0.36f, 7, 4, c, 0.9f, 1.9f, 0.9f);
        _k.Sphere(V(0.66f, 1.08f, 0), 0.26f, 6, 4, c);
        _k.Tube(V(0.32f, 1.16f, -0.36f), V(0.32f, 1.16f, 0.36f), 0.045f, 4, Yellow);
        Box(-0.3f, 1.06f, -0.2f, 0.12f, 1.14f, 0.2f, C(0x2b2f36, Gloss), bottom: true);
        _k.Place(m, V(x, 0, z), yaw);
    }

    private static void Pergola(float x, float z, float yaw)
    {
        var m = _k.Mark();
        var w = C(0xf4f1e8);
        foreach (var (px, pz) in new[] { (-2f, -1.3f), (2f, -1.3f), (-2f, 1.3f), (2f, 1.3f) }) Box(px - 0.11f, 0, pz - 0.11f, px + 0.11f, 2.6f, pz + 0.11f, w);
        _k.Beam(V(-2.5f, 2.68f, -1.3f), V(2.5f, 2.68f, -1.3f), 0.14f, 0.2f, w);
        _k.Beam(V(-2.5f, 2.68f, 1.3f), V(2.5f, 2.68f, 1.3f), 0.14f, 0.2f, w);
        for (var i = 0; i < 9; i++)
            _k.Beam(V(-2.2f + i * 0.55f, 2.86f, -1.8f), V(-2.2f + i * 0.55f, 2.86f, 1.8f), 0.12f, 0.14f, C(i % 2 == 0 ? 0xf2b61eu : 0x2f8fd0u, Gloss));
        _k.Place(m, V(x, 0, z), yaw);
    }

    /// <summary>One tower of the climbing frame: four posts, a deck, an optional roof.</summary>
    private static void PlayTower(float x, float z, float deck, float top, uint roof, Color post)
    {
        foreach (var (px, pz) in new[] { (-0.95f, -0.95f), (0.95f, -0.95f), (-0.95f, 0.95f), (0.95f, 0.95f) })
            _k.Tube(V(x + px, 0, z + pz), V(x + px, top, z + pz), 0.1f, 5, post, caps: false);
        Box(x - 1.05f, deck - 0.14f, z - 1.05f, x + 1.05f, deck, z + 1.05f, C(0xf0c23a, Gloss), bottom: true);
        if (roof == 0) return;
        _k.HipRoof(x - 1.45f, z - 1.45f, x + 1.45f, z + 1.45f, top, 1.3f, C(roof, Gloss));
        Rect(x - 1.45f, z - 1.45f, x + 1.45f, z + 1.45f, top + 0.01f, Mul(C(roof, Gloss), 0.6f));
    }

    private static void SlideChute(Vector3 a, Vector3 b, uint bed, uint side, float w = 0.9f)
    {
        _k.Beam(a, b, w, 0.1f, C(bed, Gloss));
        var s = (b - a).Cross(Up).Normalized() * (w / 2 + 0.04f);
        _k.Beam(a + s + Up * 0.18f, b + s + Up * 0.18f, 0.08f, 0.36f, C(side, Gloss));
        _k.Beam(a - s + Up * 0.18f, b - s + Up * 0.18f, 0.08f, 0.36f, C(side, Gloss));
    }

    /// <summary>Climbing frame: three towers at different heights, a bridge, two chutes, a tube slide, a net and a pole.</summary>
    private static void PlayFort(float x, float z, float yaw)
    {
        var m = _k.Mark();
        var post = C(0x2f6fb8, Gloss);
        var red = C(0xd94a3a, Gloss);
        PlayTower(-2.4f, -0.4f, 1.8f, 3.7f, 0xd94a3a, post);
        PlayTower(1.8f, -0.6f, 2.7f, 4.7f, 0x22a8a0, C(0xe9762b, Gloss));
        PlayTower(-2.4f, 3.0f, 1.1f, 2.1f, 0, C(0x3fae6a, Gloss));
        // bridge between the roofed towers
        Vector3 b0 = V(-1.35f, 1.75f, -0.45f), b1 = V(0.75f, 2.63f, -0.55f);
        _k.Beam(b0, b1, 1.2f, 0.12f, Wood);
        Rail(b0 + V(0, 0, 0.6f), b1 + V(0, 0, 0.6f), red, 0.85f);
        Rail(b0 - V(0, 0, 0.6f), b1 - V(0, 0, 0.6f), red, 0.85f);
        // link up from the low tower, ramp to it, its chute
        Vector3 l0 = V(-2.4f, 1.05f, 1.95f), l1 = V(-2.4f, 1.73f, 0.65f);
        _k.Beam(l0, l1, 1.0f, 0.1f, Wood);
        Rail(l0 + V(0.5f, 0, 0), l1 + V(0.5f, 0, 0), post, 0.8f);
        Rail(l0 - V(0.5f, 0, 0), l1 - V(0.5f, 0, 0), post, 0.8f);
        _k.Beam(V(-1.35f, 1.02f, 3.0f), V(-0.1f, 0.02f, 3.0f), 0.9f, 0.08f, C(0x3fae6a, Gloss));
        for (var i = 0; i < 4; i++) Box(-1.2f + i * 0.3f, 0.92f - i * 0.24f, 2.6f, -1.12f + i * 0.3f, 1.0f - i * 0.24f, 3.4f, Yellow);
        Rail(V(-3.35f, 1.1f, 2.05f), V(-3.35f, 1.1f, 3.95f), C(0x3fae6a, Gloss), 0.8f);
        SlideChute(V(-2.4f, 1.05f, 4.05f), V(-2.4f, 0.2f, 6.0f), 0x2f8fd0, 0xf2b61e);
        // long chute from the red tower
        SlideChute(V(-3.45f, 1.75f, -0.4f), V(-6.5f, 0.25f, -0.4f), 0xf0c23a, 0xd94a3a);
        Box(-7.1f, 0.14f, -0.85f, -6.5f, 0.3f, 0.05f, C(0xf0c23a, Gloss));
        Box(-3.35f, 1.8f, -1.45f, -1.45f, 2.75f, -1.37f, C(0x2f8fd0, Gloss), bottom: true);
        // tube slide curling down from the tall tower
        var tube = C(0x3fae6a, Gloss);
        var pts = new[] { V(2.85f, 2.95f, -0.6f), V(4.3f, 2.35f, -0.6f), V(5.3f, 1.55f, 0.2f), V(5.7f, 0.9f, 1.5f), V(5.6f, 0.62f, 2.7f) };
        for (var i = 0; i + 1 < pts.Length; i++)
        {
            _k.Tube(pts[i], pts[i + 1], 0.52f, 8, i % 2 == 0 ? tube : C(0xf2b61e, Gloss));
            if (i > 0) _k.Sphere(pts[i], 0.54f, 8, 4, tube);
        }
        Box(1.75f, 2.7f, -1.65f, 2.85f, 3.9f, -1.57f, C(0xf08a3c, Gloss), bottom: true);
        Box(2.77f, 2.7f, 0.1f, 2.85f, 3.9f, 0.45f, C(0xf08a3c, Gloss), bottom: true);
        // climbing net behind, sliding pole in front
        foreach (var sx in new[] { 1.0f, 1.75f })
            _k.Tube(V(sx, 2.65f, -1.65f), V(sx, 0, -3.3f), 0.06f, 4, red, caps: false);
        _k.Tube(V(0.85f, 2.65f, -1.65f), V(0.85f, 0, -3.3f), 0.07f, 4, red, caps: false);
        _k.Tube(V(2.6f, 2.65f, -1.65f), V(2.6f, 0, -3.3f), 0.07f, 4, red, caps: false);
        for (var i = 1; i < 7; i++)
        {
            var f = i / 7f;
            _k.Tube(V(0.85f, 2.65f * (1 - f), -1.65f - 1.65f * f), V(2.6f, 2.65f * (1 - f), -1.65f - 1.65f * f), 0.05f, 4, Yellow, caps: false);
        }
        _k.Tube(V(1.8f, 0, 1.3f), V(1.8f, 4.3f, 1.3f), 0.07f, 5, C(0xc9ced2, Metal));
        _k.Beam(V(1.8f, 4.2f, 0.35f), V(1.8f, 4.2f, 1.35f), 0.07f, 0.07f, C(0xc9ced2, Metal));
        _k.Place(m, V(x, 0, z), yaw);
    }

    // ---------------------------------------------------------------- 14. playground (24 m)

    private static void Playground()
    {
        Lot(11.6f, Lawn, C(0xa9a294, Concrete));
        Rect(-10.2f, -10.2f, 10.2f, 10.2f, 0.06f, C(0xd9694a, Asphalt));
        _k.Disc(V(-1.2f, 0.075f, -3.7f), 6.3f, 24, C(0x4f9fd0, Asphalt), 1.25f, 0.82f);
        _k.Disc(V(7.4f, 0.075f, -1.0f), 2.3f, 16, C(0xf0c23a, Asphalt));
        _k.Disc(V(1.2f, 0.075f, 5.9f), 2.9f, 18, C(0x58b368, Asphalt), 1.15f, 0.85f);
        _k.Disc(V(-7.6f, 0.09f, -8.0f), 2.1f, 14, C(0xf0c23a, Asphalt));
        Rect(-1.3f, 8.3f, 1.3f, 11.5f, 0.08f, Paver);
        for (var i = 0; i < 6; i++) Rect(-3.9f + (i % 2) * 0.8f, 3.2f + i * 0.8f, -3.1f + (i % 2) * 0.8f, 4.0f + i * 0.8f, 0.085f, C(Candy[i], Asphalt));

        PlayFort(-0.6f, -4.3f, 0);
        SwingSet(7.2f, -7.9f, 0);
        ClimbDome(-7.6f, -8.0f, 1.6f);
        Carousel(7.4f, -1.0f);
        SeeSaw(-8.0f, 0.6f, 80);
        SpringRider(0.0f, 5.0f, 200, 0xe8455a);
        SpringRider(2.4f, 5.4f, -30, 0x2f8fd0);
        SpringRider(1.1f, 7.1f, 80, 0xf2b61e);

        // sand pit with a timber rim, a mound, a bucket and a spade
        _k.Lathe(V(6.3f, 0, 5.4f), new[] { (2.95f, 0f), (2.95f, 0.36f), (2.55f, 0.36f), (2.55f, 0.2f) }, 16, Wood);
        _k.Disc(V(6.3f, 0.22f, 5.4f), 2.55f, 16, Sand);
        _k.Lathe(V(5.6f, 0.2f, 4.7f), new[] { (0.8f, 0f), (0.45f, 0.3f), (0f, 0.42f) }, 8, Sand);
        _k.Lathe(V(7.2f, 0.22f, 6.1f), new[] { (0.16f, 0f), (0.24f, 0.32f) }, 6, C(0xe8455a, Gloss), capTop: true);
        _k.Lathe(V(6.9f, 0.22f, 4.4f), new[] { (0.2f, 0f), (0.16f, 0.28f) }, 6, C(0x2f8fd0, Gloss), capTop: true);
        _k.Beam(V(7.6f, 0.26f, 5.2f), V(8.1f, 0.5f, 4.9f), 0.12f, 0.05f, Yellow);

        // pergola with a picnic table, benches, bin
        Pergola(-6.6f, 6.3f, 0);
        PicnicTable(-6.6f, 6.3f, 0);
        _k.Lathe(V(-8.7f, 0, 7.7f), new[] { (0.5f, 0f), (0.7f, 1.2f), (0.9f, 2.6f), (0.5f, 3.3f), (0f, 3.5f) }, 7, C(0x4c9645, Leaf));
        Bench(-3.6f, 9.6f, 180, 0x2f8fd0);
        Bench(4.4f, 9.6f, 180, 0xe8455a);
        Bench(9.6f, 1.6f, -90, 0x3fae6a);
        Bench(-9.6f, -4.4f, 90, 0xf2b61e);
        Box(2.3f, 0, 9.3f, 2.8f, 0.9f, 9.8f, C(0x3a7a5a, Gloss));

        // picket fence in mixed colours, rainbow arch over the gate
        uint[] pk = { 0xe8455a, 0xf2b61e, 0x3fae6a, 0x2f8fd0, 0xf6f3ea };
        const float f = 10.75f;
        Pickets(-f, -f, f, -f, pk);
        Pickets(-f, -f, -f, f, pk);
        Pickets(f, -f, f, f, pk);
        Pickets(-f, f, -2.2f, f, pk);
        Pickets(2.2f, f, f, f, pk);
        foreach (var gx in new[] { -1.8f, 1.8f })
        {
            Box(gx - 0.4f, 0, f - 0.3f, gx + 0.4f, 1.25f, f + 0.3f, C(0xf6f3ea));
            _g.Fan(V(gx, 0.14f, f), 3.5f, 10, new Color(0.5f, 0.4f, 0.24f), Colors.Black);
        }
        uint[] bow = { 0x2f8fd0, 0xf2b61e, 0xe8455a };
        for (var k = 0; k < 3; k++)
            for (var i = 0; i < 9; i++)
            {
                var rr = 1.5f + k * 0.26f;
                Vector3 A(int j) => V(Mathf.Cos(Mathf.Pi * j / 9) * rr, 1.25f + Mathf.Sin(Mathf.Pi * j / 9) * rr, f);
                _k.Tube(A(i), A(i + 1), 0.13f, 5, C(bow[k], k == 1 ? Lamp : Gloss), caps: false);
            }

        Tree(9.2f, 9.1f, 0.62f, 0);
        Tree(-9.2f, 9.6f, 0.6f, 3);
        Tree(9.4f, -3.9f, 0.6f, 0);
        Tree(-9.5f, -1.6f, 0.55f, 4);
        Tree(9.6f, 6.6f, 0.5f, 4);
        Tree(3.4f, -9.6f, 0.5f, 4);
        Tree(-4.2f, -9.7f, 0.5f, 4);
        GlobeLamp(-2.4f, 9.4f, 3.2f);
        GlobeLamp(9.7f, -9.7f, 3.2f);
        GlobeLamp(-9.7f, 3.4f, 3.2f);
        GlobeLamp(3.9f, 1.6f, 3.2f);
    }

    // ---------------------------------------------------------------- 16. sports park (48 m)

    /// <summary>Football goal; the mouth looks along dir (+1 = +X).</summary>
    private static void Goal(float x, float z, float dir)
    {
        var w = C(0xf4f4f0, Gloss);
        var net = C(0xdfe5e8);
        var bx = x - dir * 1.1f;
        foreach (var s in new[] { -1.7f, 1.7f })
        {
            _k.Tube(V(x, 0, z + s), V(x, 1.5f, z + s), 0.07f, 5, w);
            _k.Beam(V(x, 1.5f, z + s), V(bx, 0.06f, z + s), 0.05f, 0.05f, w);
        }
        _k.Tube(V(x, 1.5f, z - 1.75f), V(x, 1.5f, z + 1.75f), 0.07f, 5, w);
        for (var i = 1; i <= 4; i++)
        {
            var fr = i / 4f;
            _k.Beam(V(Mathf.Lerp(x, bx, fr), Mathf.Lerp(1.5f, 0.06f, fr), z - 1.7f), V(Mathf.Lerp(x, bx, fr), Mathf.Lerp(1.5f, 0.06f, fr), z + 1.7f), 0.035f, 0.035f, net);
        }
        for (var i = 1; i < 5; i++) _k.Beam(V(x, 1.5f, z - 1.7f + i * 0.68f), V(bx, 0.06f, z - 1.7f + i * 0.68f), 0.03f, 0.03f, net);
    }

    /// <summary>Tennis court, long side along X: surround, court, lines, net.</summary>
    private static void TennisCourt(float x0, float z0, float x1, float z1)
    {
        Rect(x0, z0, x1, z1, 0.08f, C(0x3f8f5a, Asphalt));
        float a0 = x0 + 2.0f, a1 = x1 - 2.0f, b0 = z0 + 1.5f, b1 = z1 - 1.5f, xm = (x0 + x1) / 2, zm = (z0 + z1) / 2;
        Rect(a0, b0, a1, b1, 0.1f, C(0x3f7fc4, Asphalt));
        const float y = 0.12f, t = 0.1f;
        Rect(a0, b0, a1, b0 + t, y, Line); Rect(a0, b1 - t, a1, b1, y, Line);
        Rect(a0, b0, a0 + t, b1, y, Line); Rect(a1 - t, b0, a1, b1, y, Line);
        Rect(a0, b0 + 0.8f, a1, b0 + 0.8f + t, y, Line); Rect(a0, b1 - 0.8f - t, a1, b1 - 0.8f, y, Line);
        var sv = (a1 - a0) * 0.27f;
        Rect(xm - sv, b0 + 0.8f, xm - sv + t, b1 - 0.8f, y, Line); Rect(xm + sv - t, b0 + 0.8f, xm + sv, b1 - 0.8f, y, Line);
        Rect(xm - sv, zm - t / 2, xm + sv, zm + t / 2, y, Line);
        Box(xm - 0.03f, 0.12f, b0 - 0.4f, xm + 0.03f, 0.92f, b1 + 0.4f, C(0x59626a));
        Box(xm - 0.05f, 0.92f, b0 - 0.4f, xm + 0.05f, 1.02f, b1 + 0.4f, C(0xf4f4f0, Gloss));
        _k.Tube(V(xm, 0, b0 - 0.45f), V(xm, 1.1f, b0 - 0.45f), 0.07f, 5, DarkSteel);
        _k.Tube(V(xm, 0, b1 + 0.45f), V(xm, 1.1f, b1 + 0.45f), 0.07f, 5, DarkSteel);
    }

    private static float YawTo(float x, float z, float tx, float tz) => Mathf.RadToDeg(Mathf.Atan2(-(tz - z), tx - x));

    private static void SportsPark()
    {
        Lot(23.6f, Lawn, Conc);
        const float cx = -3.5f, cz = -5.5f, L = 8f, Ri = 7f, Ro = 10f;
        void Oval(float r0, float r1, float y, Color c)
        {
            Rect(cx - L, cz - r1, cx + L, cz - r0, y, c);
            Rect(cx - L, cz + r0, cx + L, cz + r1, y, c);
            _k.Arc(V(cx + L, y, cz), r0, r1, -Mathf.Pi / 2, Mathf.Pi / 2, 14, c);
            _k.Arc(V(cx - L, y, cz), r0, r1, Mathf.Pi / 2, Mathf.Pi * 1.5f, 14, c);
        }

        // --- running track round a striped pitch
        Color turf = C(0x5fa648, Grass), turf2 = C(0x79bb58, Grass);
        Oval(Ro, Ro + 0.55f, 0.065f, Paver);
        Oval(0, Ri, 0.07f, turf);
        Oval(Ri, Ro, 0.08f, C(0xc8553d, Asphalt));
        for (var k = 0; k <= 4; k++) Oval(Ri + k * 0.75f - 0.045f, Ri + k * 0.75f + 0.045f, 0.1f, Line);
        Rect(cx + 2f, cz + Ri, cx + 2.16f, cz + Ro, 0.1f, Line);
        for (var i = 0; i < 10; i += 2) Rect(cx - 10 + i * 2, cz - 6, cx - 8 + i * 2, cz + 6, 0.085f, turf2);
        const float ly = 0.1f, lt = 0.13f;
        Rect(cx - 10, cz - 6, cx + 10, cz - 6 + lt, ly, Line); Rect(cx - 10, cz + 6 - lt, cx + 10, cz + 6, ly, Line);
        Rect(cx - 10, cz - 6, cx - 10 + lt, cz + 6, ly, Line); Rect(cx + 10 - lt, cz - 6, cx + 10, cz + 6, ly, Line);
        Rect(cx - lt / 2, cz - 6, cx + lt / 2, cz + 6, ly, Line);
        _k.Arc(V(cx, ly, cz), 1.8f, 1.8f + lt, 0, Mathf.Tau, 20, Line);
        _k.Disc(V(cx, ly, cz), 0.2f, 8, Line);
        foreach (var s in new[] { -1f, 1f })
        {
            var gx = cx + s * 10;
            Rect(gx - s * 3f, cz - 3.5f, gx - s * (3f - lt), cz + 3.5f, ly, Line);
            Rect(gx, cz - 3.5f, gx - s * 3f, cz - 3.5f + lt, ly, Line);
            Rect(gx, cz + 3.5f - lt, gx - s * 3f, cz + 3.5f, ly, Line);
            Rect(gx - s * 1.2f, cz - 1.9f, gx - s * (1.2f - lt), cz + 1.9f, ly, Line);
            Rect(gx, cz - 1.9f, gx - s * 1.2f, cz - 1.9f + lt, ly, Line);
            Rect(gx, cz + 1.9f - lt, gx - s * 1.2f, cz + 1.9f, ly, Line);
            _k.Arc(V(gx - s * 3f, ly, cz), 1.2f, 1.2f + lt, s > 0 ? Mathf.Pi / 2 : -Mathf.Pi / 2, s > 0 ? Mathf.Pi * 1.5f : Mathf.Pi / 2, 8, Line);
            Goal(gx, cz, -s);
            foreach (var fz in new[] { -6f, 6f })
            {
                _k.Tube(V(gx, 0, cz + fz), V(gx, 1.3f, cz + fz), 0.035f, 4, White, caps: false);
                Box(gx - s * 0.4f, 1.0f, cz + fz - 0.02f, gx, 1.3f, cz + fz + 0.02f, C(0xf2b61e, Gloss), bottom: true);
            }
        }
        // high-jump mat in one D, sand pit in the other
        Box(cx + 12.6f, 0.07f, cz - 1.6f, cx + 14.2f, 0.62f, cz + 1.6f, C(0x2f6fb8, Gloss));
        Box(cx + 12.6f, 0.62f, cz - 1.6f, cx + 14.2f, 0.7f, cz + 1.6f, C(0xe8455a, Gloss));
        foreach (var s in new[] { -1.9f, 1.9f }) _k.Tube(V(cx + 12.35f, 0, cz + s), V(cx + 12.35f, 1.9f, cz + s), 0.05f, 4, White);
        _k.Beam(V(cx + 12.35f, 1.6f, cz - 1.9f), V(cx + 12.35f, 1.6f, cz + 1.9f), 0.05f, 0.05f, Yellow);
        Rect(cx - 14.4f, cz - 2.6f, cx - 12.8f, cz + 2.6f, 0.09f, Line);
        Rect(cx - 14.3f, cz - 2.5f, cx - 12.9f, cz + 2.5f, 0.1f, Sand);

        // --- covered grandstand along the back straight
        const float gx0 = -14.5f, gx1 = 7.5f, zf = -16.4f, zbk = zf - 4.8f;
        var standC = C(0xd9d5ca, Concrete);
        var blue = C(0x2f6fb8, Gloss);
        for (var i = 0; i < 6; i++)
        {
            float y = 1.1f + i * 0.5f, zb = zf - (i + 1) * 0.8f, za = zf - i * 0.8f;
            Box(gx0, 0, zb, gx1, y, za, standC);
            for (var s = 0; s < 4; s++)
            {
                float sx0 = gx0 + 0.5f + s * 5.4f, sx1 = sx0 + 4.5f;
                var seat = C((i + s) % 3 == 0 ? 0xf2b61eu : s % 2 == 0 ? 0x2f6fb8u : 0x4a9be0u, Gloss);
                Box(sx0, y, zb + 0.12f, sx1, y + 0.2f, zb + 0.56f, seat);
                Box(sx0, y + 0.2f, zb + 0.12f, sx1, y + 0.56f, zb + 0.22f, seat);
            }
        }
        for (var i = 0; i < 8; i++)
            Pane4(V(gx0 + i * 2.75f, 0.12f, zf + 0.03f), Vector3.Right, Vector3.Back, 2.75f, 0.98f, C(i % 2 == 0 ? 0xf4f4f0u : Candy[(i / 2 + 2) % Candy.Length], Gloss));
        Rail(V(gx0, 1.1f, zf - 0.05f), V(gx1, 1.1f, zf - 0.05f), White, 0.8f);
        var clad = C(0xe6e9ea, Metal);
        Box(gx0 - 0.3f, 0, zbk - 0.35f, gx1 + 0.3f, 6.5f, zbk, clad);
        Box(gx0 - 0.32f, 4.9f, zbk - 0.37f, gx1 + 0.32f, 5.7f, zbk + 0.02f, blue);
        Wins(gx0, zbk - 0.35f, gx1, zbk, 1.4f, 1.3f, 1.3f, 2.9f, 2, White, 0.5f);
        Box(gx0 - 0.3f, 0, zbk, gx0, 4.4f, zf, C(0x8fc4d6, Curtain));
        Box(gx1, 0, zbk, gx1 + 0.3f, 4.4f, zf, C(0x8fc4d6, Curtain));
        var xm = (gx0 + gx1) / 2;
        Vector3 rf0 = V(xm, 6.6f, zbk - 0.7f), rf1 = V(xm, 8.0f, zf + 1.7f);
        _k.Beam(rf0, rf1, gx1 - gx0 + 1.8f, 0.2f, C(0xf2f4f5, Metal));
        Box(gx0 - 0.95f, 7.82f, zf + 1.55f, gx1 + 0.95f, 8.22f, zf + 1.8f, blue, bottom: true);
        for (var k = 0; k < 5; k++)
        {
            var x = gx0 + 0.6f + k * (gx1 - gx0 - 1.2f) / 4;
            _k.Tube(V(x, 0, zbk - 0.6f), V(x, 6.5f, zbk - 0.6f), 0.16f, 6, blue, caps: false);
            _k.Beam(V(x, 6.35f, zbk - 0.6f), V(x, 7.7f, zf + 1.5f), 0.2f, 0.34f, blue);
            _k.Beam(V(x, 4.6f, zbk), V(x, 6.95f, zbk + 2.6f), 0.12f, 0.12f, blue);
        }
        for (var k = 0; k < 6; k++)
        {
            var x = gx0 + 2f + k * (gx1 - gx0 - 4f) / 5;
            Box(x - 0.8f, 7.52f, zf + 0.9f, x + 0.8f, 7.66f, zf + 1.35f, LampCool, bottom: true);
            if (k % 2 == 0) _g.Fan(V(x + 2f, 0.14f, zf + 3.4f), 6.5f, 12, new Color(0.4f, 0.46f, 0.55f), Colors.Black);
        }

        // --- floodlight masts and the light they throw on the pitch
        foreach (var (fx, fz) in new[] { (-21.7f, -17.6f), (13.9f, -16.2f), (-21.8f, 5.2f), (14.3f, 5.2f) })
            Floodlight(fx, fz, YawTo(fx, fz, cx, cz), 16f);
        _g.Fan(V(cx, 0.14f, cz), 11f, 20, new Color(0.42f, 0.47f, 0.52f), Colors.Black, 1.6f, 0.9f);

        // --- scoreboard: a blank lit panel on two legs
        var sb = _k.Mark();
        foreach (var sx in new[] { -2.2f, 2.2f }) _k.Tube(V(sx, 0, 0), V(sx, 4.2f, 0), 0.17f, 6, Steel);
        Box(-3.3f, 4.0f, -0.3f, 3.3f, 7.3f, 0.3f, C(0x23272e, Metal), bottom: true);
        Box(-3.45f, 7.3f, -0.4f, 3.45f, 7.5f, 0.4f, blue);
        Pane4(V(-3.05f, 4.25f, 0.31f), Vector3.Right, Vector3.Back, 6.1f, 2.8f, C(0x123038, Sign));
        Pane4(V(-2.7f, 5.0f, 0.33f), Vector3.Right, Vector3.Back, 1.7f, 1.7f, C(0xf2b61e, Sign));
        Pane4(V(1.0f, 5.0f, 0.33f), Vector3.Right, Vector3.Back, 1.7f, 1.7f, C(0xf2b61e, Sign));
        Pane4(V(-0.5f, 5.5f, 0.33f), Vector3.Right, Vector3.Back, 1.0f, 0.7f, C(0xe8455a, Sign));
        Pane4(V(-2.7f, 4.45f, 0.33f), Vector3.Right, Vector3.Back, 5.4f, 0.28f, C(0x6fd0e0, Sign));
        _k.Place(sb, V(11.6f, 0, -20.2f), -22);

        // --- clubhouse: brick changing rooms under a glazed lounge with a balcony over the track
        const float hx0 = 16.3f, hx1 = 22.4f, hz0 = -20.6f, hz1 = -7.6f;
        var cream = C(0xf1ede2);
        Box(hx0, 0, hz0, hx1, 3.3f, hz1, C(0xc9744f, Brick));
        Box(hx0 - 0.1f, 0, hz0 - 0.1f, hx1 + 0.1f, 0.5f, hz1 + 0.1f, C(0x8f8b80, Concrete));
        Box(hx0 - 0.15f, 3.3f, hz0 - 0.15f, hx1 + 0.15f, 3.55f, hz1 + 0.15f, White);
        Box(hx0, 3.55f, hz0, hx1, 6.3f, hz1, cream);
        _k.Vault(hx0 - 0.5f, hz0 - 0.5f, hx1 + 0.5f, hz1 + 0.5f, 6.3f, 1.5f, 8, C(0x2a7fb8, Roof), alongZ: true, ends: cream);
        Wins(hx0, hz0, hx1, hz1, 1.2f, 1.1f, 1.3f, 2.4f, 2 | 4, White, 0.5f);
        Wins(hx0, hz0, hx1, hz1, 4.2f, 1.2f, 1.3f, 2.4f, 2 | 4, White, 0.6f);
        Door(V(hx0, 0.1f, -18.6f), Vector3.Back, Vector3.Left, 1.2f, 2.3f, C(0x2f6fb8));
        Door(V(hx0, 0.1f, -13.6f), Vector3.Back, Vector3.Left, 1.2f, 2.3f, C(0xd94a3a));
        Door(V(18.4f, 0.1f, hz1), Vector3.Right, Vector3.Back, 1.9f, 2.4f, C(0x2a9d8f));
        Pane4(V(hx0 - 0.06f, 3.95f, hz0 + 0.8f), Vector3.Back, Vector3.Left, hz1 - hz0 - 1.6f, 1.9f, C(0x8fc4d6, Curtain));
        Pane4(V(hx0 + 0.7f, 3.95f, hz1 + 0.06f), Vector3.Right, Vector3.Back, hx1 - hx0 - 1.4f, 1.9f, C(0x8fc4d6, Curtain));
        Box(hx0 - 1.4f, 3.3f, hz0 + 0.5f, hx0, 3.5f, hz1 - 0.5f, Conc, bottom: true);
        Rail(V(hx0 - 1.35f, 3.5f, hz0 + 0.5f), V(hx0 - 1.35f, 3.5f, hz1 - 0.5f), White, 1.0f);
        foreach (var pz in new[] { hz0 + 0.7f, (hz0 + hz1) / 2, hz1 - 0.7f }) _k.Tube(V(hx0 - 1.25f, 0, pz), V(hx0 - 1.25f, 3.3f, pz), 0.1f, 5, White, caps: false);
        AcUnit(20.8f, hz0 - 1.2f, 0);
        Rect(15.3f, hz1, 23.3f, 5.6f, 0.06f, Paver);
        Rect(17.2f, 5.6f, 21.2f, 23.3f, 0.06f, Paver);
        Flagpole(16.2f, -5.4f, 0x22b3a6, 8f);
        Flagpole(16.2f, -3.0f, 0xf2b61e, 8f);
        BikeRack(22.2f, -5.6f, 5, false);
        FlowerBed(19.4f, 0.4f, 1.3f, Blooms);
        Bench(16.4f, 3.2f, 90, 0x2f6fb8);
        Bench(22.3f, 2.4f, -90, 0x2f6fb8);
        _g.Fan(V(19.3f, 0.14f, hz1 + 2.5f), 5f, 12, new Color(0.6f, 0.46f, 0.26f), Colors.Black);

        // --- courts in front: tennis, basketball; a lawn with trees beside them
        TennisCourt(-22.3f, 6.7f, -8.3f, 15.8f);
        var bc = _k.Mark();
        BallCourt(-4.55f, -6.1f, 4.55f, 6.1f, 0x3f8f5a, 0xc9583c);
        _k.Place(bc, V(-0.9f, 0, 11.25f), 90);
        var net = C(0x3f6f5a, Metal);
        Fence(-7.65f, 6.8f, -7.65f, 15.7f, net, 2.8f, false);
        Fence(5.6f, 6.8f, 5.6f, 15.7f, net, 2.8f, false);
        Bench(9.4f, 11.2f, -90);
        Bench(12.6f, 7.4f, 0);
        FlowerBed(12.4f, 11.6f, 1.2f, new uint[] { 0xf2c230, 0xfafafa, 0xe9762b });

        // --- car park strip on the street, hedge behind it
        Rect(-22.9f, 17.5f, 14.7f, 23.3f, 0.07f, Asph);
        Box(-22.9f, 0, 17.2f, 14.7f, 0.2f, 17.5f, Conc);
        ParkingRow(-21.7f, 17.7f, 13, 1, 0.62f);
        Hedge(-22.6f, 16.6f, 14.6f, 16.6f, 1.0f, 0.8f);

        // --- edges: railings, gate pillars, hedges, trees, lamps
        var rail = C(0x2f4a3a, Metal);
        Fence(-23.3f, -23.3f, 23.3f, -23.3f, rail, 1.8f);
        Fence(-23.3f, -23.3f, -23.3f, 17.2f, rail, 1.8f);
        Fence(23.3f, -23.3f, 23.3f, 23.3f, rail, 1.8f);
        Fence(14.9f, 23.3f, 17.2f, 23.3f, rail, 1.8f);
        Fence(21.2f, 23.3f, 23.3f, 23.3f, rail, 1.8f);
        foreach (var gx in new[] { 17.2f, 21.2f })
        {
            Box(gx - 0.4f, 0, 22.9f, gx + 0.4f, 2.8f, 23.7f, C(0xc9744f, Brick));
            Box(gx - 0.5f, 2.8f, 22.8f, gx + 0.5f, 3.0f, 23.8f, White);
            _k.Sphere(V(gx, 3.35f, 23.3f), 0.34f, 8, 5, LampWarm);
            _g.Fan(V(gx, 0.14f, 23.3f), 4.5f, 12, new Color(0.6f, 0.46f, 0.26f), Colors.Black);
        }
        Hedge(15.4f, 22.3f, 16.6f, 22.3f, 1.0f, 0.8f);
        Hedge(-22.5f, -22.5f, -15.5f, -22.5f, 1.1f, 0.9f);
        Hedge(8.6f, -22.6f, 15.6f, -22.6f, 1.1f, 0.9f);
        foreach (var (tx, tz, ty) in new[] { (-19.6f, -20.4f, 1), (-17f, -21f, 0), (8.6f, 8.6f, 0), (13.6f, 14.2f, 0), (8.8f, 14.4f, 3), (15.2f, 9.4f, 4), (22.3f, 8.4f, 0), (22.3f, 14.4f, 3), (22.4f, 20.4f, 0),
                     (22.2f, -22f, 1), (18f, -22.2f, 4), (-22f, -9f, 4), (-22.2f, -1.5f, 4), (7.2f, 6.6f, 4) })
            Tree(tx, tz, R(0.75f, 0.95f), ty);
        GlobeLamp(16.6f, 7.2f);
        GlobeLamp(21.8f, 16.4f);
        GlobeLamp(10.6f, 15.2f);
        StreetLamp(-10f, 17.0f, -90, 6f, true);
        StreetLamp(4f, 17.0f, -90, 6f, true);
        StreetLamp(-7.65f, 6.4f, -90, 5.5f, true);
        StreetLamp(5.6f, 16.0f, 90, 5.5f, true);
    }

    // ---------------------------------------------------------------- 15. amusement park (72 m)

    private static void FerrisWheel(float x, float z)
    {
        const float Rw = 15.2f, H = 18.3f, half = 1.2f;
        const int n = 18;
        var white = C(0xf2f0ea, Gloss);
        var red = C(0xe23b4a, Gloss);
        Vector3 P(float a, float r, float dz) => V(x + Mathf.Cos(a) * r, H + Mathf.Sin(a) * r, z + dz);
        foreach (var s in new[] { -half, half })
        {
            for (var i = 0; i < n * 2; i++)
            {
                float a0 = Mathf.Tau * i / (n * 2), a1 = Mathf.Tau * (i + 1) / (n * 2);
                _k.Tube(P(a0, Rw, s), P(a1, Rw, s), 0.17f, 4, white, caps: false);
                if (i % 2 == 0) _k.Tube(P(a0, Rw * 0.6f, s), P(a0 + Mathf.Tau / n, Rw * 0.6f, s), 0.12f, 4, C(0xff9ec0, Lamp), caps: false);
                Bulb(P(a0, Rw + 0.1f, s * 1.3f), C(Candy[i % 4 * 2 % Candy.Length], Lamp), 0.24f);
            }
            for (var i = 0; i < n; i++)
            {
                var a = Mathf.Tau * i / n;
                _k.Tube(P(a, 1.0f, s), P(a, Rw, s), 0.1f, 4, i % 2 == 0 ? red : white, caps: false);
                _k.Tube(P(a, Rw * 0.6f, s), P(a + Mathf.Tau / n, Rw, s), 0.06f, 4, white, caps: false);
            }
            var sg = Mathf.Sign(s);
            _k.Tube(V(x, H, z + s - 0.15f), V(x, H, z + s + 0.15f), 1.5f, 12, red);
            _k.Tube(V(x, H, z + s + sg * 0.15f), V(x, H, z + s + sg * 0.3f), 0.8f, 10, C(0xffd66a, Lamp));
            // A-frame on this side
            var top = V(x, H, z + sg * (half + 0.9f));
            foreach (var fx in new[] { -7.6f, 7.6f })
            {
                var foot = V(x + fx, 0, z + sg * (half + 2.7f));
                _k.Tube(foot, top, 0.42f, 6, white, 0.3f);
                Box(foot.X - 0.8f, 0, foot.Z - 0.8f, foot.X + 0.8f, 0.5f, foot.Z + 0.8f, Conc);
            }
            _k.Beam(V(x - 4.2f, H * 0.45f, z + sg * (half + 1.9f)), V(x + 4.2f, H * 0.45f, z + sg * (half + 1.9f)), 0.24f, 0.24f, white);
        }
        _k.Tube(V(x, H, z - half - 1.1f), V(x, H, z + half + 1.1f), 0.5f, 8, Steel);
        for (var i = 0; i < n; i++)
        {
            var a = Mathf.Tau * i / n + 0.0001f;
            var p = P(a, Rw, 0);
            _k.Tube(P(a, Rw, -half), P(a, Rw, half), 0.08f, 4, Steel, caps: false);
            var hex = Candy[i % Candy.Length];
            var paint = C(hex, Gloss);
            _k.Beam(p, p - Up * 0.8f, 0.1f, 0.1f, DarkSteel);
            Box(p.X - 0.85f, p.Y - 2.45f, p.Z - 0.72f, p.X + 0.85f, p.Y - 1.65f, p.Z + 0.72f, paint, bottom: true);
            Box(p.X - 0.78f, p.Y - 1.65f, p.Z - 0.66f, p.X + 0.78f, p.Y - 1.0f, p.Z + 0.66f, new Color(1, R(0, 1), 0, Alpha(Glass)));
            _k.HipRoof(p.X - 0.95f, p.Z - 0.82f, p.X + 0.95f, p.Z + 0.82f, p.Y - 1.0f, 0.42f, paint);
        }
        // boarding deck, steps, rails and the operator's hut
        var deck = C(0x6f7f8c, Metal);
        Box(x - 5.6f, 0, z - 2.3f, x + 5.6f, 0.6f, z + 2.6f, deck);
        Box(x - 5.7f, 0.42f, z - 2.4f, x + 5.7f, 0.62f, z + 2.7f, Yellow);
        Rect(x - 5.5f, z - 2.2f, x + 5.5f, z + 2.5f, 0.63f, deck);
        Steps(x - 2f, x + 2f, z + 2.6f, 0.6f, 3, 0.4f, Conc);
        Rail(V(x - 5.5f, 0.6f, z + 2.5f), V(x - 2.1f, 0.6f, z + 2.5f), red, 1.0f);
        Rail(V(x + 2.1f, 0.6f, z + 2.5f), V(x + 5.5f, 0.6f, z + 2.5f), red, 1.0f);
        Box(x + 3.6f, 0.6f, z + 0.9f, x + 5.3f, 2.9f, z + 2.3f, C(0x2f8fd0));
        Box(x + 3.6f, 1.6f, z + 2.3f, x + 5.3f, 2.5f, z + 2.34f, new Color(1, 0.3f, 0, Alpha(Glass)));
        _k.HipRoof(x + 3.3f, z + 0.6f, x + 5.6f, z + 2.6f, 2.9f, 0.8f, C(0xf2b61e, Roof));
        _g.Fan(V(x, 0.14f, z + 3f), 12f, 18, new Color(0.6f, 0.4f, 0.42f), Colors.Black, 1.7f, 0.8f);
    }

    /// <summary>Figure-eight coaster on trestles: lift hill, drop, a hump, a station and a train.</summary>
    private static void Coaster(float cx, float cz)
    {
        const int N = 120;
        const float A = 10.5f, B = 15.5f;
        (float t, float h)[] keys = { (0f, 2.3f), (0.04f, 2.3f), (0.40f, 17.5f), (0.50f, 17.5f), (0.70f, 3.2f), (0.76f, 3.2f), (0.86f, 9f), (0.965f, 2.3f), (1f, 2.3f) };
        float Hgt(float t)
        {
            t -= Mathf.Floor(t);
            for (var k = 0; k + 1 < keys.Length; k++)
                if (t <= keys[k + 1].t)
                {
                    var f = (t - keys[k].t) / (keys[k + 1].t - keys[k].t);
                    return Mathf.Lerp(keys[k].h, keys[k + 1].h, f * f * (3 - 2 * f));
                }
            return keys[0].h;
        }
        Vector3 P(int i)
        {
            var t = Mathf.PosMod(i, N) / (float)N;
            var a = Mathf.Tau * t;
            return V(cx + A * Mathf.Sin(2 * a), Hgt(t), cz + B * Mathf.Cos(a));
        }
        Vector3 T(int i) => (P(i + 1) - P(i - 1)).Normalized();
        Vector3 S(int i) { var t = T(i); return new Vector3(t.Z, 0, -t.X).Normalized(); }
        Color rail = C(0xe23b4a, Gloss), spine = C(0xf2b61e, Gloss), steel = C(0xf2f0ea, Gloss);
        for (var i = 0; i < N; i++)
        {
            Vector3 p = P(i), q = P(i + 1), s0 = S(i) * 0.55f, s1 = S(i + 1) * 0.55f;
            _k.Tube(p + s0, q + s1, 0.1f, 4, rail, caps: false);
            _k.Tube(p - s0, q - s1, 0.1f, 4, rail, caps: false);
            _k.Tube(p - Up * 0.4f, q - Up * 0.4f, 0.2f, 4, spine, caps: false);
            if (i % 3 == 0) _k.Beam(p + s0 - Up * 0.14f, p - s0 - Up * 0.14f, 0.12f, 0.12f, spine);
        }
        // trestles: two splayed legs with ladder bracing, tied to the next one
        const int step = 6;
        Vector3 Leg(int i, float sgn, float f)
        {
            Vector3 p = P(i), s = S(i);
            var h = p.Y - 0.5f;
            var top = p + s * (sgn * 0.45f) - Up * 0.5f;
            var foot = V(p.X, 0, p.Z) + s * (sgn * (0.75f + 0.085f * h));
            return foot.Lerp(top, f);
        }
        bool Blocked(int i)
        {
            var p = P(i);
            for (var j = 0; j < N; j++)
            {
                var dj = Mathf.Abs(Mathf.PosMod(i - j, N));
                if (dj < 10 || dj > N - 10) continue;
                var q = P(j);
                if (q.Y < p.Y - 1.5f && new Vector2(q.X - p.X, q.Z - p.Z).Length() < 2.6f + 0.085f * p.Y) return true;
            }
            return false;
        }
        for (var i = 0; i < N; i += step)
        {
            var h = P(i).Y - 0.5f;
            if (h < 1f || Blocked(i)) continue;
            Bulb(P(i) + S(i) * 0.95f + Up * 0.1f, C(Candy[i / step % Candy.Length], Lamp), 0.2f);
            Bulb(P(i) - S(i) * 0.95f + Up * 0.1f, C(Candy[i / step % Candy.Length], Lamp), 0.2f);
            _k.Tube(Leg(i, 1, 0), Leg(i, 1, 1), 0.14f, 4, steel, caps: false);
            _k.Tube(Leg(i, -1, 0), Leg(i, -1, 1), 0.14f, 4, steel, caps: false);
            var levels = Mathf.Max(1, Mathf.RoundToInt(h / 3.4f));
            for (var l = 1; l <= levels; l++)
            {
                float f0 = (l - 1) / (float)levels, f1 = l / (float)levels;
                _k.Tube(Leg(i, 1, f1), Leg(i, -1, f1), 0.08f, 4, steel, caps: false);
                if (levels > 1) _k.Tube(Leg(i, l % 2 == 0 ? 1 : -1, f0), Leg(i, l % 2 == 0 ? -1 : 1, f1), 0.06f, 4, steel, caps: false);
            }
            var j = i + step;
            var h2 = P(j).Y - 0.5f;
            if (h > 5f && h2 > 5f && !Blocked(j))
                foreach (var sgn in new[] { -1f, 1f })
                {
                    _k.Tube(Leg(i, sgn, 0.5f), Leg(j, sgn, 1f), 0.06f, 4, steel, caps: false);
                    _k.Tube(Leg(i, sgn, 0.5f), Leg(j, sgn, 0.5f), 0.06f, 4, steel, caps: false);
                }
        }
        // train cresting the hump
        uint[] liv = { 0x2f8fd0, 0x2f8fd0, 0x2f8fd0, 0x2f8fd0 };
        for (var c = 0; c < 4; c++)
        {
            var i = Mathf.RoundToInt(0.875f * N) - c * 3;
            Vector3 p = P(i), t = T(i), w = t.Cross(Up).Normalized(), u = w.Cross(t);
            var m = _k.Mark();
            Box(-1.0f, 0.12f, -0.68f, 1.0f, 0.78f, 0.68f, C(liv[c], Gloss), bottom: true);
            Box(-1.02f, 0.4f, -0.7f, 1.02f, 0.55f, 0.7f, C(0xf2b61e, Gloss));
            Box(-0.95f, 0.78f, -0.55f, -0.7f, 1.35f, 0.55f, C(0x2b2f36, Gloss));
            Box(0.0f, 0.78f, -0.55f, 0.25f, 1.35f, 0.55f, C(0x2b2f36, Gloss));
            if (c == 0)
            {
                Box(1.0f, 0.12f, -0.5f, 1.55f, 0.6f, 0.5f, C(0xe23b4a, Gloss), bottom: true);
                Box(1.55f, 0.3f, -0.3f, 1.6f, 0.5f, 0.3f, LampWarm);
            }
            _k.Transform(m, new Transform3D(new Basis(t, u, w), p));
        }
        // station: platform, striped roof, steps, queue rails
        var sz = cz + B;
        var plat = C(0xcfc8b8, Concrete);
        Box(cx - 6f, 0, sz + 0.85f, cx + 6f, 1.8f, sz + 3.6f, plat);
        Box(cx - 6.05f, 1.62f, sz + 0.8f, cx + 6.05f, 1.82f, sz + 1.1f, Yellow);
        Steps(cx - 5.6f, cx - 3.2f, sz + 3.6f, 1.8f, 5, 0.42f, plat);
        Steps(cx + 3.2f, cx + 5.6f, sz + 3.6f, 1.8f, 5, 0.42f, plat);
        Rail(V(cx - 3.1f, 1.8f, sz + 3.5f), V(cx + 3.1f, 1.8f, sz + 3.5f), rail, 1.0f);
        foreach (var px in new[] { -5.8f, 0f, 5.8f })
        {
            _k.Tube(V(cx + px, 1.8f, sz + 3.4f), V(cx + px, 5.6f, sz + 3.4f), 0.13f, 5, steel, caps: false);
            _k.Tube(V(cx + px, 0, sz - 2.4f), V(cx + px, 5.6f, sz - 2.4f), 0.13f, 5, steel, caps: false);
        }
        for (var i = 0; i < 8; i++)
            _k.Vault(cx - 6.6f + i * 1.65f, sz - 2.9f, cx - 6.6f + (i + 1) * 1.65f, sz + 3.9f, 5.6f, 1.7f, 8, C(i % 2 == 0 ? 0xe23b4au : 0xf6ecd6u, Roof), ends: C(0xf6ecd6));
        Box(cx + 3.4f, 1.8f, sz + 1.6f, cx + 5.4f, 3.9f, sz + 3.2f, C(0x2f8fd0));
        Box(cx + 3.38f, 2.7f, sz + 1.8f, cx + 3.4f, 3.5f, sz + 3.0f, new Color(1, 0.3f, 0, Alpha(Glass)));
        for (var i = 0; i < 5; i++) Bulb(V(cx - 5.2f + i * 2.6f, 5.45f, sz + 3.7f), C(Candy[i], Lamp), 0.2f);
        _g.Fan(V(cx, 0.14f, sz + 4.5f), 9f, 14, new Color(0.62f, 0.45f, 0.3f), Colors.Black, 1.4f, 0.7f);
    }

    /// <summary>Carousel: turning deck, mirrored drum, horses on poles, striped conical roof with rim lights.</summary>
    private static void MerryGoRound(float x, float z)
    {
        var at = V(x, 0, z);
        Color red = C(0xd8323c, Gloss), cream = C(0xf6ecd6, Gloss), gold = C(0xf2b61e, Gloss);
        _k.Lathe(at, new[] { (5.9f, 0f), (5.9f, 0.3f), (5.5f, 0.3f), (5.5f, 0.6f) }, 20, C(0x2f8fd0, Gloss));
        var dm = _k.Mark();
        _k.Disc(V(x, 0.6f, z), 5.5f, 20, cream);
        Wedges(dm, at, 20, new[] { cream, C(0xf4b8c4, Gloss) });
        var cm = _k.Mark();
        _k.Lathe(at, new[] { (1.7f, 0.6f), (1.7f, 4.4f) }, 10, cream);
        Wedges(cm, at, 10, new[] { C(0x9fe0f0, Lamp), gold });
        _k.Lathe(at, new[] { (1.9f, 3.9f), (2.1f, 4.4f) }, 10, gold);
        var rf = _k.Mark();
        _k.Lathe(at, new[] { (6.1f, 4.3f), (6.1f, 4.9f), (3.0f, 6.5f), (0.7f, 7.9f), (0f, 8.9f) }, 20, red);
        Wedges(rf, at, 20, new[] { red, cream });
        _k.Lathe(at, new[] { (6.1f, 4.3f), (1.7f, 4.5f) }, 20, C(0xf4b8c4), inside: true);
        _k.Sphere(V(x, 9.1f, z), 0.38f, 6, 4, C(0xffd66a, Lamp));
        for (var i = 0; i < 20; i++)
        {
            var a = Mathf.Tau * (i + 0.5f) / 20;
            Bulb(V(x + Mathf.Cos(a) * 6.15f, 4.6f, z + Mathf.Sin(a) * 6.15f), C(i % 2 == 0 ? 0xffd66au : 0xff8fb4u, Lamp), 0.2f);
        }
        for (var i = 0; i < 12; i++)
        {
            var outer = i % 2 == 0;
            float a = Mathf.Tau * i / 12, r = outer ? 4.5f : 3.0f, bob = (i * 7 % 5) * 0.16f;
            var p = V(x + Mathf.Cos(a) * r, 0, z + Mathf.Sin(a) * r);
            _k.Tube(p + Up * 0.6f, p + Up * 4.45f, 0.05f, 4, gold, caps: false);
            var m = _k.Mark();
            var coat = C(new[] { 0xfafafau, 0x8a5a3au, 0x2b2f36u, 0xe9c9a0u }[i % 4], Gloss);
            Box(-0.6f, 1.25f + bob, -0.2f, 0.6f, 1.7f + bob, 0.2f, coat, bottom: true);
            _k.Beam(V(0.5f, 1.6f + bob, 0), V(0.85f, 2.2f + bob, 0), 0.26f, 0.3f, coat);
            Box(0.72f, 2.1f + bob, -0.14f, 1.15f, 2.36f + bob, 0.14f, coat, bottom: true);
            Box(-0.25f, 1.7f + bob, -0.22f, 0.2f, 1.8f + bob, 0.22f, C(Candy[i % Candy.Length], Gloss));
            foreach (var lx in new[] { -0.45f, 0.45f }) Box(lx - 0.07f, 0.75f + bob, -0.12f, lx + 0.07f, 1.25f + bob, 0.12f, coat, bottom: true);
            _k.Place(m, p, -Mathf.RadToDeg(a) - 90);
        }
        _g.Fan(V(x, 0.14f, z), 11f, 18, new Color(0.62f, 0.44f, 0.3f), Colors.Black);
    }

    /// <summary>Striped big top: round wall, sweeping roof, valance, porch toward +X, guy ropes, pennant.</summary>
    private static void BigTop(float x, float z, float r)
    {
        var at = V(x, 0, z);
        Color red = C(0xd8323c), cream = C(0xf6ecd6), gold = C(0xf2b61e, Gloss);
        _k.Disc(V(x, 0.07f, z), r + 2.6f, 24, C(0xd8c48e, Dirt));
        var m = _k.Mark();
        _k.Lathe(at, new[] { (r, 0f), (r, 3.5f) }, 24, red);
        Wedges(m, at, 24, new[] { red, cream });
        m = _k.Mark();
        _k.Lathe(at, new[] { (r + 0.7f, 3.25f), (r * 0.56f, 6.3f), (r * 0.2f, 10.2f), (0.3f, 12.6f) }, 24, red);
        Wedges(m, at, 24, new[] { cream, red });
        _k.Lathe(at, new[] { (r + 0.72f, 2.75f), (r + 0.72f, 3.3f) }, 24, gold);
        _k.Sphere(V(x, 12.7f, z), 0.42f, 6, 4, gold);
        _k.Tube(V(x, 12.7f, z), V(x, 15.2f, z), 0.06f, 4, White, caps: false);
        foreach (var n in new[] { Vector3.Back, Vector3.Forward })
            _k.Tri(V(x, 15.2f, z), V(x, 14.3f, z), V(x + 1.9f, 14.75f, z), n, C(0x2f8fd0, Gloss));
        for (var i = 0; i < 12; i++)
        {
            var a = Mathf.Tau * (i + 0.5f) / 12;
            Vector3 d = V(Mathf.Cos(a), 0, Mathf.Sin(a));
            if (i != 0 && i != 11) _k.Beam(at + d * (r + 0.7f) + Up * 3.2f, at + d * (r + 2.5f), 0.05f, 0.05f, C(0xe9e2cf));
            Bulb(at + d * (r + 0.8f) + Up * 2.6f, C(i % 2 == 0 ? 0xffd66au : 0x9fe0f0u, Lamp), 0.2f);
        }
        // porch
        Box(x + r - 0.4f, 0, z - 1.7f, x + r + 0.12f, 3.0f, z + 1.7f, C(0x35161c));
        foreach (var pz in new[] { -2.1f, 2.1f }) _k.Tube(V(x + r + 3f, 0, z + pz), V(x + r + 3f, 3.2f, z + pz), 0.1f, 5, gold);
        _k.Gable(x + r - 0.6f, z - 2.4f, x + r + 3.3f, z + 2.4f, 3.2f, 1.3f, C(0x2f8fd0), ends: cream);
        _g.Fan(V(x + r + 3f, 0.14f, z), 6f, 12, new Color(0.62f, 0.46f, 0.3f), Colors.Black);
        _g.Fan(V(x, 0.14f, z), r + 5f, 18, new Color(0.4f, 0.26f, 0.2f), Colors.Black);
    }

    /// <summary>Chair-swing ride: banded mast, striped canopy, chairs flung out on chains.</summary>
    private static void SwingRide(float x, float z)
    {
        var at = V(x, 0, z);
        Color teal = C(0x22b3a6, Gloss), cream = C(0xf6ecd6, Gloss), gold = C(0xf2b61e, Gloss);
        _k.Lathe(at, new[] { (5.4f, 0f), (5.4f, 0.3f), (5.0f, 0.3f), (5.0f, 0.45f) }, 18, C(0x9a6fd6, Gloss), capTop: true);
        _k.Lathe(at, new[] { (1.3f, 0.45f), (0.85f, 1.4f), (0.7f, 3.2f), (0.7f, 5.2f), (1.1f, 6.5f) }, 10, cream, new[] { C(0xe8455a, Gloss), cream, teal, gold });
        var m = _k.Mark();
        _k.Lathe(at, new[] { (4.7f, 6.5f), (4.7f, 7.1f), (2.2f, 8.3f), (0.5f, 9.5f), (0f, 10.3f) }, 16, teal);
        Wedges(m, at, 16, new[] { teal, cream });
        _k.Lathe(at, new[] { (4.7f, 6.5f), (1.1f, 6.55f) }, 16, C(0xf4b8c4), inside: true);
        _k.Sphere(V(x, 10.5f, z), 0.35f, 6, 4, C(0xffd66a, Lamp));
        for (var i = 0; i < 12; i++)
        {
            var a = Mathf.Tau * i / 12;
            Vector3 d = V(Mathf.Cos(a), 0, Mathf.Sin(a));
            Vector3 top = at + d * 4.4f + Up * 6.55f, seat = at + d * 6.4f + Up * (3.0f + (i % 3) * 0.25f);
            _k.Beam(top, seat, 0.05f, 0.05f, Steel);
            Bulb(seat, C(Candy[i % Candy.Length], Gloss), 0.3f);
            Bulb(at + d * 4.75f + Up * 6.8f, C(i % 2 == 0 ? 0xffd66au : 0x9fe0f0u, Lamp), 0.19f);
        }
        _g.Fan(V(x, 0.14f, z), 9.5f, 16, new Color(0.45f, 0.5f, 0.42f), Colors.Black);
    }

    /// <summary>Drop tower: banded column with light strips, a ring of seats part-way up, a lit crown.</summary>
    private static void DropTower(float x, float z)
    {
        var at = V(x, 0, z);
        Color blue = C(0x2f6fd0, Gloss), white = C(0xf2f0ea, Gloss), orange = C(0xf08a3c, Gloss);
        _k.Lathe(at, new[] { (3.7f, 0f), (3.7f, 0.5f) }, 8, C(0x6f7f8c, Metal), capTop: true, facet: true);
        const float h = 24f;
        var p = new (float, float)[9];
        var bands = new Color[8];
        for (var i = 0; i <= 8; i++) { p[i] = (1.0f, 0.5f + (h - 0.5f) * i / 8); if (i < 8) bands[i] = i % 2 == 0 ? blue : white; }
        _k.Lathe(at, p, 6, blue, bands, facet: true);
        for (var i = 0; i < 3; i++)
        {
            var a = Mathf.Tau * (i + 0.25f) / 3;
            Vector3 d = V(Mathf.Cos(a) * 1.02f, 0, Mathf.Sin(a) * 1.02f);
            _k.Tube(at + d + Up * 1f, at + d + Up * (h - 0.5f), 0.12f, 4, C(i == 0 ? 0xff8fb4u : i == 1 ? 0xffd66au : 0x9fe0f0u, Lamp), caps: false);
        }
        const float gy = 14.5f;
        _k.Lathe(at, new[] { (1.25f, gy), (2.7f, gy), (2.7f, gy + 0.5f), (1.25f, gy + 0.5f) }, 12, orange);
        for (var i = 0; i < 12; i++)
        {
            var a = Mathf.Tau * i / 12;
            _k.OBox(V(x + Mathf.Cos(a) * 2.75f, gy - 0.5f, z + Mathf.Sin(a) * 2.75f), V(0.34f, 1.7f, 0.62f), -Mathf.RadToDeg(a), C(Candy[i % Candy.Length], Gloss));
        }
        _k.Lathe(at, new[] { (1.3f, h), (2.0f, h + 0.6f), (2.0f, h + 1.2f), (0.6f, h + 2.1f), (0f, h + 2.3f) }, 8, C(0xe23b4a, Gloss));
        _k.Lathe(at, new[] { (2.04f, h + 0.7f), (2.04f, h + 1.1f) }, 8, C(0xffd66a, Lamp));
        _k.Sphere(V(x, h + 2.6f, z), 0.4f, 6, 4, RedLight);
        _g.Fan(V(x, 0.55f, z), 8f, 14, new Color(0.4f, 0.44f, 0.58f), Colors.Black);
    }

    /// <summary>Food stall with a striped awning; the counter faces +Z before the turn.</summary>
    private static void Stall(float x, float z, float yaw, uint body, uint stripe)
    {
        var m = _k.Mark();
        Color c1 = C(body), c2 = C(stripe, Gloss), cream = C(0xf6ecd6, Gloss);
        Box(-1.7f, 0, -1.2f, 1.7f, 1.05f, 1.2f, c1);
        Box(-1.85f, 1.05f, 0.75f, 1.85f, 1.17f, 1.4f, cream, bottom: true);
        Box(-1.7f, 1.05f, -1.2f, 1.7f, 2.9f, -1.05f, Mul(c1, 0.8f));
        foreach (var px in new[] { -1.62f, 1.62f }) Box(px - 0.07f, 1.05f, 1.05f, px + 0.07f, 2.5f, 1.19f, cream);
        for (var i = 0; i < 6; i++)
        {
            float x0 = -2.1f + i * 0.7f, x1 = x0 + 0.7f;
            var col = i % 2 == 0 ? c2 : cream;
            Vector3 a = V(x0, 3.15f, -1.45f), b = V(x1, 3.15f, -1.45f), c = V(x1, 2.5f, 2.0f), d = V(x0, 2.5f, 2.0f);
            _k.QuadAuto(a, b, c, d, Up, col);
            _k.QuadAuto(a, b, c, d, -Up, Mul(col, 0.7f));
            Box(x0, 2.2f, 1.97f, x1, 2.5f, 2.03f, col, bottom: true);
        }
        Box(-1.3f, 3.2f, -1.5f, 1.3f, 4.0f, -1.3f, c2, bottom: true);
        Pane4(V(-1.1f, 3.35f, -1.29f), Vector3.Right, Vector3.Back, 2.2f, 0.5f, C(0xffe9a8, Sign));
        Bulb(V(-1f, 2.3f, 1.5f), LampWarm, 0.14f);
        Bulb(V(1f, 2.3f, 1.5f), LampWarm, 0.14f);
        _k.Lathe(V(-1.0f, 1.17f, 1.05f), new[] { (0.2f, 0f), (0.2f, 0.45f), (0.05f, 0.6f) }, 6, C(0xe8455a, Gloss));
        _k.Lathe(V(0.2f, 1.17f, 1.05f), new[] { (0.16f, 0f), (0.26f, 0.4f) }, 6, C(0xf2b61e, Gloss), capTop: true);
        Box(0.8f, 1.17f, 0.85f, 1.4f, 1.6f, 1.3f, new Color(1, 0.2f, 0, Alpha(Glass)), bottom: true);
        _k.Place(m, V(x, 0, z), yaw);
        var g = _g.Mark();
        _g.Fan(V(0, 0.14f, 2.4f), 4.5f, 10, new Color(0.62f, 0.46f, 0.28f), Colors.Black);
        _g.Place(g, V(x, 0, z), yaw);
    }

    private static void TicketBooth(float x, float z, uint paint)
    {
        Box(x - 1.3f, 0, z - 1.3f, x + 1.3f, 2.8f, z + 1.3f, C(paint));
        Box(x - 1.4f, 0, z - 1.4f, x + 1.4f, 0.9f, z + 1.4f, C(0xf6ecd6));
        Pane4(V(x - 0.9f, 1.2f, z + 1.31f), Vector3.Right, Vector3.Back, 1.8f, 1.1f, new Color(1, 0.3f, 0, Alpha(Glass)));
        Box(x - 1.1f, 1.05f, z + 1.3f, x + 1.1f, 1.15f, z + 1.7f, White, bottom: true);
        var m = _k.Mark();
        _k.Lathe(V(x, 0, z), new[] { (2.3f, 2.8f), (0.4f, 4.3f), (0f, 4.9f) }, 8, C(0xd8323c), phase: Mathf.Pi / 8);
        Wedges(m, V(x, 0, z), 8, new[] { C(0xd8323c), C(0xf6ecd6) }, Mathf.Pi / 8);
        _k.Sphere(V(x, 5.0f, z), 0.25f, 6, 4, C(0xffd66a, Lamp));
    }

    /// <summary>Entrance on the +Z edge: two towers, an arch with lights, turnstiles, ticket booths, bunting.</summary>
    private static void FunGate(float z)
    {
        Color cream = C(0xf6ecd6), blue = C(0x2f8fd0), red = C(0xd8323c);
        foreach (var s in new[] { -1f, 1f })
        {
            var tx = s * 5.4f;
            Box(tx - 1.1f, 0, z - 1.1f, tx + 1.1f, 7.2f, z + 1.1f, cream);
            Box(tx - 1.2f, 0, z - 1.2f, tx + 1.2f, 1.0f, z + 1.2f, blue);
            Box(tx - 1.16f, 5.2f, z - 1.16f, tx + 1.16f, 5.8f, z + 1.16f, red);
            Box(tx - 1.3f, 7.2f, z - 1.3f, tx + 1.3f, 7.5f, z + 1.3f, C(0xf2b61e, Gloss));
            Pane4(V(tx - 0.45f, 2.4f, z + 1.11f), Vector3.Right, Vector3.Back, 0.9f, 1.8f, new Color(1, 0.2f, 0, Alpha(Glass)));
            Pane4(V(tx + 0.45f, 2.4f, z - 1.11f), Vector3.Left, Vector3.Forward, 0.9f, 1.8f, new Color(1, 0.2f, 0, Alpha(Glass)));
            var m = _k.Mark();
            _k.Lathe(V(tx, 0, z), new[] { (1.9f, 7.5f), (0.5f, 9.6f), (0f, 10.8f) }, 8, red, phase: Mathf.Pi / 8);
            Wedges(m, V(tx, 0, z), 8, new[] { blue, cream }, Mathf.Pi / 8);
            _k.Tube(V(tx, 10.7f, z), V(tx, 12.6f, z), 0.05f, 4, White, caps: false);
            foreach (var n in new[] { Vector3.Back, Vector3.Forward })
                _k.Tri(V(tx, 12.6f, z), V(tx, 11.8f, z), V(tx + 1.5f, 12.2f, z), n, C(0xf2b61e, Gloss));
            TicketBooth(s * 9.6f, z, s < 0 ? 0x22b3a6u : 0xf08a3cu);
            Bunting(V(tx + s * 1.1f, 6.6f, z), V(s * 9.6f, 5.0f, z), 6, 0.5f);
            Bunting(V(s * 9.6f, 5.0f, z), V(s * 15.5f, 2.3f, z), 7, 0.4f);
            _g.Fan(V(s * 9.6f, 0.14f, z + 2.6f), 5f, 12, new Color(0.62f, 0.46f, 0.28f), Colors.Black);
        }
        // arch with a lit rim and a blank sun medallion
        for (var i = 0; i < 12; i++)
        {
            Vector3 A(int j) { var a = Mathf.Pi * j / 12; return V(-Mathf.Cos(a) * 4.3f, 5.3f + Mathf.Sin(a) * 2.6f, z); }
            _k.Beam(A(i), A(i + 1), 1.0f, 0.9f, i % 2 == 0 ? blue : C(0xf2b61e));
            Bulb(A(i) * 0.5f + A(i + 1) * 0.5f + V(0, 0, 0.62f) + Up * 0.1f, C(Candy[i % Candy.Length], Lamp), 0.2f);
            Bulb(A(i) * 0.5f + A(i + 1) * 0.5f + V(0, 0, -0.62f) + Up * 0.1f, C(Candy[i % Candy.Length], Lamp), 0.2f);
        }
        _k.Tube(V(0, 8.6f, z - 0.35f), V(0, 8.6f, z + 0.35f), 1.25f, 12, C(0xffd66a, Lamp));
        _k.Tube(V(0, 8.6f, z - 0.3f), V(0, 8.6f, z + 0.3f), 1.5f, 12, red);
        foreach (var tx in new[] { -2.2f, 0f, 2.2f })
        {
            Box(tx - 0.18f, 0, z - 0.6f, tx + 0.18f, 1.05f, z + 0.6f, C(0x9aa0a6, Metal));
            Box(tx - 0.2f, 1.05f, z - 0.62f, tx + 0.2f, 1.15f, z + 0.62f, red);
        }
        _g.Fan(V(0, 0.14f, z), 9f, 16, new Color(0.62f, 0.5f, 0.32f), Colors.Black, 1.3f, 0.9f);
    }

    private static void PedalBoat(float x, float z, float yaw, uint paint)
    {
        var m = _k.Mark();
        _k.Lathe(V(0, 0, 0), new[] { (0.5f, 0f), (0.72f, 0.4f), (0.6f, 0.4f) }, 8, C(paint, Gloss), sx: 1.9f, capBottom: false);
        Box(-0.8f, 0.3f, -0.45f, 0.5f, 0.42f, 0.45f, White);
        Box(-0.75f, 0.42f, -0.4f, -0.55f, 0.85f, 0.4f, C(paint, Gloss));
        _k.Place(m, V(x, 0.1f, z), yaw);
    }

    private static void AmusementPark()
    {
        const float e = 35.3f;
        var paving = C(0xe2d4b6, Concrete);
        Lot(35.6f, paving, Conc);

        // --- lawns round the big rides, the plaza and its avenue
        Rect(-e, -e, 9.2f, -29.2f, 0.055f, Lawn);
        Rect(-e, -29.2f, -31.6f, 29.6f, 0.055f, Lawn);
        Rect(9.2f, -e, e, -4.4f, 0.055f, Lawn);
        Rect(22.6f, 4.6f, e, 20.2f, 0.055f, Lawn);
        Rect(-e, 29.6f, -11.2f, e, 0.055f, Lawn);
        Rect(11.2f, 29.6f, 17.2f, e, 0.055f, Lawn);
        var pc = V(-0.5f, 0, -10.6f);
        float PondR(float a) => 4.6f + 0.7f * Mathf.Sin(2 * a + 0.4f) + 0.45f * Mathf.Sin(3 * a + 1.1f);
        _k.Blob(pc + Up * 0.055f, a => PondR(a) * 1.15f + 2.6f, 28, Lawn);
        var terra = C(0xd98f6c, Concrete);
        Rect(-2.6f, 11f, 2.6f, 33f, 0.07f, terra);
        _k.Disc(V(0, 0.07f, 5f), 7.6f, 28, terra);
        for (var i = 0; i < 8; i++)
            _k.Arc(V(0, 0.08f, 5f), 3.6f, 6.4f, Mathf.Tau * i / 8, Mathf.Tau * (i + 1) / 8, 4, C(i % 2 == 0 ? 0xf2d08au : 0x8fc9d8u, Concrete));
        _k.Arc(V(0, 0.085f, 5f), 6.4f, 6.8f, 0, Mathf.Tau, 28, C(0xf6ecd6, Concrete));
        Fountain(0, 5f, 2.7f);
        _g.Fan(V(0, 0.14f, 5f), 8f, 16, new Color(0.35f, 0.5f, 0.6f), Colors.Black);

        // --- pond with pedal boats and lily pads
        _k.Blob(pc + Up * 0.08f, a => PondR(a) + 0.6f, 28, Sand);
        _k.Blob(pc + Up * 0.11f, PondR, 28, C(0x3f93b8, Water));
        _k.Blob(pc + Up * 0.12f, a => PondR(a) * 0.55f, 20, C(0x3a8aad, Water));
        PedalBoat(pc.X + 1.6f, pc.Z + 0.8f, 30, 0xf2b61e);
        PedalBoat(pc.X - 1.8f, pc.Z - 1.2f, 140, 0xe8455a);
        for (var i = 0; i < 6; i++)
        {
            float a = R(0, 6.28f), d = R(0.65f, 0.9f) * PondR(a);
            _k.Disc(pc + V(Mathf.Cos(a) * d, 0.14f, Mathf.Sin(a) * d), R(0.3f, 0.45f), 7, C(0x4f9a4a, Leaf));
        }

        // --- the rides
        FerrisWheel(-16f, -23.5f);
        Coaster(22.5f, -17.5f);
        _k.Disc(V(-21f, 0.065f, -1f), 7.4f, 24, terra);
        MerryGoRound(-21f, -1f);
        BigTop(-21.5f, 19.6f, 8f);
        _k.Disc(V(14.5f, 0.065f, 12.5f), 7.2f, 24, C(0xf2d08a, Concrete));
        SwingRide(14.5f, 12.5f);
        Rect(22.6f, 9.8f, 31.2f, 12.4f, 0.07f, paving);
        DropTower(28.5f, 11f);

        // --- entrance, stalls along the avenue
        FunGate(33.4f);
        Stall(-8.6f, 13.4f, 90, 0x2f8fd0, 0xe8455a);
        Stall(-8.6f, 26.2f, 90, 0xf08a3c, 0x22b3a6);
        Stall(8.6f, 25.4f, -90, 0x3fae6a, 0xf2b61e);
        Stall(6.2f, -21.4f, 0, 0xe8455a, 0x2f8fd0);
        Stall(-10.6f, 7.0f, 130, 0x9a6fd6, 0xf2b61e);

        // --- lamp posts with strings of bulbs over the avenue; coloured lamps on the paths
        float[] lz = { 13.6f, 19.2f, 24.8f, 30.2f };
        for (var i = 0; i < lz.Length; i++)
            foreach (var s in new[] { -1f, 1f })
            {
                FunLamp(s * 3.7f, lz[i], Candy[(i * 2 + (s > 0 ? 1 : 0)) % Candy.Length], 5.2f);
                if (i + 1 < lz.Length) StringLights(V(s * 3.7f, 5.2f, lz[i]), V(-s * 3.7f, 5.2f, lz[i + 1]), 7, 0.9f, i * 3);
            }
        var k = 0;
        foreach (var (lx, lzz) in new[] { (-7.4f, 0.6f), (7.4f, 0.6f), (-13.4f, 10f), (-13.4f, -9.6f), (-7.6f, -17.4f), (-25f, -17.6f), (8.6f, -5.4f), (13.6f, 3.4f), (31.4f, 3.2f), 
                     (21.6f, 19.4f), (-30f, 8.4f), (-28.6f, -8f), (7.6f, 18.4f), (-9.4f, 30.6f) })
            FunLamp(lx, lzz, Candy[k++ % Candy.Length]);
        StringLights(V(-7.4f, 4.2f, 0.6f), V(-13.4f, 4.2f, -9.6f), 8, 0.8f);
        StringLights(V(7.4f, 4.2f, 0.6f), V(13.6f, 4.2f, 3.4f), 6, 0.6f, 3);
        StringLights(V(-7.6f, 4.2f, -17.4f), V(-13.4f, 4.2f, -9.6f), 7, 0.7f, 5);

        // --- car park corner
        Rect(18f, 21.6f, e, e, 0.07f, Asph);
        ParkingRow(18.8f, 22.2f, 6, 1, 0.7f);
        for (var i = 0; i < 3; i++) Rect(24.2f + i * 3.4f, 31.3f, 26.2f + i * 3.4f, 31.5f, 0.09f, Yellow);
        StreetLamp(18.6f, 28.4f, 0, 6f);

        // --- benches, flower beds, hedges, trees
        Bench(-5.6f, 10.2f, 150, 0x2f8fd0);
        Bench(5.6f, 10.2f, -150, 0xe8455a);
        Bench(-7.6f, 3.6f, 80, 0xf2b61e);
        Bench(5.2f, -4.6f, 200, 0x3fae6a);
        Bench(-12.4f, -16.6f, 0, 0xe8455a);
        Bench(4.6f, 30.6f, -90, 0x22b3a6);
        FlowerBed(-5.4f, 30.4f, 1.1f, Blooms, 1, 1.4f);
        Tree(5.4f, 15.4f, 0.6f, 4);
        Tree(14.2f, 32.6f, 0.7f, 4);
        FlowerBed(-22f, 32.4f, 1.1f, Blooms, 1.6f, 1);
        FlowerBed(29f, 17f, 1.1f, Blooms, 1.5f, 1);
        Hedge(22.8f, 20.6f, 34.6f, 20.6f, 1.0f, 0.8f);
        Hedge(-34.4f, 30f, -11.6f, 30f, 0.9f, 0.8f);
        foreach (var (tx, tz, ty) in new[] { (-32.6f, -32.4f, 0), (-26f, -33f, 1), (-19f, -33.2f, 1), (-12f, -33f, 3), (-5f, -32.8f, 1), (2.4f, -32.4f, 0),
                     (-33.4f, -24f, 1), (-33.4f, -12f, 0), (-33.6f, 4.6f, 3), (-33.2f, 27f, 1), (-30f, 32.6f, 0), (-14.6f, 32.6f, 3),
                     (22.5f, -27.5f, 1), (20f, -24.6f, 1), (24.6f, -24.2f, 4), (22.5f, -9.6f, 4), (20.6f, -11.6f, 4), (33.4f, -32.8f, 0), (11.6f, -33f, 2),
                     (33.2f, 6.4f, 0), (33.4f, 15f, 3), (24.6f, 6.4f, 4), (12.4f, 32.4f, 0), (6.6f, -8.4f, 3), (-6.4f, -15.4f, 0), (4.6f, -15.6f, 4), (-7f, -6.4f, 4) })
            Tree(tx, tz, R(0.8f, 1.05f), ty);

        // --- railings round the park, open at the gate and the car park
        var rail = C(0x1f6f78, Metal);
        Fence(-e, -e, e, -e, rail, 2f);
        Fence(-e, -e, -e, e, rail, 2f);
        Fence(e, -e, e, e, rail, 2f);
        Fence(-e, e, -11f, e, rail, 2f);
        Fence(11f, e, 17.8f, e, rail, 2f);
        Fence(17.8f, 21.4f, 17.8f, 28.6f, rail, 2f);
        Fence(17.8f, 31.4f, 17.8f, e, rail, 2f);
        Fence(17.8f, 21.4f, 22.4f, 21.4f, rail, 2f);
    }
}
