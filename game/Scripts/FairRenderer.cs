using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The convention center on the day of a fair: flags out, and people before the doors, most of them while they get in and when all leave.</summary>
public partial class FairRenderer : Node3D
{
    private const int Most = 90, Few = 16;
    private const float SeenFrom = 900;
    private MeshInstance3D _flags = null!;
    private MultiMesh _people = null!;
    private (int Id, Int2 Cell, int Access) _at = (-1, default, -1);

    internal bool FlagsOut => _flags.Visible;
    internal int People => _people.VisibleInstanceCount;

    public override void _Ready()
    {
        AddChild(_flags = new MeshInstance3D { Visible = false, VisibilityRangeEnd = 1_500 });
        _people = PedestrianRenderer.Multi(false);
        _people.InstanceCount = Most;
        _people.VisibleInstanceCount = 0;
        AddChild(new MultiMeshInstance3D { Multimesh = _people, VisibilityRangeEnd = SeenFrom, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>Call under the sim lock.</summary>
    public void Sync(SimWorld w)
    {
        var hall = w.Fair.Running is not null && w.Signature is { Kind: BuildingKind.ConventionCenter, HasUtilities: true } b ? b : null;
        var hour = w.Clock.HourOfDay;
        _flags.Visible = hall is not null && hour is >= 7 and < 18;
        _people.VisibleInstanceCount = hall is null ? 0 : hour is >= 8.8 and < 11 or >= 17 and < 17.5 ? Most : hour is >= 11 and < 17 ? Few : 0;
        if (hall is null || _at == (hall.Id, hall.Cell, hall.AccessCell)) return;
        _at = (hall.Id, hall.Cell, hall.AccessCell);
        _flags.Mesh ??= Models.FairFlags();
        var place = new Transform3D(new Basis(Vector3.Up, CivicRenderer.Facing(hall.Cell, hall.Size, hall.AccessCell)), CivicRenderer.Center(hall.Cell, hall.Size));
        _flags.Transform = place;
        var dice = new System.Random(7);
        float R(float a, float b) => a + (float)dice.NextDouble() * (b - a);
        for (var i = 0; i < Most; i++)
        {
            // two in three queue before the doors, the rest cross the square
            var queues = i % 3 > 0;
            var at = queues ? new Vector3(R(-14, 14), 0.1f, Models.FairFront + 8 + R(0, 7.5f)) : new Vector3(R(-19, 19), 0.1f, R(39.6f, Models.FairSquare - 3));
            var (coat, size, custom) = PedestrianRenderer.Dress(i * 31, R(0, 1), 0, 1);
            var turn = new Basis(Vector3.Up, queues ? Mathf.Pi / 2 + R(-0.4f, 0.4f) : R(0, Mathf.Tau)).Scaled(Vector3.One * size);
            _people.SetInstanceTransform(i, place * new Transform3D(turn, at));
            _people.SetInstanceColor(i, coat);
            _people.SetInstanceCustomData(i, custom);
        }
    }
}
