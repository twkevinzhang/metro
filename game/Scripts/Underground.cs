using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// Underground view: the surface fades to a dark slab and the pipe network under every road shows through —
/// water on one side, sewage on the other, grey where no plant reaches, red marks on unserved buildings.
/// </summary>
public partial class Underground : Node3D
{
    private static readonly Color Dead = new(0.3f, 0.31f, 0.33f);
    // deep tones: the pass is unshaded and tonemapped, so bright colours wash out to white
    private static readonly Color WaterPipe = new(0.08f, 0.38f, 0.85f);
    private static readonly Color SewerPipe = new(0.62f, 0.34f, 0.1f);
    private static readonly Color Lot = new(0.22f, 0.21f, 0.2f);
    private readonly MeshKit _kit = new();
    private MeshInstance3D _pipes = null!;
    private MultiMesh _marks = null!;
    private int _roadsVersion = -1, _cityVersion = -1;

    public override void _Ready()
    {
        Visible = false;
        var slab = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(Grid.Size * Grid.CellMeters + 800, Grid.Size * Grid.CellMeters + 800) },
            Position = new Vector3(Grid.Size * Grid.CellMeters / 2f, 0.4f, Grid.Size * Grid.CellMeters / 2f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.12f, 0.1f, 0.09f, 0.86f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        };
        AddChild(slab);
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
        if (!Visible || (_roadsVersion == w.Roads.Version && _cityVersion == w.CityVersion)) return;
        _roadsVersion = w.Roads.Version;
        _cityVersion = w.CityVersion;
        _kit.Clear();
        var r = w.Roads;
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (r.Lanes[i] == 0) continue;
            var c = Grid.FromIndex(i);
            var water = w.WaterReaches(i) ? WaterPipe : Dead;
            var sewer = w.SewerReaches(i) ? SewerPipe : Dead;
            Junction(At(c, 0.9f) + new Vector3(-3, 0, -3), water);
            Junction(At(c, 0.9f) + new Vector3(3, 0, 3), sewer);
            // east and south neighbours only, so each pipe is drawn once
            foreach (var d in new[] { 0, 1 })
            {
                var n = Grid.Neighbor(i, d);
                if (n < 0 || r.Lanes[n] == 0) continue;
                var nc = Grid.FromIndex(n);
                Pipe(At(c, 0.9f) + new Vector3(-3, 0, -3), At(nc, 0.9f) + new Vector3(-3, 0, -3), 1.5f, w.WaterReaches(n) ? water : Dead);
                Pipe(At(c, 0.9f) + new Vector3(3, 0, 3), At(nc, 0.9f) + new Vector3(3, 0, 3), 1.9f, w.SewerReaches(n) ? sewer : Dead);
            }
        }

        var marks = new List<Transform3D>();
        foreach (var b in w.Buildings)
        {
            if (b is null || b.AccessCell < 0) continue;
            var center = new Vector3((b.Cell.X + b.Size * 0.5f) * Grid.CellMeters, 0.9f, (b.Cell.Y + b.Size * 0.5f) * Grid.CellMeters);
            var road = At(Grid.FromIndex(b.AccessCell), 0.9f);
            if (b.Kind == BuildingKind.Zoned)
            {
                const float h = Grid.CellMeters * 0.38f;
                _kit.Quad(center + new Vector3(-h, -0.2f, -h), center + new Vector3(h, -0.2f, -h), center + new Vector3(h, -0.2f, h), center + new Vector3(-h, -0.2f, h), Vector3.Up, Lot);
                Pipe(center + new Vector3(-1, 0, -1), road + new Vector3(-3, 0, -3), 0.5f, b.Watered ? WaterPipe : Dead);
                Pipe(center + new Vector3(1, 0, 1), road + new Vector3(3, 0, 3), 0.6f, b.Sewered ? SewerPipe : Dead);
                if (!b.Abandoned && (!b.Watered || !b.Sewered)) marks.Add(new Transform3D(Basis.Identity, center + new Vector3(0, 6, 0)));
            }
            else
            {
                var s = Grid.CellMeters * 0.8f;
                var col = b.Kind switch
                {
                    BuildingKind.WaterPump => Palette.Water,
                    BuildingKind.SewagePlant => Palette.Sewage,
                    BuildingKind.PowerPlant => Palette.Power,
                    BuildingKind.GarbageDump => Palette.Garbage,
                    _ => Dead,
                };
                _kit.Quad(center + new Vector3(-s, 0, -s), center + new Vector3(s, 0, -s), center + new Vector3(s, 0, s), center + new Vector3(-s, 0, s), Vector3.Up, col.Darkened(0.35f));
            }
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
