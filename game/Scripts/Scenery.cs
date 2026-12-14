using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Ground plane and clustered trees that make way for roads and zones.</summary>
public partial class Scenery : Node3D
{
    private const int Ring = 14;
    private MultiMesh _pines = null!, _broad = null!;
    private ulong _sig;

    public override void _Ready()
    {
        var ground = new PlaneMesh { Size = new Vector2(3840 + 8000, 3840 + 8000), SubdivideDepth = 0, SubdivideWidth = 0 };
        AddChild(new MeshInstance3D
        {
            Mesh = ground,
            Position = new Vector3(1920, -0.05f, 1920),
            MaterialOverride = Shaders.Make(Shaders.Ground),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        var trunk = new Color(0.5f, 0.42f, 0.35f);
        var pine = new MeshKit();
        pine.Prism(Vector3.Zero, 0.35f, 0.3f, 2.5f, 6, trunk);
        pine.Prism(new Vector3(0, 2, 0), 3.2f, 0, 6, 8, Colors.White);
        pine.Prism(new Vector3(0, 5, 0), 2.4f, 0, 5, 8, Colors.White);
        _pines = NewMulti(pine.ToMesh(Shaders.VertexColor(0.9f)));

        var broad = new MeshKit();
        broad.Prism(Vector3.Zero, 0.4f, 0.3f, 3f, 6, trunk);
        broad.Prism(new Vector3(0, 2.6f, 0), 2.2f, 3.6f, 2.2f, 8, Colors.White, cap: false);
        broad.Prism(new Vector3(0, 4.8f, 0), 3.6f, 1.2f, 3.2f, 8, Colors.White);
        _broad = NewMulti(broad.ToMesh(Shaders.VertexColor(0.9f)));
    }

    private MultiMesh NewMulti(Mesh mesh)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh };
        AddChild(new MultiMeshInstance3D { Multimesh = mm });
        return mm;
    }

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
            ulong v = (ulong)(w.Roads.Lanes[i] > 0 ? 1 : 0) | (ulong)(w.Zones[i] != ZoneType.None ? 2 : 0) | (ulong)(w.BuildingAt[i] >= 0 ? 4 : 0);
            sig = (sig ^ v) * 1099511628211UL;
        }
        if (sig == _sig) return;
        _sig = sig;

        var pines = new System.Collections.Generic.List<(Transform3D, Color)>();
        var broads = new System.Collections.Generic.List<(Transform3D, Color)>();
        for (var y = -Ring; y < Grid.Size + Ring; y++)
        for (var x = -Ring; x < Grid.Size + Ring; x++)
        {
            var inside = x >= 0 && y >= 0 && x < Grid.Size && y < Grid.Size;
            var residentialYard = false;
            if (inside)
            {
                var i = Grid.Index(x, y);
                if (w.Roads.Lanes[i] > 0) continue;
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
                (isPine ? pines : broads).Add((t, col));
            }
        }
        Fill(_pines, pines);
        Fill(_broad, broads);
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
}
