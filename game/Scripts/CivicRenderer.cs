using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Everything placed by hand (plants, stations, schools, parks): one MultiMesh per kind, plus chimney smoke.</summary>
public partial class CivicRenderer : Node3D
{
    private const int PuffsPerChimney = 7;
    private readonly Dictionary<BuildingKind, (MultiMesh mm, List<Transform3D> list)> _kinds = new();
    private readonly List<Transform3D> _puffs = new();
    private MultiMesh _mSmoke = null!;
    private int _version = -1;

    public override void _Ready()
    {
        var quad = new QuadMesh { Size = new Vector2(1, 1), Material = Shaders.Make(Fx.Smoke) };
        _mSmoke = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = quad };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _mSmoke,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // puffs rise far above their anchor points
            CustomAabb = new Aabb(0, 0, 0, Grid.Size * Grid.CellMeters, 200, Grid.Size * Grid.CellMeters),
        });
    }

    public void Invalidate() => _version = -1;

    public static Vector3 Center(Int2 cell, int size) =>
        new((cell.X + size * 0.5f) * Grid.CellMeters, 0, (cell.Y + size * 0.5f) * Grid.CellMeters);

    /// <summary>Turn that points a model's front (+Z) at the road its lot opens onto.</summary>
    public static float Facing(Int2 cell, int size, int accessCell)
    {
        if (accessCell < 0) return 0;
        var a = Grid.FromIndex(accessCell);
        if (a.Y >= cell.Y + size) return 0;
        if (a.Y < cell.Y) return Mathf.Pi;
        return a.X >= cell.X + size ? Mathf.Pi / 2 : -Mathf.Pi / 2;
    }

    /// <summary>A portal's mouth looks off the map.</summary>
    public static float FacingOut(Int2 cell) => SimWorld.GateSide(Grid.Index(cell)) switch { Dir4.S => 0, Dir4.N => Mathf.Pi, Dir4.E => Mathf.Pi / 2, _ => -Mathf.Pi / 2 };

    /// <summary>Rebuild when the city changed. Call under the sim lock.</summary>
    public void Sync(SimWorld w)
    {
        if (_version == w.CityVersion) return;
        _version = w.CityVersion;
        foreach (var (_, list) in _kinds.Values) list.Clear();
        _puffs.Clear();
        foreach (var b in w.Buildings)
        {
            if (b is null || b.Kind == BuildingKind.Zoned) continue;
            if (!_kinds.TryGetValue(b.Kind, out var k))
            {
                var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = Models.Build(b.Kind) };
                AddChild(new MultiMeshInstance3D { Multimesh = mm });
                _kinds[b.Kind] = k = (mm, new List<Transform3D>());
            }
            var at = Center(b.Cell, b.Size);
            var turn = new Basis(Vector3.Up, b.Kind == BuildingKind.MetroPortal ? FacingOut(b.Cell) : Facing(b.Cell, b.Size, b.AccessCell));
            k.list.Add(new Transform3D(turn, at));
            foreach (var mouth in Models.Smoke(b.Kind))
                for (var i = 0; i < PuffsPerChimney; i++)
                    _puffs.Add(new Transform3D(Basis.Identity, at + turn * mouth));
        }
        foreach (var (mm, list) in _kinds.Values)
        {
            mm.InstanceCount = list.Count;
            for (var i = 0; i < list.Count; i++) mm.SetInstanceTransform(i, list[i]);
        }
        _mSmoke.InstanceCount = _puffs.Count;
        for (var i = 0; i < _puffs.Count; i++)
        {
            _mSmoke.SetInstanceTransform(i, _puffs[i]);
            // phase within the rise, and a per-chimney drift seed
            _mSmoke.SetInstanceCustomData(i, new Color(i % PuffsPerChimney / (float)PuffsPerChimney, (i / PuffsPerChimney * 0.37f) % 1f, 0, 0));
        }
    }
}
