using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Traffic lights at every junction: a post with an arm where the traffic stops, and the stop line itself lit in the same colour.</summary>
public partial class SignalRenderer : Node3D
{
    private const float ArmHeight = 5.8f, RedAt = 5.55f, GreenAt = 4.35f;
    private static readonly Color Metal = new(0.2f, 0.21f, 0.23f);
    private static readonly Color Red = new(1f, 0.08f, 0.05f), Green = new(0.1f, 1f, 0.35f);

    private struct Head
    {
        public int Cell, Dir;
        public Transform3D Lens, Line;
        public bool Green;
    }

    private MultiMesh _posts = null!, _arms = null!, _lenses = null!, _lines = null!;
    private Head[] _heads = [];
    private int _version = -1;

    public override void _Ready()
    {
        // local +X is the way the traffic goes, so the lights look towards -X
        var post = new MeshKit();
        post.Box(new(-0.14f, 0, -0.14f), new(0.14f, ArmHeight + 0.2f, 0.14f), Metal);
        _posts = NewMulti(post.ToMesh(Shaders.VertexColor(0.6f)), false);
        var arm = new MeshKit();
        arm.Box(new(-0.09f, ArmHeight, -1), new(0.09f, ArmHeight + 0.18f, 0), Metal);
        _arms = NewMulti(arm.ToMesh(Shaders.VertexColor(0.6f)), false);
        var lens = new MeshKit();
        lens.Box(new(-0.12f, -0.42f, -0.42f), new(0.5f, 0.42f, 0.42f), Colors.White, bottom: true);
        _lenses = NewMulti(lens.ToMesh(Shaders.VertexColor(1, unshaded: true)), true);
        var line = new MeshKit();
        line.FlatRect(-0.3f, 0, 0.3f, 1, 0.07f, Colors.White);
        _lines = NewMulti(line.ToMesh(Shaders.VertexColor(1, unshaded: true)), true);
    }

    private MultiMesh NewMulti(Mesh mesh, bool coloured)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = coloured, Mesh = mesh };
        AddChild(new MultiMeshInstance3D { Multimesh = mm, CastShadow = coloured ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On });
        return mm;
    }

    public void Invalidate() => _version = -1;

    /// <summary>Call under the sim lock.</summary>
    public void Sync(SimWorld w)
    {
        if (_version != w.Roads.Version)
        {
            _version = w.Roads.Version;
            Build(w);
        }
        for (var i = 0; i < _heads.Length; i++)
            if (w.Traffic.IsGreen(_heads[i].Cell, _heads[i].Dir) is var green && green != _heads[i].Green) Show(i, green);
    }

    private void Show(int i, bool green)
    {
        _heads[i].Green = green;
        _lenses.SetInstanceTransform(i, _heads[i].Lens.Translated(new(0, green ? GreenAt : RedAt, 0)));
        _lenses.SetInstanceColor(i, green ? Green : Red);
        _lines.SetInstanceColor(i, green ? Green : Red);
    }

    private void Build(SimWorld w)
    {
        var r = w.Roads;
        List<Head> heads = [];
        List<Transform3D> posts = [], arms = [];
        for (var cell = 0; cell < RoadNetwork.NodeCount; cell++)
        {
            if (!r.HasLights(cell)) continue;
            for (var dir = 0; dir < 4; dir++)
            {
                var from = r.Neighbor(cell, (dir + 2) & 3);
                if (from < 0 || RoadNetwork.LinkId(from, dir) is var link && !r.LinkExists(link)) continue;
                var at = w.Traffic.LightAt(link);
                float inner = r.Lateral(link, 0) - RoadNetwork.LaneWidth / 2, outer = r.Lateral(link, r.LanesForward(link) - 1) + RoadNetwork.LaneWidth / 2;
                var side = outer + 1.2f;
                r.Place(link, at, side, out var x, out var z, out _);
                // right of the way it goes is local +Z; the arm reaches back over the lanes
                var turned = new Basis(Vector3.Up, -dir * Mathf.Pi / 2);
                // below an elevated road it stands lower, to fit in
                var foot = new Vector3(x, r.Height(link, x, z) - (!RoadNetwork.IsDeck(cell) && (r.IsCovered(cell) || r.IsCovered(from)) ? 0.9f : 0), z);
                var reach = side - (inner + outer) / 2;
                posts.Add(new(turned, foot));
                arms.Add(new(turned.ScaledLocal(new(1, 1, reach)), foot));
                if (r.PaintedStopLine(cell) is { } line)
                {
                    // painted within the junction's own cell, which may be narrower than the road that leads there
                    at = Grid.CellMeters - line;
                    var half = r.Lanes[cell] * RoadNetwork.LaneWidth / 2;
                    (inner, outer) = (Math.Max(inner, -half), Math.Min(outer, half));
                }
                r.Place(link, at, inner, out x, out z, out _);
                heads.Add(new Head
                {
                    Cell = cell, Dir = dir,
                    Lens = new(turned, foot + turned * new Vector3(-0.2f, 0, -reach)),
                    Line = new(turned.ScaledLocal(new(1, 1, outer - inner)), new(x, r.Height(link, x, z), z)),
                });
            }
        }
        _heads = [.. heads];
        _posts.InstanceCount = _arms.InstanceCount = _lenses.InstanceCount = _lines.InstanceCount = _heads.Length;
        for (var i = 0; i < _heads.Length; i++)
        {
            _posts.SetInstanceTransform(i, posts[i]);
            _arms.SetInstanceTransform(i, arms[i]);
            _lines.SetInstanceTransform(i, _heads[i].Line);
            Show(i, w.Traffic.IsGreen(_heads[i].Cell, _heads[i].Dir));
        }
    }
}
