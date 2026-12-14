using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Arcs showing where the cars passing a chosen road cell come from (green) and go to (orange).</summary>
public partial class FlowLines : Node3D
{
    private readonly MeshKit _kit = new();
    private MeshInstance3D _mesh = null!;
    private MeshInstance3D _marker = null!;
    private Material _mat = null!;

    public override void _Ready()
    {
        _mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = true,
        };
        _mesh = new MeshInstance3D { Mesh = new ArrayMesh(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_mesh);
        var ring = new MeshKit();
        for (var i = 0; i < 24; i++)
        {
            float a0 = Mathf.Tau * i / 24, a1 = Mathf.Tau * (i + 1) / 24;
            var p0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0));
            var p1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
            ring.Quad(p0 * 14, p1 * 14, p1 * 17, p0 * 17, Vector3.Up, new Color(1, 1, 1, 0.9f));
        }
        _marker = new MeshInstance3D { Mesh = ring.ToMesh(_mat), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_marker);
    }

    public void Clear()
    {
        ((ArrayMesh)_mesh.Mesh).ClearSurfaces();
        _marker.Visible = false;
    }

    private static Vector3 At(int cell)
    {
        var c = Grid.FromIndex(cell);
        return new Vector3((c.X + 0.5f) * Grid.CellMeters, 0.5f, (c.Y + 0.5f) * Grid.CellMeters);
    }

    public void Show(int cell, List<(int origin, int dest)> flows)
    {
        _kit.Clear();
        var center = At(cell);
        _marker.Visible = true;
        _marker.Position = center + Vector3.Up * 0.3f;
        var from = new Dictionary<int, int>();
        var to = new Dictionary<int, int>();
        foreach (var (o, d) in flows)
        {
            from[o] = from.GetValueOrDefault(o) + 1;
            to[d] = to.GetValueOrDefault(d) + 1;
        }
        foreach (var (o, n) in from) Arc(At(o), center, n, new Color(0.35f, 1f, 0.5f, 0.85f));
        foreach (var (d, n) in to) Arc(center, At(d), n, new Color(1f, 0.6f, 0.2f, 0.85f));
        _kit.ToMesh(_mat, (ArrayMesh)_mesh.Mesh);
    }

    private void Arc(Vector3 a, Vector3 b, int weight, Color c)
    {
        var dist = a.DistanceTo(b);
        if (dist < 1) return;
        var height = Mathf.Clamp(dist * 0.22f, 10, 260);
        var width = Mathf.Clamp(1.2f + weight * 0.8f, 1.5f, 9f) * Mathf.Clamp(dist / 400, 0.8f, 2.5f);
        var side = (b - a).Cross(Vector3.Up).Normalized() * width / 2;
        const int seg = 24;
        Vector3 Point(float t) => a.Lerp(b, t) + Vector3.Up * (4 * height * t * (1 - t));
        for (var i = 0; i < seg; i++)
        {
            float t0 = i / (float)seg, t1 = (i + 1) / (float)seg;
            var p0 = Point(t0);
            var p1 = Point(t1);
            var fade = new Color(c.R, c.G, c.B, c.A * (0.35f + 0.65f * t1));
            _kit.Quad(p0 - side, p0 + side, p1 + side, p1 - side, Vector3.Up, fade);
        }
    }
}
