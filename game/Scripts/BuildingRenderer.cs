using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Procedural buildings from (zone, level, seed): houses, apartments, towers, shops, offices, factories, plants.</summary>
public partial class BuildingRenderer : Node3D
{
    private struct Inst
    {
        public Transform3D T;
        public Color C;
        public Color Custom;
    }

    // small add-ons (balconies, rooftop units, hedges, trash...) live in per-chunk MultiMeshes that are only drawn near the camera
    private sealed class DetailChunk
    {
        public readonly List<Inst> Bodies = new(), Cyl = new();
        public readonly List<Transform3D> Trash = new();
        public MultiMesh? MBodies, MCyl, MTrash;
    }

    private const int ChunkCells = 8;
    private const int ChunksPerSide = (Grid.Size + ChunkCells - 1) / ChunkCells;
    private readonly DetailChunk[] _detail = new DetailChunk[ChunksPerSide * ChunksPerSide];
    // per detail MultiMesh: a shadow-casting instance up close and a shadowless one that fades out further away
    private readonly List<(MultiMeshInstance3D near, MultiMeshInstance3D far)> _detailNodes = new();
    private Mesh _bodyMesh = null!, _cylMesh = null!, _trashMesh = null!;

    private readonly List<Inst> _bodies = new(), _roofs = new(), _cyl = new(), _pads = new(), _zones = new();
    private readonly List<Transform3D> _stations = new();
    private MultiMesh _mStations = null!, _mSewage = null!, _mDumps = null!;
    private readonly List<Transform3D> _sewage = new(), _dumps = new();
    private readonly List<Transform3D> _plants = new(), _pumps = new(), _warnPower = new(), _warnWater = new();
    private MultiMesh _mBodies = null!, _mRoofs = null!, _mCyl = null!, _mPads = null!, _mZones = null!;
    private MultiMesh _mPlants = null!, _mPumps = null!, _mWarnPower = null!, _mWarnWater = null!;
    private int _version = -1;

    public override void _Ready()
    {
        var unit = new MeshKit();
        unit.Box(new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 1, 0.5f), Colors.White);
        _mBodies = NewMulti(_bodyMesh = unit.ToMesh(Shaders.BuildingMaterial()), custom: true);

        var roof = new MeshKit();
        roof.GableRoof(-0.5f, -0.5f, 0.5f, 0.5f, 0, 1, Colors.White);
        _mRoofs = NewMulti(roof.ToMesh(Shaders.TexturedMaterial("roof", 3.2f, 0.7f, 0.7f)));

        var cyl = new MeshKit();
        cyl.Prism(Vector3.Zero, 0.5f, 0.5f, 1, 12, Colors.White);
        _mCyl = NewMulti(_cylMesh = cyl.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f)));

        var pad = new MeshKit();
        pad.FlatRect(-11.5f, -11.5f, 11.5f, 11.5f, 0.03f, Colors.White);
        _mPads = NewMulti(pad.ToMesh(Shaders.TexturedMaterial("concrete", 5f, 0.4f, 0.3f)), shadow: false);
        var zone = new MeshKit();
        zone.FlatRect(-10.5f, -10.5f, 10.5f, 10.5f, 0.05f, Colors.White);
        _mZones = NewMulti(zone.ToMesh(Shaders.VertexColor(0.9f, unshaded: false, transparent: true)), shadow: false);

        _mPlants = NewMulti(PlantMesh());
        _mPumps = NewMulti(PumpMesh());
        _mStations = NewMulti(StationMesh());
        _mSewage = NewMulti(SewageMesh());
        _mDumps = NewMulti(DumpMesh());
        _trashMesh = TrashMesh();
        for (var i = 0; i < _detail.Length; i++) _detail[i] = new DetailChunk();
        Settings.Changed += ApplyDetailRange;

        var quad = new QuadMesh { Size = new Vector2(1, 1) };
        var pm = Shaders.Make(Shaders.Billboard);
        pm.SetShaderParameter("tex", Icons.Texture("power", 64, Palette.Power));
        quad.Material = pm;
        _mWarnPower = NewMulti(quad, shadow: false);
        var quad2 = new QuadMesh { Size = new Vector2(1, 1) };
        var wm = Shaders.Make(Shaders.Billboard);
        wm.SetShaderParameter("tex", Icons.Texture("water", 64, Palette.Water));
        quad2.Material = wm;
        _mWarnWater = NewMulti(quad2, shadow: false);
    }

    public override void _ExitTree() => Settings.Changed -= ApplyDetailRange;

    private static void DetailRange(out float shadowEnd, out float end)
    {
        end = Settings.Quality switch { 0 => 350, 1 => 500, 2 => 700, _ => 1000 };
        shadowEnd = end * 0.45f;
    }

    private static void SetRange(MultiMeshInstance3D near, MultiMeshInstance3D far)
    {
        DetailRange(out var shadowEnd, out var end);
        near.VisibilityRangeEnd = shadowEnd;
        far.VisibilityRangeBegin = shadowEnd;
        far.VisibilityRangeEnd = end;
        far.VisibilityRangeEndMargin = end * 0.15f;
    }

    private void ApplyDetailRange()
    {
        foreach (var (near, far) in _detailNodes) SetRange(near, far);
    }

    private MultiMesh NewDetail(Mesh mesh, bool custom = false)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = custom,
            Mesh = mesh,
        };
        var near = new MultiMeshInstance3D { Multimesh = mm };
        var far = new MultiMeshInstance3D
        {
            Multimesh = mm,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
        };
        SetRange(near, far);
        AddChild(near);
        AddChild(far);
        _detailNodes.Add((near, far));
        return mm;
    }

    private DetailChunk ChunkOf(Int2 c) => _detail[c.Y / ChunkCells * ChunksPerSide + c.X / ChunkCells];

    private static ArrayMesh PlantMesh()
    {
        var k = new MeshKit();
        var wall = new Color(0.72f, 0.7f, 0.66f);
        k.Box(new Vector3(-20, 0, -8), new Vector3(4, 14, 14), wall);
        k.Box(new Vector3(-18, 14, -6), new Vector3(-4, 18, 6), new Color(0.5f, 0.52f, 0.55f));
        k.Prism(new Vector3(13, 0, -9), 8, 5.5f, 30, 20, new Color(0.85f, 0.84f, 0.8f), cap: false);
        k.Prism(new Vector3(13, 0, 11), 8, 5.5f, 30, 20, new Color(0.85f, 0.84f, 0.8f), cap: false);
        k.Prism(new Vector3(-14, 18, 10), 1.2f, 1.0f, 26, 10, new Color(0.6f, 0.25f, 0.2f));
        return k.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));
    }

    private static ArrayMesh SewageMesh()
    {
        var k = new MeshKit();
        var concrete = new Color(0.74f, 0.73f, 0.7f);
        var water = new Color(0.42f, 0.5f, 0.36f);
        foreach (var (x, z) in new[] { (-10f, -10f), (10f, -10f), (-10f, 10f) })
        {
            k.Prism(new Vector3(x, 0, z), 8.5f, 8.5f, 2.6f, 28, concrete);
            k.Prism(new Vector3(x, 2.6f, z), 7.6f, 7.6f, 0.05f, 28, water);
            k.Box(new Vector3(x - 7.6f, 2.8f, z - 0.3f), new Vector3(x + 7.6f, 3.2f, z + 0.3f), new Color(0.45f, 0.47f, 0.5f));
        }
        k.Box(new Vector3(4, 0, 4), new Vector3(20, 7, 18), new Color(0.82f, 0.78f, 0.7f));
        k.Box(new Vector3(3.5f, 7, 3.5f), new Vector3(20.5f, 7.6f, 18.5f), new Color(0.55f, 0.42f, 0.3f));
        return k.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));
    }

    private static ArrayMesh DumpMesh()
    {
        var k = new MeshKit();
        var fence = new Color(0.45f, 0.5f, 0.42f);
        k.Box(new Vector3(-22, 0, -22), new Vector3(22, 2.2f, -21.4f), fence);
        k.Box(new Vector3(-22, 0, 21.4f), new Vector3(22, 2.2f, 22), fence);
        k.Box(new Vector3(-22, 0, -22), new Vector3(-21.4f, 2.2f, 22), fence);
        k.Prism(new Vector3(-6, 0, -4), 15, 4, 7, 9, new Color(0.5f, 0.46f, 0.38f));
        k.Prism(new Vector3(-9, 6.5f, -6), 3, 1, 2, 7, new Color(0.38f, 0.55f, 0.3f));
        k.Box(new Vector3(8, 0, 6), new Vector3(20, 6, 20), new Color(0.35f, 0.55f, 0.32f));
        k.Box(new Vector3(7.5f, 6, 5.5f), new Vector3(20.5f, 6.5f, 20.5f), new Color(0.82f, 0.82f, 0.78f));
        for (var i = 0; i < 4; i++)
            k.Box(new Vector3(9 + i * 2.8f, 0, 1.5f), new Vector3(11 + i * 2.8f, 2.2f, 4.5f), new Color(0.3f, 0.6f, 0.25f));
        return k.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));
    }

    private static ArrayMesh TrashMesh()
    {
        var k = new MeshKit();
        var bag = new Color(0.16f, 0.17f, 0.18f);
        k.Prism(new Vector3(0, 0, 0), 0.9f, 0.4f, 1.1f, 7, bag);
        k.Prism(new Vector3(1.4f, 0, 0.5f), 0.8f, 0.35f, 1.0f, 7, new Color(0.22f, 0.3f, 0.22f));
        k.Prism(new Vector3(0.6f, 0, 1.4f), 0.85f, 0.4f, 1.0f, 7, bag);
        k.Prism(new Vector3(0.7f, 0.9f, 0.6f), 0.7f, 0.3f, 0.8f, 7, new Color(0.3f, 0.3f, 0.34f));
        return k.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));
    }

    private static ArrayMesh StationMesh()
    {
        var k = new MeshKit();
        var blue = new Color(0.25f, 0.55f, 0.95f);
        k.Box(new Vector3(-9, 0, -7), new Vector3(9, 0.6f, 7), new Color(0.75f, 0.76f, 0.78f));
        k.Box(new Vector3(-6, 0.6f, -4), new Vector3(6, 4.2f, 4), new Color(0.55f, 0.72f, 0.85f));
        k.Box(new Vector3(-8, 4.2f, -6), new Vector3(8, 5.0f, 6), blue);
        k.Box(new Vector3(7, 0.6f, 4.5f), new Vector3(8, 8, 5.5f), blue);
        k.Box(new Vector3(6.4f, 7, 3.9f), new Vector3(8.6f, 9.2f, 6.1f), new Color(0.95f, 0.95f, 1f));
        return k.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));
    }

    private static ArrayMesh PumpMesh()
    {
        var k = new MeshKit();
        k.Prism(new Vector3(-8, 0, -6), 9, 9, 12, 24, new Color(0.45f, 0.65f, 0.85f));
        k.Prism(new Vector3(-8, 12, -6), 9, 0.5f, 3, 24, new Color(0.35f, 0.5f, 0.65f));
        k.Box(new Vector3(4, 0, -4), new Vector3(20, 8, 18), new Color(0.8f, 0.82f, 0.84f));
        k.Prism(new Vector3(12, 8, 7), 4, 4, 3, 16, new Color(0.3f, 0.55f, 0.8f));
        return k.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));
    }

    private MultiMesh NewMulti(Mesh mesh, bool custom = false, bool shadow = true)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = custom,
            Mesh = mesh,
        };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = mm,
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        });
        return mm;
    }

    private static Vector3 Center(Int2 c, int size = 1) =>
        new((c.X + size * 0.5f) * Grid.CellMeters, 0, (c.Y + size * 0.5f) * Grid.CellMeters);

    private static readonly Color[] SignColors =
    {
        new(0.85f, 0.25f, 0.2f), new(0.2f, 0.5f, 0.85f), new(0.95f, 0.7f, 0.15f), new(0.25f, 0.65f, 0.4f), new(0.6f, 0.3f, 0.7f),
    };

    private static float Rand(int seed, int salt)
    {
        unchecked
        {
            var h = (uint)(seed * 374761393 + salt * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }
    }

    public void Invalidate() => _version = -1;

    /// <summary>Rebuild when the city changed. Call under the sim lock.</summary>
    public void Sync(SimWorld w)
    {
        if (_version == w.CityVersion) return;
        _version = w.CityVersion;
        _bodies.Clear(); _roofs.Clear(); _cyl.Clear(); _pads.Clear(); _zones.Clear();
        _plants.Clear(); _pumps.Clear(); _stations.Clear(); _sewage.Clear(); _dumps.Clear(); _warnPower.Clear(); _warnWater.Clear();
        foreach (var ch in _detail) { ch.Bodies.Clear(); ch.Cyl.Clear(); ch.Trash.Clear(); }

        for (var i = 0; i < Grid.CellCount; i++)
        {
            var z = w.Zones[i];
            if (z == ZoneType.None || w.BuildingAt[i] >= 0) continue;
            var col = z switch { ZoneType.Residential => Palette.ZoneR, ZoneType.Commercial => Palette.ZoneC, _ => Palette.ZoneI };
            col = col.Darkened(0.25f);
            col.A = 0.22f;
            var c = Grid.FromIndex(i);
            if (w.LowDensity[i]) col = new Color(col.Lerp(Colors.White, 0.45f), col.A * 0.75f);
            _zones.Add(new Inst { T = new Transform3D(Basis.Identity, Center(c)), C = col });
            // empty zone next to a road that utilities do not reach: say why it is not growing
            for (var d = 0; d < 4; d++)
            {
                var n = Grid.Neighbor(i, d);
                if (n < 0 || w.Roads.Lanes[n] == 0) continue;
                var at = Center(c) + new Vector3(0, 6, 0);
                if (!w.PowerReaches(n)) _warnPower.Add(new Transform3D(Basis.Identity, at + new Vector3(-2.5f, 0, 0)));
                if (!w.WaterReaches(n)) _warnWater.Add(new Transform3D(Basis.Identity, at + new Vector3(2.5f, 0, 0)));
                break;
            }
        }

        foreach (var b in w.Buildings)
        {
            if (b is null) continue;
            if (b.Kind == BuildingKind.PowerPlant)
            {
                _plants.Add(new Transform3D(Basis.Identity, Center(b.Cell, 2)));
                _pads.Add(new Inst { T = new Transform3D(Basis.Identity.Scaled(new Vector3(2.05f, 1, 2.05f)), Center(b.Cell, 2)), C = new Color(0.5f, 0.5f, 0.48f) });
                continue;
            }
            if (b.Kind == BuildingKind.WaterPump)
            {
                _pumps.Add(new Transform3D(Basis.Identity, Center(b.Cell, 2)));
                _pads.Add(new Inst { T = new Transform3D(Basis.Identity.Scaled(new Vector3(2.05f, 1, 2.05f)), Center(b.Cell, 2)), C = new Color(0.52f, 0.55f, 0.52f) });
                continue;
            }
            if (b.Kind is BuildingKind.SewagePlant or BuildingKind.GarbageDump)
            {
                (b.Kind == BuildingKind.SewagePlant ? _sewage : _dumps).Add(new Transform3D(Basis.Identity, Center(b.Cell, 2)));
                _pads.Add(new Inst { T = new Transform3D(Basis.Identity.Scaled(new Vector3(2.05f, 1, 2.05f)), Center(b.Cell, 2)), C = new Color(0.5f, 0.5f, 0.46f) });
                continue;
            }
            if (b.TrashPile && !b.Abandoned && w.BuildingOn(b.Cell) == b && b.AccessCell >= 0)
            {
                // bags sit on the curb, between the lot and its road
                var road = Grid.FromIndex(b.AccessCell);
                var lot = Center(b.Cell);
                var curb = lot.Lerp(Center(road), 0.42f);
                ChunkOf(b.Cell).Trash.Add(new Transform3D(new Basis(Vector3.Up, Rand(b.Seed, 9) * Mathf.Tau), curb));
            }
            if (b.Kind == BuildingKind.MetroStation)
            {
                _stations.Add(new Transform3D(Basis.Identity, Center(b.Cell)));
                continue;
            }
            AddZoned(w, b);
        }

        Push(_mBodies, _bodies);
        Push(_mRoofs, _roofs);
        Push(_mCyl, _cyl);
        Push(_mPads, _pads);
        Push(_mZones, _zones);
        Push(_mPlants, _plants);
        Push(_mPumps, _pumps);
        Push(_mStations, _stations);
        Push(_mSewage, _sewage);
        Push(_mDumps, _dumps);
        foreach (var ch in _detail)
        {
            if (ch.MBodies is not null || ch.Bodies.Count > 0) Push(ch.MBodies ??= NewDetail(_bodyMesh, custom: true), ch.Bodies);
            if (ch.MCyl is not null || ch.Cyl.Count > 0) Push(ch.MCyl ??= NewDetail(_cylMesh), ch.Cyl);
            if (ch.MTrash is not null || ch.Trash.Count > 0) Push(ch.MTrash ??= NewDetail(_trashMesh), ch.Trash);
        }
        Push(_mWarnPower, _warnPower);
        Push(_mWarnWater, _warnWater);
    }

    private void AddZoned(SimWorld w, Building b)
    {
        var s = b.Seed;
        var center = Center(b.Cell);
        var dead = b.Abandoned ? 1f : 0f;
        // face the access road
        var yaw = 0f;
        if (b.AccessCell >= 0)
        {
            var a = Grid.FromIndex(b.AccessCell);
            if (a.X != b.Cell.X) yaw = Mathf.Pi / 2;
        }
        var basis = new Basis(Vector3.Up, yaw);
        var padColor = b.Zone switch
        {
            ZoneType.Residential => b.Level == 1 ? new Color(0.3f, 0.47f, 0.2f) : new Color(0.46f, 0.46f, 0.44f),
            ZoneType.Commercial => new Color(0.48f, 0.47f, 0.45f),
            _ => new Color(0.38f, 0.37f, 0.35f),
        };
        _pads.Add(new Inst { T = new Transform3D(Basis.Identity, center), C = padColor });

        var chunk = ChunkOf(b.Cell);

        void Box(List<Inst> to, Vector3 off, Vector3 size, Color col, float style)
        {
            var t = new Transform3D(basis, center + basis * off).ScaledLocal(size);
            to.Add(new Inst { T = t, C = col, Custom = new Color(style, s % 1000, dead, off.Y) });
        }

        // Body/Cyl make up the far silhouette; Detail/DetailCyl are dropped with distance
        void Body(Vector3 off, Vector3 size, Color col, float style) => Box(_bodies, off, size, col, style);
        void Detail(Vector3 off, Vector3 size, Color col) => Box(chunk.Bodies, off, size, col, 0);

        void Tube(List<Inst> to, Vector3 off, float r, float h, Color col)
        {
            var t = new Transform3D(basis, center + basis * off).ScaledLocal(new Vector3(r * 2, h, r * 2));
            to.Add(new Inst { T = t, C = b.Abandoned ? col.Darkened(0.5f) : col });
        }

        void Cyl(Vector3 off, float r, float h, Color col) => Tube(_cyl, off, r, h, col);
        void DetailCyl(Vector3 off, float r, float h, Color col) => Tube(chunk.Cyl, off, r, h, col);

        var slab = new Color(0.86f, 0.85f, 0.82f);
        var unitCol = new Color(0.72f, 0.73f, 0.74f);

        // floor-by-floor balconies on both long faces
        void Balconies(float width, float depth, float height, float floor)
        {
            for (var y = floor; y < height - 1.5f; y += floor)
            foreach (var side in new[] { -1f, 1f })
            {
                Detail(new Vector3(0, y, side * (depth / 2 + 0.6f)), new Vector3(width * 0.62f, 0.28f, 1.2f), slab);
                Detail(new Vector3(0, y + 0.28f, side * (depth / 2 + 1.15f)), new Vector3(width * 0.62f, 0.9f, 0.12f), slab.Darkened(0.08f));
            }
        }

        // rooftop clutter: AC units, a stair hut, maybe a water tank
        void Rooftop(float width, float depth, float height, int count)
        {
            for (var k = 0; k < count; k++)
            {
                var x = (Rand(s, 20 + k) - 0.5f) * (width - 4);
                var z = (Rand(s, 40 + k) - 0.5f) * (depth - 4);
                Detail(new Vector3(x, height, z), new Vector3(1.8f, 1.1f, 1.4f), unitCol);
            }
            if (Rand(s, 60) > 0.5f) DetailCyl(new Vector3(width * 0.25f, height, -depth * 0.2f), 1.4f, 3.2f, new Color(0.55f, 0.5f, 0.45f));
            // parapet lip
            Detail(new Vector3(0, height, -depth / 2 + 0.2f), new Vector3(width, 0.7f, 0.4f), slab);
            Detail(new Vector3(0, height, depth / 2 - 0.2f), new Vector3(width, 0.7f, 0.4f), slab);
        }

        switch (b.Zone, b.Level)
        {
            case (ZoneType.Residential, 1):
            {
                var wdt = 9 + Rand(s, 1) * 4;
                var dep = 8 + Rand(s, 2) * 2;
                var h = Rand(s, 3) > 0.5f ? 6.2f : 3.4f;
                var off = new Vector3((Rand(s, 4) - 0.5f) * 3, 0, -2);
                Body(off, new Vector3(wdt, h, dep), Palette.House(s), 1);
                var rt = new Transform3D(basis, center + basis * (off + new Vector3(0, h, 0))).ScaledLocal(new Vector3(wdt + 0.8f, 2.4f + Rand(s, 5) * 1.2f, dep + 0.8f));
                _roofs.Add(new Inst { T = rt, C = b.Abandoned ? new Color(0.25f, 0.25f, 0.25f) : Palette.Roof(s) });
                // chimney, a front step and a garden hedge around the lot
                Detail(off + new Vector3(wdt * 0.28f, h, dep * 0.12f), new Vector3(1.1f, 3.6f, 1.1f), new Color(0.6f, 0.38f, 0.3f));
                Detail(off + new Vector3(0, 0, dep / 2 + 0.6f), new Vector3(2.4f, 0.35f, 1.2f), slab);
                var hedge = new Color(0.22f, 0.4f, 0.18f);
                Detail(new Vector3(0, 0, 10.6f), new Vector3(9, 1.1f, 0.8f), hedge);
                Detail(new Vector3(-10.6f, 0, 0), new Vector3(0.8f, 1.1f, 21.6f), hedge);
                Detail(new Vector3(10.6f, 0, 0), new Vector3(0.8f, 1.1f, 21.6f), hedge);
                break;
            }
            case (ZoneType.Residential, 2):
            {
                var h = 10 + Rand(s, 3) * 12;
                Body(Vector3.Zero, new Vector3(18, h, 13), Palette.House(s).Darkened(0.05f), 4);
                Body(new Vector3(-5, h, 2), new Vector3(3, 2, 3), new Color(0.5f, 0.5f, 0.5f), 0);
                Balconies(18, 13, h, 3.1f);
                Rooftop(18, 13, h, 2);
                break;
            }
            case (ZoneType.Residential, _):
            {
                var h = 38 + Rand(s, 3) * 48;
                Body(Vector3.Zero, new Vector3(15, h, 15), Palette.Tower(s), 4);
                Body(new Vector3(0, h, 0), new Vector3(8, 4, 8), Palette.Tower(s).Darkened(0.2f), 0);
                Balconies(15, 15, h, 6.2f);
                Rooftop(15, 15, h, 3);
                break;
            }
            case (ZoneType.Commercial, 1):
            {
                var h = 4.5f + Rand(s, 3) * 3;
                Body(new Vector3(0, 0, -2), new Vector3(19, h, 13), Palette.Tower(s + 3).Lightened(0.1f), 2);
                Body(new Vector3(0, h - 0.6f, 5.2f), new Vector3(19, 0.5f, 2.2f), Palette.Roof(s), 0); // awning
                Detail(new Vector3(0, h + 0.2f, 4.1f), new Vector3(9, 1.8f, 0.4f), Palette.Pick(SignColors, s)); // shop sign
                Rooftop(19, 13, h, 3);
                break;
            }
            case (ZoneType.Commercial, 2):
            {
                var h = 18 + Rand(s, 3) * 22;
                Body(Vector3.Zero, new Vector3(18, h, 18), Palette.Tower(s), 2);
                Body(new Vector3(3, h, -3), new Vector3(6, 3, 6), new Color(0.45f, 0.45f, 0.47f), 0);
                Body(new Vector3(0, 0, 9.4f), new Vector3(18.6f, 4.2f, 0.8f), Palette.Pick(SignColors, s).Darkened(0.2f), 0); // street canopy
                Rooftop(18, 18, h, 4);
                break;
            }
            case (ZoneType.Commercial, _):
            {
                var h = 60 + Rand(s, 3) * 70;
                Body(Vector3.Zero, new Vector3(19, h, 19), Palette.Tower(s), 2);
                Body(new Vector3(0, h, 0), new Vector3(13, h * 0.18f, 13), Palette.Tower(s).Lightened(0.08f), 2);
                DetailCyl(new Vector3(0, h * 1.18f, 0), 0.4f, 10, new Color(0.7f, 0.7f, 0.72f));
                break;
            }
            case (ZoneType.Industrial, 1):
            {
                var h = 7 + Rand(s, 3) * 2;
                Body(new Vector3(0, 0, -1), new Vector3(20, h, 15), Palette.Factory(s), 3);
                Detail(new Vector3(-4, 0, 7.2f), new Vector3(8, 1.2f, 2.4f), slab.Darkened(0.2f)); // loading dock
                Rooftop(20, 15, h, 2);
                Cyl(new Vector3(7, 0, 6), 1.0f, 17, new Color(0.62f, 0.3f, 0.22f));
                break;
            }
            case (ZoneType.Industrial, 2):
            {
                var h = 10 + Rand(s, 3) * 4;
                Body(new Vector3(-3, 0, 0), new Vector3(15, h, 20), Palette.Factory(s), 3);
                Cyl(new Vector3(7.5f, 0, -5), 3, 14, new Color(0.78f, 0.78f, 0.76f));
                Cyl(new Vector3(7.5f, 0, 3), 3, 14, new Color(0.78f, 0.78f, 0.76f));
                break;
            }
            default:
            {
                var h = 14 + Rand(s, 3) * 5;
                Body(Vector3.Zero, new Vector3(22, h, 21), Palette.Factory(s), 3);
                Body(new Vector3(-5, h, -4), new Vector3(8, 3, 8), new Color(0.5f, 0.5f, 0.5f), 0);
                Cyl(new Vector3(7, h, 6), 1.3f, 24, new Color(0.62f, 0.3f, 0.22f));
                break;
            }
        }

        if (!b.Abandoned && !b.HasUtilities)
        {
            var at = center + new Vector3(0, 12 + b.Level * 8, 0);
            if (!b.Powered) _warnPower.Add(new Transform3D(Basis.Identity, at + new Vector3(-2.5f, 0, 0)));
            if (!b.Watered) _warnWater.Add(new Transform3D(Basis.Identity, at + new Vector3(2.5f, 0, 0)));
        }
    }

    private static void Push(MultiMesh mm, List<Inst> list)
    {
        mm.InstanceCount = list.Count;
        for (var i = 0; i < list.Count; i++)
        {
            mm.SetInstanceTransform(i, list[i].T);
            mm.SetInstanceColor(i, list[i].C);
            if (mm.UseCustomData) mm.SetInstanceCustomData(i, list[i].Custom);
        }
    }

    private static void Push(MultiMesh mm, List<Transform3D> list)
    {
        mm.InstanceCount = list.Count;
        for (var i = 0; i < list.Count; i++)
        {
            mm.SetInstanceTransform(i, list[i]);
            mm.SetInstanceColor(i, Colors.White);
        }
    }
}
