using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Unit meshes the zoned buildings are assembled from.</summary>
internal enum Part { Box, Cyl, Gable, Hip, Pyramid, Frustum, Shed, Vault, Blob }

internal struct Inst
{
    public Transform3D T;
    public Color C;
    public Color Custom;
}

internal sealed class PartSet
{
    public const int Kinds = 9;
    public readonly List<Inst>[] L = new List<Inst>[Kinds];

    public PartSet()
    {
        for (var i = 0; i < Kinds; i++) L[i] = new List<Inst>();
    }

    public void Clear()
    {
        foreach (var l in L) l.Clear();
    }
}

/// <summary>
/// Procedural zoned buildings from (zone, level, seed): the instancing, the far/near split and the zone tiles.
/// The designs themselves are in <see cref="ZonedLot"/>.
/// </summary>
public partial class BuildingRenderer : Node3D
{
    // small add-ons (balconies, rooftop units, garden trees, cars, trash...) live in per-chunk MultiMeshes that are only drawn near the camera
    private sealed class DetailChunk
    {
        public readonly PartSet Parts = new();
        public readonly MultiMesh?[] M = new MultiMesh?[PartSet.Kinds];
        public readonly List<Transform3D> Trash = new();
        public MultiMesh? MTrash;
    }

    private const int ChunkCells = 8;
    private const int ChunksPerSide = (Grid.Size + ChunkCells - 1) / ChunkCells;
    private readonly DetailChunk[] _detail = new DetailChunk[ChunksPerSide * ChunksPerSide];
    // per detail MultiMesh: a shadow-casting instance up close and a shadowless one that fades out further away
    private readonly List<(MultiMeshInstance3D near, MultiMeshInstance3D far)> _detailNodes = new();
    private readonly Mesh[] _meshes = new Mesh[PartSet.Kinds];
    private Mesh _trashMesh = null!;

    // the far silhouette: always drawn
    private readonly PartSet _far = new();
    private readonly MultiMesh[] _mFar = new MultiMesh[PartSet.Kinds];
    private readonly List<Inst> _pads = new(), _zones = new();
    private MultiMesh _mPads = null!, _mZones = null!;
    private readonly ZonedLot _lot = new();
    private int _version = -1;

    public override void _Ready()
    {
        BuildMeshes();
        for (var i = 0; i < PartSet.Kinds; i++) _mFar[i] = NewMulti(_meshes[i], custom: true);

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

    private void BuildMeshes()
    {
        var w = Colors.White;
        var wallMark = new Color(1, 1, 1, 0);   // faces the roof shader paints in the wall colour
        var roofMat = Shaders.RoofMaterial();
        var centre = new Vector3(0, 0.3f, 0);

        // faces of the roof shapes: the normal is taken from the corners and turned outwards
        void Q(MeshKit k, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var n = (b - a).Cross(c - a).Normalized();
            if (n.Dot((a + b + c + d) / 4 - centre) < 0) n = -n;
            k.Quad(a, b, c, d, n, w);
        }

        void T(MeshKit k, Vector3 a, Vector3 b, Vector3 c, bool wall = false)
        {
            var n = (b - a).Cross(c - a).Normalized();
            if (n.Dot((a + b + c) / 3 - centre) < 0) n = -n;
            k.Tri(a, b, c, n, wall ? wallMark : w);
        }

        const float h = 0.5f;
        Vector3 p00 = new(-h, 0, -h), p10 = new(h, 0, -h), p11 = new(h, 0, h), p01 = new(-h, 0, h);

        var box = new MeshKit();
        box.Box(new Vector3(-h, 0, -h), new Vector3(h, 1, h), w);
        _meshes[(int)Part.Box] = box.ToMesh(Shaders.BuildingMaterial());

        var cyl = new MeshKit();
        cyl.Prism(Vector3.Zero, h, h, 1, 12, w);
        _meshes[(int)Part.Cyl] = cyl.ToMesh(Shaders.TexturedMaterial("concrete", 4f, 0.35f, 0.4f));

        var gable = new MeshKit();   // ridge along X
        Vector3 g0 = new(-h, 1, 0), g1 = new(h, 1, 0);
        Q(gable, p00, p10, g1, g0);
        Q(gable, p01, p11, g1, g0);
        T(gable, p00, p01, g0, true);
        T(gable, p10, p11, g1, true);
        _meshes[(int)Part.Gable] = gable.ToMesh(roofMat);

        var hip = new MeshKit();     // short ridge along X
        Vector3 h0 = new(-0.2f, 1, 0), h1 = new(0.2f, 1, 0);
        Q(hip, p00, p10, h1, h0);
        Q(hip, p01, p11, h1, h0);
        T(hip, p00, p01, h0);
        T(hip, p10, p11, h1);
        _meshes[(int)Part.Hip] = hip.ToMesh(roofMat);

        var pyr = new MeshKit();
        var apex = new Vector3(0, 1, 0);
        T(pyr, p00, p10, apex);
        T(pyr, p10, p11, apex);
        T(pyr, p11, p01, apex);
        T(pyr, p01, p00, apex);
        _meshes[(int)Part.Pyramid] = pyr.ToMesh(roofMat);

        var fr = new MeshKit();      // mansard: the top is 60 % of the base
        const float t = 0.3f;
        Vector3 t00 = new(-t, 1, -t), t10 = new(t, 1, -t), t11 = new(t, 1, t), t01 = new(-t, 1, t);
        Q(fr, p00, p10, t10, t00);
        Q(fr, p10, p11, t11, t10);
        Q(fr, p11, p01, t01, t11);
        Q(fr, p01, p00, t00, t01);
        fr.Quad(t00, t10, t11, t01, Vector3.Up, w);
        _meshes[(int)Part.Frustum] = fr.ToMesh(roofMat);

        var shed = new MeshKit();    // one slope, high at the back (-Z), falling to the front
        Vector3 s0 = new(-h, 1, -h), s1 = new(h, 1, -h);
        Q(shed, s0, s1, p11, p01);
        shed.Quad(p00, p10, s1, s0, Vector3.Forward, wallMark);
        shed.Tri(p00, p01, s0, Vector3.Left, wallMark);
        shed.Tri(p10, p11, s1, Vector3.Right, wallMark);
        _meshes[(int)Part.Shed] = shed.ToMesh(roofMat);

        var vault = new MeshKit();   // half barrel, axis along X
        const int seg = 6;
        for (var i = 0; i < seg; i++)
        {
            float a0 = Mathf.Pi * i / seg, a1 = Mathf.Pi * (i + 1) / seg;
            Vector3 v0 = new(0, Mathf.Sin(a0), h * Mathf.Cos(a0)), v1 = new(0, Mathf.Sin(a1), h * Mathf.Cos(a1));
            Q(vault, v0 + new Vector3(-h, 0, 0), v0 + new Vector3(h, 0, 0), v1 + new Vector3(h, 0, 0), v1 + new Vector3(-h, 0, 0));
            vault.Tri(new Vector3(-h, 0, 0), v0 + new Vector3(-h, 0, 0), v1 + new Vector3(-h, 0, 0), Vector3.Left, wallMark);
            vault.Tri(new Vector3(h, 0, 0), v0 + new Vector3(h, 0, 0), v1 + new Vector3(h, 0, 0), Vector3.Right, wallMark);
        }
        _meshes[(int)Part.Vault] = vault.ToMesh(roofMat);

        // tree canopy: a faceted ball standing on the origin
        var blob = new MeshKit();
        var phi = (1 + Mathf.Sqrt(5)) / 2;
        Vector3[] iv =
        {
            new(-1, phi, 0), new(1, phi, 0), new(-1, -phi, 0), new(1, -phi, 0), new(0, -1, phi), new(0, 1, phi),
            new(0, -1, -phi), new(0, 1, -phi), new(phi, 0, -1), new(phi, 0, 1), new(-phi, 0, -1), new(-phi, 0, 1),
        };
        int[] it =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        var up = new Vector3(0, h, 0);
        for (var i = 0; i < it.Length; i += 3)
        {
            Vector3 a = iv[it[i]].Normalized() * h, b = iv[it[i + 1]].Normalized() * h, c = iv[it[i + 2]].Normalized() * h;
            blob.Tri(a + up, b + up, c + up, (a + b + c).Normalized(), w);
        }
        _meshes[(int)Part.Blob] = blob.ToMesh(Shaders.Make(Shaders.Clay(Shaders.Foliage, origin: true, tone: 0.9f, tint: 0.5f)));
    }

    private static void DetailRange(out float shadowEnd, out float end)
    {
        end = Settings.Quality switch { 0 => 350, 1 => 500, _ => 1000 };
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

    internal static Vector3 Center(Int2 c, int size = 1) =>
        new((c.X + size * 0.5f) * Grid.CellMeters, 0, (c.Y + size * 0.5f) * Grid.CellMeters);

    internal static float Rand(int seed, int salt)
    {
        unchecked
        {
            var h = (uint)(seed * 374761393 + salt * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }
    }

    /// <summary>The tint over land nothing stands on yet; maps that colour the land themselves do without it.</summary>
    public bool ShowZones = true;

    public void Invalidate() => _version = -1;

    private readonly int[] _before = new int[PartSet.Kinds];
    private readonly Dictionary<int, Vector3> _tops = new();
    private static readonly Dictionary<BuildingKind, float> Roofs = new();

    /// <summary>The top of the tallest part just added that is more than a mast or a chimney.</summary>
    private Vector3 Crown(Building b)
    {
        var best = Center(b.Cell) + new Vector3(0, 3, 0);
        for (var i = 0; i < PartSet.Kinds; i++)
            for (var k = _before[i]; k < _far.L[i].Count; k++)
            {
                var t = _far.L[i][k].T;
                var top = t * new Vector3(0, 1, 0);
                if (top.Y > best.Y && t.Basis.X.Length() > 3.5f && t.Basis.Z.Length() > 3.5f) best = top;
            }
        return best;
    }

    /// <summary>Where something that points at a building should touch it: its roof as it is drawn, or the ground where nothing stands.</summary>
    public Vector3 TopOf(int id, BuildingKind kind, Int2 cell, int size)
    {
        if (id >= 0 && kind == BuildingKind.Zoned) return _tops.TryGetValue(id, out var top) ? top : Center(cell) + new Vector3(0, 3, 0);
        if (id < 0) return Center(cell, size);
        if (!Roofs.TryGetValue(kind, out var roof))
        {
            var hit = Models.Build(kind).GenerateTriangleMesh().IntersectRay(new Vector3(0.1f, 500, 0.1f), Vector3.Down);
            Roofs[kind] = roof = hit.Count > 0 ? hit["position"].AsVector3().Y : 0;
        }
        return Center(cell, size) + new Vector3(0, roof, 0);
    }

    public Vector3 TopOf(Building b) => TopOf(b.Id, b.Kind, b.Cell, b.Size);

    /// <summary>Rebuild when the city changed. Call under the sim lock.</summary>
    public void Sync(SimWorld w)
    {
        _mZones.VisibleInstanceCount = ShowZones ? -1 : 0;
        if (_version == w.CityVersion) return;
        _version = w.CityVersion;
        _far.Clear(); _pads.Clear(); _zones.Clear();
        foreach (var ch in _detail) { ch.Parts.Clear(); ch.Trash.Clear(); }
        _tops.Clear();

        for (var i = 0; i < Grid.CellCount; i++)
        {
            var z = w.Zones[i];
            if (z == ZoneType.None || w.BuildingAt[i] >= 0) continue;
            var col = z switch { ZoneType.Residential => Palette.ZoneR, ZoneType.Commercial => Palette.ZoneC, _ => Palette.Industry(w.Industry[i]) };
            col = col.Darkened(0.25f);
            col.A = z == ZoneType.Industrial ? 0.34f : 0.22f;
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
            for (var i = 0; i < PartSet.Kinds; i++) _before[i] = _far.L[i].Count;
            var pad = _lot.Build(b, _far, ChunkOf(b.Cell).Parts, Faces.Of(w, b));
            _tops[b.Id] = Crown(b);
            _pads.Add(new Inst { T = new Transform3D(Basis.Identity, Center(b.Cell)), C = pad });
        }

        for (var i = 0; i < PartSet.Kinds; i++) Push(_mFar[i], _far.L[i]);
        Push(_mPads, _pads);
        Push(_mZones, _zones);
        foreach (var ch in _detail)
        {
            for (var i = 0; i < PartSet.Kinds; i++)
                if (ch.M[i] is not null || ch.Parts.L[i].Count > 0)
                    Push(ch.M[i] ??= NewDetail(_meshes[i], custom: true), ch.Parts.L[i]);
            if (ch.MTrash is not null || ch.Trash.Count > 0) Push(ch.MTrash ??= NewDetail(_trashMesh), ch.Trash);
        }
    }

    /// <summary>Places on the walls and flat roofs of a zoned building, a storey apart, with the way each faces. Call under the sim lock.</summary>
    internal static List<(Vector3 At, Vector3 Out)> Openings(SimWorld w, Building b, int tries)
    {
        PartSet far = new(), near = new();
        new ZonedLot().Build(b, far, near, Faces.Of(w, b));
        var boxes = new List<(Transform3D T, Transform3D Back, Vector3 Size)>();
        foreach (var i in far.L[(int)Part.Box])
        {
            var size = new Vector3(i.T.Basis.X.Length(), i.T.Basis.Y.Length(), i.T.Basis.Z.Length());
            if (size.X > 2.5f && size.Y > 2.5f && size.Z > 2.5f) boxes.Add((i.T, i.T.AffineInverse(), size));
        }
        var found = new List<(Vector3, Vector3)>();
        for (var k = 0; k < tries && boxes.Count > 0; k++)
        {
            var (t, _, size) = boxes[(int)(Rand(b.Seed, 700 + k * 5) * 0.999f * boxes.Count)];
            float side = Rand(b.Seed, 701 + k * 5) * 4.6f, along = (Rand(b.Seed, 702 + k * 5) - 0.5f) * 0.88f;
            var storey = Mathf.Min(1.6f + 3.4f * (int)(Rand(b.Seed, 703 + k * 5) * Mathf.Max(1, (size.Y - 1) / 3.4f)), size.Y - 0.6f) / size.Y;
            var (at, way) = side switch
            {
                < 1 => (new Vector3(0.5f, storey, along), t.Basis.X),
                < 2 => (new Vector3(-0.5f, storey, along), -t.Basis.X),
                < 3 => (new Vector3(along, storey, 0.5f), t.Basis.Z),
                < 4 => (new Vector3(along, storey, -0.5f), -t.Basis.Z),
                _ => (new Vector3(along, 1, (Rand(b.Seed, 704 + k * 5) - 0.5f) * 0.88f), t.Basis.Y),
            };
            way = way.Normalized();
            var place = t * at;
            var free = place + way * 0.4f;
            // not where another part of the building stands against this one
            if (!boxes.Exists(o => o.Back * free is var p && Mathf.Abs(p.X) < 0.5f && Mathf.Abs(p.Z) < 0.5f && p.Y is > 0 and < 1)) found.Add((place, way));
        }
        return found;
    }

    /// <summary>One building of this kind on its lot, standing at the origin (for the build menus and the photo modes).</summary>
    internal Node3D Portrait(IndustryKind kind, byte level, int seed) => Portrait(ZoneType.Industrial, false, kind, level, seed, out _);

    /// <param name="triangles">What it takes to draw: the silhouette, and the details that are only there from near by.</param>
    internal Node3D Portrait(ZoneType zone, bool low, IndustryKind kind, byte level, int seed, out (int Far, int Near) triangles, Face[]? faces = null, int look = 0)
    {
        PartSet far = new(), near = new();
        var b = new Building { Zone = zone, Low = low, Industry = kind, Level = level, Seed = seed, Look = look, Powered = true, Watered = true, AccessCell = -1 };
        var pad = new ZonedLot().Build(b, far, near, faces);
        var node = new Node3D();
        void Put(Mesh mesh, List<Inst> list, bool custom)
        {
            if (list.Count == 0) return;
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = custom, Mesh = mesh };
            Push(mm, list);
            node.AddChild(new MultiMeshInstance3D { Multimesh = mm, Position = -Center(b.Cell) });
        }
        foreach (var set in new[] { far, near })
            for (var i = 0; i < PartSet.Kinds; i++) Put(_meshes[i], set.L[i], true);
        int Count(PartSet set)
        {
            var n = 0;
            for (var i = 0; i < PartSet.Kinds; i++) n += set.L[i].Count * _meshes[i].GetFaces().Length / 3;
            return n;
        }
        triangles = (Count(far), Count(near));
        Put(_mPads.Mesh, [new Inst { T = new Transform3D(Basis.Identity, Center(b.Cell)), C = pad }], false);
        return node;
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
