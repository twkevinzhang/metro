using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>What the clock does to the market of the first stage: stalls and guests of an evening, covered carts by day; goods and lorries before dawn, an empty hall after.</summary>
public partial class MarketRenderer : Node3D
{
    private const int Most = 240, Hands = 46;
    private const float SeenFrom = 900;
    private readonly MeshInstance3D[] _dress = new MeshInstance3D[2];
    private MultiMesh _people = null!;
    private (int Id, BuildingKind Kind, Int2 Cell, int Access) _at = (-1, default, default, -1);

    internal bool IsOpen => _dress[1].Visible;
    internal int People => _people.VisibleInstanceCount;

    public override void _Ready()
    {
        for (var i = 0; i < 2; i++) AddChild(_dress[i] = new MeshInstance3D { Visible = false, VisibilityRangeEnd = 1_800 });
        _people = PedestrianRenderer.Multi(false);
        _people.InstanceCount = Most;
        _people.VisibleInstanceCount = 0;
        AddChild(new MultiMeshInstance3D { Multimesh = _people, VisibilityRangeEnd = SeenFrom, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private int _counted = -1, _guests;

    /// <summary>Call under the sim lock.</summary>
    public void Sync(SimWorld w)
    {
        if (w.LandmarkOf(0) is not { } market)
        {
            _dress[0].Visible = _dress[1].Visible = false;
            _people.VisibleInstanceCount = 0;
            return;
        }
        var wholesale = market.Kind == BuildingKind.WholesaleMarket;
        var hour = w.Clock.HourOfDay;
        // the stalls are up a little before the first guests
        var open = market.HasUtilities && (wholesale ? hour is >= 2.5 and < 7 : hour >= 17.5);
        (_dress[0].Visible, _dress[1].Visible) = (!open, open);
        // counting them goes through everybody in the city: once a game minute will do
        if (open && !wholesale && _counted != w.Clock.MinuteOfDay) (_counted, _guests) = (w.Clock.MinuteOfDay, w.NightGuestsNow);
        _people.VisibleInstanceCount = !open ? 0 : wholesale ? Hands : Math.Min(Most, _guests);
        if (_at == (market.Id, market.Kind, market.Cell, market.AccessCell)) return;
        _at = (market.Id, market.Kind, market.Cell, market.AccessCell);
        var place = new Transform3D(new Basis(Vector3.Up, CivicRenderer.Facing(market.Cell, market.Size, market.AccessCell)), CivicRenderer.Center(market.Cell, market.Size));
        for (var i = 0; i < 2; i++) (_dress[i].Mesh, _dress[i].Transform) = (Models.DressOf(wholesale, i == 1), place);
        var dice = new Random(11);
        float R(float a, float b) => a + (float)dice.NextDouble() * (b - a);
        for (var i = 0; i < Most; i++)
        {
            Vector3 at;
            if (wholesale)
            {
                var (back, front) = Models.Sheds[i % 2];
                at = i % 3 == 0 ? new(R(-34, 34), 0.1f, R(front + 0.6f, front + 1.8f)) : new(R(-36, 36), Models.PlatformTop, (back + front) / 2 + R(1.8f, 2.6f) * (i % 4 < 2 ? 1 : -1));
            }
            // most of them before a stall, on one side of a lane or the other
            else at = new((i % 5 < 3 ? 0 : i % 5 == 3 ? -Models.NightLane : Models.NightLane) + (i % 3 == 0 ? R(-1.4f, 1.4f) : R(1.4f, 2.9f) * (i % 2 == 0 ? 1 : -1)), 0.1f, R(-Models.NightEnd - 5, Models.NightEnd + 6));
            var (coat, size, custom) = PedestrianRenderer.Dress(i * 31, R(0, 1), 0, 1);
            _people.SetInstanceTransform(i, place * new Transform3D(new Basis(Vector3.Up, R(0, Mathf.Tau)).Scaled(Vector3.One * size), at));
            _people.SetInstanceColor(i, coat);
            _people.SetInstanceCustomData(i, custom);
        }
    }
}
