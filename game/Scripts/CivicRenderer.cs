using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// Everything placed by hand (plants, stations, schools, parks), plus chimney smoke. Each stands as its own node, so the ones out of
/// sight and out of a shadow's reach are not drawn, and from further away a model without its small parts takes its place.
/// </summary>
public partial class CivicRenderer : Node3D
{
    private const int PuffsPerChimney = 7;
    private readonly Dictionary<(BuildingKind kind, int cell, int access, Sides faces), MeshInstance3D[]> _placed = new();
    private readonly HashSet<(BuildingKind kind, int cell, int access, Sides faces)> _gone = new();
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
        Settings.Changed += ApplyRanges;
    }

    public override void _ExitTree() => Settings.Changed -= ApplyRanges;

    /// <summary>How far off the full model gives way to the one for the middle distance, and that one to the one for far away.</summary>
    private static (float mid, float far) Ranges() => Settings.Quality switch { 0 => (300, 750), 1 => (360, 900), 2 => (430, 1050), _ => (500, 1200) };

    /// <summary>Full model, middle distance, far away: one of the three is drawn, by how far the camera is.</summary>
    private static void SetRanges(MeshInstance3D[] steps)
    {
        var (mid, far) = Ranges();
        // a margin on both sides of each threshold, so a model at the edge does not flip back and forth
        steps[0].VisibilityRangeEnd = mid;
        steps[0].VisibilityRangeEndMargin = mid * 0.08f;
        steps[1].VisibilityRangeBegin = mid;
        steps[1].VisibilityRangeBeginMargin = mid * 0.08f;
        steps[1].VisibilityRangeEnd = far;
        steps[1].VisibilityRangeEndMargin = far * 0.08f;
        steps[2].VisibilityRangeBegin = far;
        steps[2].VisibilityRangeBeginMargin = far * 0.08f;
    }

    private void ApplyRanges()
    {
        foreach (var steps in _placed.Values) SetRanges(steps);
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
        _gone.Clear();
        _gone.UnionWith(_placed.Keys);
        _puffs.Clear();
        foreach (var b in w.Buildings)
        {
            if (b is null || b.Kind == BuildingKind.Zoned) continue;
            var at = Center(b.Cell, b.Size);
            var turn = new Basis(Vector3.Up, b.Kind == BuildingKind.MetroPortal ? FacingOut(b.Cell) : Facing(b.Cell, b.Size, b.AccessCell));
            var faces = Faces.Of(w, b);
            var key = (b.Kind, Grid.Index(b.Cell), b.AccessCell, Faces.CodeOf(faces));
            if (!_gone.Remove(key))
            {
                var steps = new[] { Models.Build(b.Kind, faces), Models.BuildLean(b.Kind, 0, faces), Models.BuildLean(b.Kind, 1, faces) }
                    .Select(mesh => new MeshInstance3D { Mesh = mesh, Transform = new Transform3D(turn, at) }).ToArray();
                SetRanges(steps);
                foreach (var step in steps) AddChild(step);
                _placed[key] = steps;
            }
            foreach (var mouth in Models.Smoke(b.Kind))
                for (var i = 0; i < PuffsPerChimney; i++)
                    _puffs.Add(new Transform3D(Basis.Identity, at + turn * mouth));
        }
        foreach (var key in _gone)
        {
            foreach (var step in _placed[key]) step.QueueFree();
            _placed.Remove(key);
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
