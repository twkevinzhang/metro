using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Procedural zoned buildings from (zone, level, seed): houses, apartments, towers, shops, offices, factories.</summary>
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
    private MultiMesh _mBodies = null!, _mRoofs = null!, _mCyl = null!, _mPads = null!, _mZones = null!;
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

        _trashMesh = TrashMesh();
        for (var i = 0; i < _detail.Length; i++) _detail[i] = new DetailChunk();
        Settings.Changed += ApplyDetailRange;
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
        }

        foreach (var b in w.Buildings)
        {
            if (b is null) continue;
            if (b.Kind != BuildingKind.Zoned) continue;   // plants, schools, parks, stations: see CivicRenderer
            if (b.TrashPile && !b.Abandoned && w.BuildingOn(b.Cell) == b && b.AccessCell >= 0)
            {
                // bags sit on the curb, between the lot and its road
                var road = Grid.FromIndex(b.AccessCell);
                var lot = Center(b.Cell);
                var curb = lot.Lerp(Center(road), 0.42f);
                ChunkOf(b.Cell).Trash.Add(new Transform3D(new Basis(Vector3.Up, Rand(b.Seed, 9) * Mathf.Tau), curb));
            }
            AddZoned(w, b);
        }

        Push(_mBodies, _bodies);
        Push(_mRoofs, _roofs);
        Push(_mCyl, _cyl);
        Push(_mPads, _pads);
        Push(_mZones, _zones);
        foreach (var ch in _detail)
        {
            if (ch.MBodies is not null || ch.Bodies.Count > 0) Push(ch.MBodies ??= NewDetail(_bodyMesh, custom: true), ch.Bodies);
            if (ch.MCyl is not null || ch.Cyl.Count > 0) Push(ch.MCyl ??= NewDetail(_cylMesh), ch.Cyl);
            if (ch.MTrash is not null || ch.Trash.Count > 0) Push(ch.MTrash ??= NewDetail(_trashMesh), ch.Trash);
        }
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
