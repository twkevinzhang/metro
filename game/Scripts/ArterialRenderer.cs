using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The streets with priority at their lights: a band down the middle of the road, from the first junction to the last.</summary>
public partial class ArterialRenderer : Node3D
{
    /// <summary>Of the band and of what is about to join it, and of what is about to leave it.</summary>
    public static readonly Color Tint = new(0.1f, 0.78f, 0.9f), Leaving = new(1f, 0.7f, 0.15f);

    /// <summary>Metres to either side of the middle, and above the road and its paint.</summary>
    private const float HalfWidth = 1.5f, Above = 0.14f;
    /// <summary>Into how many pieces a link is cut, so that the band follows a road that rises.</summary>
    private const int Pieces = 4;

    private readonly MeshKit _kit = new();
    private readonly ArrayMesh _bands = new();
    private int _version = -1;

    public override void _Ready() => AddChild(new MeshInstance3D
    {
        Mesh = _bands,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        MaterialOverride = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        },
    });

    public void Invalidate() => _version = -1;

    /// <summary>Call under the sim lock.</summary>
    public void Sync(SimWorld w)
    {
        if (!Visible || _version == w.Roads.Version) return;
        _version = w.Roads.Version;
        _kit.Clear();
        foreach (var (way, road) in w.Traffic.ArterialRoads())
        {
            // as far as the edge of the junctions at both ends, where the street goes on there
            if (Before(w, road[0], way) is >= 0 and var before) Band(w, before, road[0], way, 0.5f, 1);
            for (var i = 1; i < road.Count; i++) Band(w, road[i - 1], road[i], way, 0, 1);
            if (w.Roads.Neighbor(road[^1], (int)way) is >= 0 and var after && w.Roads.RunsOnTo(road[^1], after)) Band(w, road[^1], after, way, 0, 0.5f);
        }
        _kit.ToMesh(null, _bands);
    }

    private static int Before(SimWorld w, int cell, Dir4 way) => w.Roads.Neighbor(cell, (int)way.Opposite()) is >= 0 and var before && w.Roads.RunsOnTo(cell, before) ? before : -1;

    /// <summary>Along the road from one cell to the next, from one share of the way to another.</summary>
    private void Band(SimWorld w, int from, int to, Dir4 way, float start, float end)
    {
        var r = w.Roads;
        var link = RoadNetwork.LinkId(from, (int)way);
        if (!r.LinkExists(link)) link = RoadNetwork.LinkId(to, (int)way.Opposite());
        var cell = Grid.FromIndex(from % Grid.CellCount);
        var off = Dirs.Offsets[(int)way];
        var side = new Vector3(-off.Y, 0, off.X) * HalfWidth;
        var tint = new Color(Tint, 0.6f);
        var last = At(start);
        for (var k = 1; k <= Pieces; k++)
        {
            var next = At(start + (end - start) * k / Pieces);
            _kit.Quad(last - side, last + side, next + side, next - side, Vector3.Up, tint);
            last = next;
        }

        Vector3 At(float along)
        {
            float x = (cell.X + 0.5f + off.X * along) * Grid.CellMeters, z = (cell.Y + 0.5f + off.Y * along) * Grid.CellMeters;
            var under = along > 0.5f ? to : from;
            var bridge = !RoadNetwork.IsDeck(under) && under < Grid.CellCount && w.Water[under] ? RoadRenderer.BridgeLift : 0;
            // where two of them cross one lies a little higher, or they would flicker
            return new Vector3(x, r.Height(link, x, z) + bridge + Above + (way.IsHorizontal() ? 0 : 0.02f), z);
        }
    }
}
