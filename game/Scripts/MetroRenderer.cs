using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Underground lines drawn as a soft glowing trace, with little trains shuttling along them.</summary>
public partial class MetroRenderer : Node3D
{
    private readonly MeshKit _kit = new();
    private MeshInstance3D _lines = null!;
    private MultiMesh _trains = null!;
    private readonly List<(Vector3 a, Vector3 b)> _segments = new();
    private int _version = -1;
    private int _cityVersion = -1;
    private double _clock;

    public override void _Ready()
    {
        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _lines = new MeshInstance3D { Mesh = new ArrayMesh(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_lines);
        var train = new MeshKit();
        train.Box(new Vector3(-9, 0.2f, -1.4f), new Vector3(9, 3.2f, 1.4f), new Color(0.25f, 0.6f, 1f));
        _trains = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = train.ToMesh(Shaders.Make(Shaders.Lamp)) };
        AddChild(new MultiMeshInstance3D { Multimesh = _trains, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private static Vector3 Center(Building b) => new((b.Cell.X + 0.5f) * Grid.CellMeters, 0.25f, (b.Cell.Y + 0.5f) * Grid.CellMeters);

    public void Sync(SimWorld w)
    {
        if (_version == w.Metro.Version && _cityVersion == w.CityVersion) return;
        _version = w.Metro.Version;
        _cityVersion = w.CityVersion;
        _segments.Clear();
        _kit.Clear();
        foreach (var (a, b) in w.Metro.Lines)
        {
            if (w.Buildings[a] is not { } sa || w.Buildings[b] is not { } sb) continue;
            var pa = Center(sa);
            var pb = Center(sb);
            _segments.Add((pa, pb));
            var side = (pb - pa).Cross(Vector3.Up).Normalized();
            _kit.Quad(pa - side * 3.5f, pa + side * 3.5f, pb + side * 3.5f, pb - side * 3.5f, Vector3.Up, new Color(0.3f, 0.65f, 1f, 0.28f));
            _kit.Quad(pa - side * 1f, pa + side * 1f, pb + side * 1f, pb - side * 1f, Vector3.Up, new Color(0.55f, 0.82f, 1f, 0.7f));
        }
        _kit.ToMesh(null, (ArrayMesh)_lines.Mesh);
        _trains.InstanceCount = _segments.Count;
    }

    public override void _Process(double delta)
    {
        _clock += delta;
        for (var i = 0; i < _segments.Count; i++)
        {
            var (a, b) = _segments[i];
            var len = Mathf.Max(a.DistanceTo(b), 1);
            var period = len / 40f + 6f;
            var t = (float)((_clock + i * 3.7) % (period * 2) / period);
            var u = t <= 1 ? t : 2 - t;
            u = Mathf.SmoothStep(0, 1, u);
            var pos = a.Lerp(b, u);
            var dir = (b - a).Normalized();
            var basis = new Basis(dir, Vector3.Up, dir.Cross(Vector3.Up)).Orthonormalized();
            _trains.SetInstanceTransform(i, new Transform3D(basis, pos));
        }
    }
}
