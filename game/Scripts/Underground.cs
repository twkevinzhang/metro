using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// The pipe network of one utility, drawn on the streets of a domain map: coloured where the plant reaches,
/// grey where it does not, with a cross on every building left without.
/// </summary>
public partial class Underground : Node3D
{
    private static readonly Color Dead = new(0.45f, 0.46f, 0.5f);
    private static readonly Color WaterPipe = new(0.08f, 0.38f, 0.85f);
    private static readonly Color SewerPipe = new(0.62f, 0.34f, 0.1f);
    private readonly MeshKit _kit = new();
    private MeshInstance3D _pipes = null!;
    private MultiMesh _marks = null!;
    private int _roadsVersion = -1, _cityVersion = -1, _mode;

    /// <summary>0 nothing, 1 water mains, 2 sewers.</summary>
    public int Mode
    {
        get => _mode;
        set
        {
            if (value == _mode) return;
            _mode = value;
            Visible = value != 0;
            _roadsVersion = -1;
        }
    }

    public override void _Ready()
    {
        Visible = false;
        _pipes = new MeshInstance3D
        {
            Mesh = new ArrayMesh(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
        };
        AddChild(_pipes);
        var quad = new QuadMesh { Size = new Vector2(1, 1) };
        var m = Shaders.Make(Shaders.Billboard);
        m.SetShaderParameter("tex", Icons.Texture("cross", 64));
        quad.Material = m;
        _marks = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = quad };
        AddChild(new MultiMeshInstance3D { Multimesh = _marks, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private static Vector3 At(Int2 c, float y) => new((c.X + 0.5f) * Grid.CellMeters, y, (c.Y + 0.5f) * Grid.CellMeters);

    /// <summary>Call under the sim lock while visible.</summary>
    public void Sync(SimWorld w)
    {
        if (_mode == 0 || (_roadsVersion == w.Roads.Version && _cityVersion == w.CityVersion)) return;
        _roadsVersion = w.Roads.Version;
        _cityVersion = w.CityVersion;
        _kit.Clear();
        var r = w.Roads;
        var water = _mode == 1;
        var live = water ? WaterPipe : SewerPipe;
        bool Reaches(int cell) => water ? w.WaterReaches(cell) : w.SewerReaches(cell);
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (r.Lanes[i] == 0) continue;
            var c = Grid.FromIndex(i);
            var here = Reaches(i);
            Junction(At(c, 0.5f), here ? live : Dead);
            // east and south neighbours only, so each pipe is drawn once
            foreach (var d in new[] { 0, 1 })
            {
                var n = Grid.Neighbor(i, d);
                if (n < 0 || r.Lanes[n] == 0) continue;
                Pipe(At(c, 0.5f), At(Grid.FromIndex(n), 0.5f), 1.7f, here && Reaches(n) ? live : Dead);
            }
        }

        var marks = new List<Transform3D>();
        foreach (var b in w.Buildings)
        {
            if (b is not { Kind: BuildingKind.Zoned } || b.AccessCell < 0) continue;
            var center = new Vector3((b.Cell.X + b.Size * 0.5f) * Grid.CellMeters, 0.5f, (b.Cell.Y + b.Size * 0.5f) * Grid.CellMeters);
            var served = water ? b.Watered : b.Sewered;
            Pipe(center, At(Grid.FromIndex(b.AccessCell), 0.5f), 0.6f, served ? live : Dead);
            if (!b.Abandoned && !served) marks.Add(new Transform3D(Basis.Identity, center + new Vector3(0, b.Level * 10 + 6, 0)));
        }
        _kit.ToMesh(null, (ArrayMesh)_pipes.Mesh);
        _marks.InstanceCount = marks.Count;
        for (var k = 0; k < marks.Count; k++) _marks.SetInstanceTransform(k, marks[k]);
    }

    private void Junction(Vector3 p, Color c)
    {
        const float s = 1.6f;
        _kit.Quad(p + new Vector3(-s, 0.05f, -s), p + new Vector3(s, 0.05f, -s), p + new Vector3(s, 0.05f, s), p + new Vector3(-s, 0.05f, s), Vector3.Up, c);
    }

    private void Pipe(Vector3 a, Vector3 b, float halfWidth, Color c)
    {
        var dir = b - a;
        if (dir.LengthSquared() < 0.01f) return;
        var side = dir.Cross(Vector3.Up).Normalized() * halfWidth;
        _kit.Quad(a - side, a + side, b + side, b - side, Vector3.Up, c);
        var lip = side * 0.45f + new Vector3(0, 0.04f, 0);
        _kit.Quad(a - lip, a + lip, b + lip, b - lip, Vector3.Up, c.Lightened(0.18f));
    }
}
