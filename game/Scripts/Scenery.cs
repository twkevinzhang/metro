using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Ground plane and clustered trees that make way for roads and zones.</summary>
public partial class Scenery : Node3D
{
    private const int Ring = 14;
    private const int ChunkCells = 16;
    private const int ChunksPerSide = (Grid.Size + 2 * Ring + ChunkCells - 1) / ChunkCells;
    // per chunk and species, so off-screen and far chunks are culled (and skipped in shadow passes): the tree as modelled up close,
    // and from far off the same trees as a few flat sides each (their shadows stay: at dawn they run long across the fields)
    private readonly (MultiMesh near, MultiMesh far)[] _pines = new (MultiMesh, MultiMesh)[ChunksPerSide * ChunksPerSide];
    private readonly (MultiMesh near, MultiMesh far)[] _broad = new (MultiMesh, MultiMesh)[ChunksPerSide * ChunksPerSide];
    private readonly System.Collections.Generic.List<(MultiMeshInstance3D near, MultiMeshInstance3D far)> _steps = new();
    private ulong _sig;

    public override void _Ready()
    {
        var ground = new PlaneMesh { Size = new Vector2(3840 + 8000, 3840 + 8000), SubdivideDepth = 0, SubdivideWidth = 0 };
        AddChild(new MeshInstance3D
        {
            Mesh = ground,
            Position = new Vector3(1920, -0.05f, 1920),
            MaterialOverride = GroundMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        var trunk = new Color(0.5f, 0.42f, 0.35f);
        var pine = new MeshKit();
        pine.Prism(Vector3.Zero, 0.35f, 0.3f, 2.5f, 4, trunk, cap: false);
        pine.Prism(new Vector3(0, 2, 0), 3.2f, 0, 6, 7, Colors.White);
        pine.Prism(new Vector3(0, 5, 0), 2.4f, 0, 5, 7, Colors.White);
        var pineMesh = pine.ToMesh(Shaders.VertexColor(0.9f));

        var broad = new MeshKit();
        broad.Prism(Vector3.Zero, 0.4f, 0.3f, 3f, 4, trunk, cap: false);
        broad.Prism(new Vector3(0, 2.6f, 0), 2.2f, 3.6f, 2.2f, 7, Colors.White, cap: false);
        broad.Prism(new Vector3(0, 4.8f, 0), 3.6f, 1.2f, 3.2f, 7, Colors.White);
        var broadMesh = broad.ToMesh(Shaders.VertexColor(0.9f));

        // the same outlines with four sides and no trunk: from where these are shown a tree is a dozen pixels tall
        var pineFar = new MeshKit();
        pineFar.Prism(new Vector3(0, 2, 0), 3.2f, 0, 6, 4, Colors.White);
        pineFar.Prism(new Vector3(0, 5, 0), 2.4f, 0, 5, 4, Colors.White);
        var pineFarMesh = pineFar.ToMesh(Shaders.VertexColor(0.9f));
        var broadFar = new MeshKit();
        broadFar.Prism(new Vector3(0, 2.6f, 0), 2.2f, 3.6f, 2.2f, 4, Colors.White, cap: false);
        broadFar.Prism(new Vector3(0, 4.8f, 0), 3.6f, 1.2f, 3.2f, 4, Colors.White);
        var broadFarMesh = broadFar.ToMesh(Shaders.VertexColor(0.9f));
        for (var i = 0; i < _pines.Length; i++)
        {
            _pines[i] = NewMulti(pineMesh, pineFarMesh);
            _broad[i] = NewMulti(broadMesh, broadFarMesh);
        }
        Settings.Changed += ApplyRanges;
    }

    public override void _ExitTree() => Settings.Changed -= ApplyRanges;

    /// <summary>How far off (to the middle of a chunk) the modelled trees give way to the flat-sided ones.</summary>
    private static float FarFrom() => Settings.Quality switch { 0 => 800, 1 => 900, _ => 1100 };

    private static void SetRanges(MultiMeshInstance3D near, MultiMeshInstance3D far)
    {
        var at = FarFrom();
        near.VisibilityRangeEnd = at;
        near.VisibilityRangeEndMargin = 60;
        far.VisibilityRangeBegin = at;
        far.VisibilityRangeBeginMargin = 60;
    }

    private void ApplyRanges()
    {
        foreach (var (near, far) in _steps) SetRanges(near, far);
    }

    private (MultiMesh, MultiMesh) NewMulti(Mesh mesh, Mesh farMesh)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh };
        var mmFar = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = farMesh };
        var near = new MultiMeshInstance3D { Multimesh = mm };
        var far = new MultiMeshInstance3D
        {
            Multimesh = mmFar,
            VisibilityRangeEnd = 3200,
            VisibilityRangeEndMargin = 200,
        };
        SetRanges(near, far);
        AddChild(near);
        AddChild(far);
        _steps.Add((near, far));
        return (mm, mmFar);
    }

    private static int ChunkOf(int x, int y) => (y + Ring) / ChunkCells * ChunksPerSide + (x + Ring) / ChunkCells;

    private static float Hash(int x, int y, int salt)
    {
        unchecked
        {
            var h = (uint)(x * 73856093 ^ y * 19349663 ^ salt * 83492791);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }
    }

    private static float Noise(float x, float y)
    {
        int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        var a = Mathf.Lerp(Hash(ix, iy, 9), Hash(ix + 1, iy, 9), fx);
        var b = Mathf.Lerp(Hash(ix, iy + 1, 9), Hash(ix + 1, iy + 1, 9), fx);
        return Mathf.Lerp(a, b, fy);
    }

    public void Sync(SimWorld w)
    {
        ulong sig = 1469598103934665603UL;
        for (var i = 0; i < Grid.CellCount; i++)
        {
            ulong v = (ulong)(w.Roads.Lanes[i] > 0 || w.Roads.IsCovered(i) || w.Roads.IsBeside(i) ? 1 : 0) | (ulong)(w.Zones[i] != ZoneType.None ? 2 : 0) | (ulong)(w.BuildingAt[i] >= 0 ? 4 : 0) | (ulong)(w.Water[i] ? 8 : 0) | (ulong)(w.Roads.IsIsland(i) ? 16 : 0);
            sig = (sig ^ v) * 1099511628211UL;
        }
        foreach (var g in w.Gates) sig = (sig ^ (ulong)g) * 1099511628211UL;
        if (sig == _sig) return;
        _sig = sig;

        var pines = new System.Collections.Generic.List<(Transform3D, Color)>[_pines.Length];
        var broads = new System.Collections.Generic.List<(Transform3D, Color)>[_broad.Length];
        for (var i = 0; i < pines.Length; i++) { pines[i] = new(); broads[i] = new(); }
        var tracks = PortRenderer.TracksBeyond(w);
        for (var y = -Ring; y < Grid.Size + Ring; y++)
        for (var x = -Ring; x < Grid.Size + Ring; x++)
        {
            var inside = x >= 0 && y >= 0 && x < Grid.Size && y < Grid.Size;
            var residentialYard = false;
            // the road out of a gate runs straight on through the woods
            int ex = Mathf.Clamp(x, 0, Grid.Size - 1), ey = Mathf.Clamp(y, 0, Grid.Size - 1);
            if (!inside && (ex == x || ey == y) && w.IsGate(Grid.Index(ex, ey))) continue;
            // and so do the tracks of the freight station
            if (!inside && tracks?.Invoke(x, y) == true) continue;
            if (inside)
            {
                var i = Grid.Index(x, y);
                if (w.Roads.Lanes[i] > 0 || w.Roads.IsCovered(i) || w.Roads.IsBeside(i) || w.Water[i] || w.Roads.IsIsland(i)) continue;
                if (w.BuildingAt[i] >= 0)
                {
                    var b = w.Buildings[w.BuildingAt[i]]!;
                    if (b.Zone != ZoneType.Residential || b.Level != 1) continue;
                    residentialYard = true;
                }
                else if (w.Zones[i] != ZoneType.None) continue;
                else if (NearRoad(w, i) && Hash(x, y, 5) < 0.6f) continue;
            }
            var density = Noise(x * 0.09f, y * 0.09f) * 0.75f + Noise(x * 0.35f, y * 0.35f) * 0.25f;
            var count = residentialYard ? (Hash(x, y, 1) < 0.7f ? 1 : 0) : density > 0.62f ? 4 : density > 0.5f ? 2 : density > 0.42f ? 1 : 0;
            if (!inside) count = Mathf.Max(count, density > 0.35f ? 2 : 0);
            for (var k = 0; k < count; k++)
            {
                var ox = residentialYard ? (Hash(x, y, 20 + k) - 0.5f) * 20 : (Hash(x, y, 20 + k) - 0.5f) * 22;
                var oz = residentialYard ? 8 + Hash(x, y, 40 + k) * 3 : (Hash(x, y, 40 + k) - 0.5f) * 22;
                var s = 0.7f + Hash(x, y, 60 + k) * 0.8f;
                var pos = new Vector3((x + 0.5f) * Grid.CellMeters + ox, 0, (y + 0.5f) * Grid.CellMeters + oz);
                var t = new Transform3D(new Basis(Vector3.Up, Hash(x, y, 80 + k) * 6.28f).Scaled(new Vector3(s, s, s)), pos);
                var g = 0.75f + Hash(x, y, 90 + k) * 0.5f;
                var isPine = Hash(x, y, 100 + k) < density - 0.1f;
                var col = isPine ? new Color(0.2f * g, 0.38f * g, 0.22f * g) : new Color(0.35f * g, 0.55f * g, 0.25f * g);
                if (Hash(x, y, 120 + k) < 0.06f && !isPine) col = new Color(0.8f * g, 0.5f * g, 0.25f * g);
                (isPine ? pines : broads)[ChunkOf(x, y)].Add((t, col));
            }
        }
        for (var i = 0; i < _pines.Length; i++)
        {
            Fill(_pines[i].near, pines[i]);
            Fill(_pines[i].far, pines[i]);
            Fill(_broad[i].near, broads[i]);
            Fill(_broad[i].far, broads[i]);
        }
    }

    private static bool NearRoad(SimWorld w, int i)
    {
        for (var d = 0; d < 4; d++)
            if (w.Roads.IsRoad(Grid.Neighbor(i, d))) return true;
        return false;
    }

    private static void Fill(MultiMesh mm, System.Collections.Generic.List<(Transform3D t, Color c)> list)
    {
        mm.InstanceCount = list.Count;
        for (var i = 0; i < list.Count; i++)
        {
            mm.SetInstanceTransform(i, list[i].t);
            mm.SetInstanceColor(i, list[i].c);
        }
    }

    private static ShaderMaterial GroundMaterial()
    {
        var m = Shaders.Make(Shaders.Clay(Shaders.Ground, tint: 0.62f));
        m.SetShaderParameter("grass_c", Shaders.Tex("grass_c"));
        return m;
    }
}
