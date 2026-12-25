using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The people who hold a stretch of road: they stand on it with their signs, behind a barrier at either end.</summary>
public partial class ProtestRenderer : Node3D
{
    private const int PerCell = 8;
    /// <summary>From further away than this nobody could tell them apart.</summary>
    private const float SeenFrom = 1100;
    private static readonly Color[] Shirts = [new(0.16f, 0.36f, 0.62f), new(0.82f, 0.62f, 0.16f), new(0.24f, 0.5f, 0.34f), new(0.46f, 0.3f, 0.52f)];
    private readonly MultiMesh[] _people = new MultiMesh[Shirts.Length];
    private readonly List<(Vector3 at, float turn)>[] _stand = new List<(Vector3, float)>[Shirts.Length];
    private readonly Node3D _barriers = new();
    private Mesh _rail = null!;
    private Protest? _shown;
    private double _time;

    /// <summary>The middle of the road they hold, or null while nobody protests.</summary>
    public Vector3? Middle { get; private set; }

    public override void _Ready()
    {
        AddChild(_barriers);
        for (var i = 0; i < Shirts.Length; i++)
        {
            _stand[i] = [];
            _people[i] = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = Person(Shirts[i], i % 2 == 0) };
            AddChild(new MultiMeshInstance3D { Multimesh = _people[i] });
        }
        _rail = Rail();
    }

    /// <summary>Rebuild when a protest began, moved or ended. Call under the sim lock.</summary>
    public void Sync(SimWorld w)
    {
        if (ReferenceEquals(_shown, w.ProtestNow)) return;
        _shown = w.ProtestNow;
        foreach (var l in _stand) l.Clear();
        foreach (var c in _barriers.GetChildren()) c.QueueFree();
        Middle = null;
        if (_shown is { Cells: { Length: > 0 } cells })
        {
            Middle = Center(cells[cells.Length / 2]);
            for (var i = 0; i < cells.Length; i++)
            {
                var (back, ahead) = Ends(w, cells, i);
                Crowd(cells[i], back, ahead, HalfWidth(w, cells[i]));
                if (i == 0) Close(w, cells[i], back);
                if (i == cells.Length - 1) Close(w, cells[i], ahead);
            }
        }
        for (var i = 0; i < _people.Length; i++) _people[i].InstanceCount = _stand[i].Count;
        Move();
    }

    /// <summary>They raise their signs in turn.</summary>
    public void Shout(double delta, float distance)
    {
        Visible = distance < SeenFrom;
        if (_shown is null || !Visible || delta == 0) return;
        _time += delta;
        Move();
    }

    private void Move()
    {
        for (var i = 0; i < _people.Length; i++)
            for (var k = 0; k < _stand[i].Count; k++)
            {
                var (at, turn) = _stand[i][k];
                var hop = Mathf.Max(0, Mathf.Sin((float)_time * 5 + k * 1.7f + i)) * 0.35f;
                _people[i].SetInstanceTransform(k, new Transform3D(new Basis(Vector3.Up, turn), at + new Vector3(0, hop, 0)));
            }
    }

    private static Vector3 Center(int cell)
    {
        var c = Grid.FromIndex(cell);
        return new Vector3((c.X + 0.5f) * Grid.CellMeters, 0, (c.Y + 0.5f) * Grid.CellMeters);
    }

    private static float HalfWidth(SimWorld w, int cell) => w.Roads.Lanes[cell] * RoadNetwork.LaneWidth / 2;

    /// <summary>The sides by which the road enters and leaves a cell, coming from the first one; -1 at a dead end.</summary>
    private static (int back, int ahead) Ends(SimWorld w, int[] cells, int i)
    {
        int back = -1, ahead = -1;
        for (var d = 0; d < 4; d++)
        {
            var n = Grid.Neighbor(cells[i], d);
            if (n < 0) continue;
            if (i > 0 && n == cells[i - 1]) back = d;
            else if (i < cells.Length - 1 && n == cells[i + 1]) ahead = d;
        }
        // where the stretch ends it goes on straight if the road does, else round the corner
        int Out(int inner)
        {
            bool Road(int d) => d != inner && Grid.Neighbor(cells[i], d) is >= 0 and var n && w.Roads.Lanes[n] > 0;
            if (inner >= 0 && Road((inner + 2) % 4)) return (inner + 2) % 4;
            for (var d = 0; d < 4; d++) if (Road(d)) return d;
            return -1;
        }
        if (i == 0) back = Out(ahead);
        if (i == cells.Length - 1) ahead = Out(back);
        return (back, ahead);
    }

    private static Vector3 Way(int d)
    {
        var from = new Int2(5, 5);
        var to = Grid.FromIndex(Grid.Neighbor(Grid.Index(from), d));
        return new Vector3(to.X - from.X, 0, to.Y - from.Y);
    }

    private void Crowd(int cell, int back, int ahead, float half)
    {
        const float edge = Grid.CellMeters / 2f;
        var mid = Center(cell);
        var along = ahead >= 0 ? Way(ahead) : back >= 0 ? -Way(back) : Vector3.Right;
        var bend = ahead >= 0 && back >= 0 && (ahead + 2) % 4 != back;
        // a spot by how far along the road it is and how far to its side, round the corner where the road goes round it
        (Vector3 at, Vector3 along) Spot(float far, float side)
        {
            if (!bend) return (mid + along * far + new Vector3(-along.Z, 0, along.X) * side, along);
            var from = Way(back);
            var turn = (far / edge + 1) * Mathf.Pi / 4;
            var outward = -(along * Mathf.Cos(turn) + from * Mathf.Sin(turn));
            return (mid + (along + from) * edge + outward * (edge + side), along * Mathf.Sin(turn) - from * Mathf.Cos(turn));
        }
        for (var k = 0; k < PerCell; k++)
        {
            // the same people stand in the same place however often it is drawn
            uint h = (uint)(cell * 73856093 ^ k * 19349663);
            h = (h ^ h >> 13) * 1274126177;
            float a = (h & 255) / 255f - 0.5f, b = (h >> 8 & 255) / 255f - 0.5f;
            var row = k % 2 == 0 ? -0.5f : 0.5f;
            var (at, on) = Spot((k / 2 - 1.5f) * 5 + a * 2.5f, row * half + b * half * 0.5f);
            _stand[(h >> 16) % (uint)Shirts.Length].Add((at, Mathf.Atan2(on.X, on.Z) + b * 2.4f + (k % 3 == 0 ? Mathf.Pi : 0)));
        }
    }

    private void Close(SimWorld w, int cell, int side)
    {
        if (side < 0) return;
        var way = Way(side);
        var across = new Vector3(-way.Z, 0, way.X);
        var half = HalfWidth(w, cell);
        var n = Math.Max(2, Mathf.RoundToInt(half * 2 / 3.4f));
        for (var i = 0; i < n; i++)
            _barriers.AddChild(new MeshInstance3D
            {
                Mesh = _rail,
                Position = Center(cell) + way * (Grid.CellMeters / 2 - 2) + across * (((i + 0.5f) / n * 2 - 1) * half),
                Rotation = new Vector3(0, Mathf.Atan2(way.X, way.Z), 0),
            });
    }

    private static ShaderMaterial Paint() => Shaders.TexturedMaterial("concrete", 4f, 0.08f, 0.1f);

    /// <summary>Somebody with a sign, a little larger than life so they can be made out from above.</summary>
    private static ArrayMesh Person(Color shirt, bool mark)
    {
        var k = new MeshKit();
        Color skin = new(0.85f, 0.64f, 0.5f), trousers = new(0.16f, 0.18f, 0.24f), wood = new(0.62f, 0.45f, 0.28f), board = new(0.96f, 0.95f, 0.9f), ink = new(0.75f, 0.12f, 0.1f);
        k.Box(new(-0.42f, 0, -0.2f), new(-0.05f, 1.1f, 0.2f), trousers);
        k.Box(new(0.05f, 0, -0.2f), new(0.42f, 1.1f, 0.2f), trousers);
        k.Box(new(-0.5f, 1.1f, -0.28f), new(0.5f, 2.15f, 0.28f), shirt);
        k.Box(new(0.5f, 1.8f, -0.12f), new(0.72f, 2.9f, 0.12f), shirt.Darkened(0.15f));
        k.Prism(new(0, 2.2f, 0), 0.32f, 0.3f, 0.6f, 8, skin);
        k.Prism(new(0, 2.65f, 0), 0.36f, 0.22f, 0.25f, 8, new Color(0.14f, 0.1f, 0.08f));
        k.Box(new(0.55f, 2.2f, 0.12f), new(0.67f, 4.2f, 0.24f), wood);
        k.Box(new(-0.45f, 3.7f, 0.24f), new(1.65f, 5.1f, 0.34f), board, bottom: true);
        foreach (var z in new[] { 0.24f - 0.01f, 0.35f })
        {
            var n = z > 0.3f ? Vector3.Back : Vector3.Forward;
            void Stroke(float x0, float y0, float x1, float y1) => k.Quad(new(x0, y0, z), new(x1, y0, z), new(x1, y1, z), new(x0, y1, z), n, ink);
            if (mark)
            {
                // an exclamation mark
                Stroke(0.48f, 4.25f, 0.72f, 4.95f);
                Stroke(0.48f, 3.87f, 0.72f, 4.1f);
                continue;
            }
            Stroke(-0.2f, 4.6f, 1.4f, 4.8f);
            Stroke(-0.2f, 4.25f, 1.1f, 4.42f);
            Stroke(-0.2f, 3.92f, 1.3f, 4.08f);
        }
        return k.ToMesh(Paint());
    }

    /// <summary>A police barrier, three metres wide.</summary>
    private static ArrayMesh Rail()
    {
        var k = new MeshKit();
        Color white = new(0.94f, 0.94f, 0.92f), red = new(0.8f, 0.14f, 0.1f), steel = new(0.35f, 0.37f, 0.4f);
        foreach (var x in new[] { -1.25f, 1.25f })
        {
            k.Box(new(x - 0.08f, 0, -0.6f), new(x + 0.08f, 0.14f, 0.6f), steel);
            k.Box(new(x - 0.08f, 0, -0.08f), new(x + 0.08f, 1.3f, 0.08f), steel);
        }
        foreach (var (low, high) in new[] { (0.95f, 1.4f), (0.4f, 0.72f) })
            for (var i = 0; i < 6; i++)
                k.Box(new(-1.55f + i * 3.1f / 6, low, -0.1f), new(-1.55f + (i + 1) * 3.1f / 6, high, 0.1f), i % 2 == 0 ? red : white, bottom: true);
        return k.ToMesh(Paint());
    }
}
