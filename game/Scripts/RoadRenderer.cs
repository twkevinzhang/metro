using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Roads in 16×16-cell chunks: asphalt, sidewalks, lane markings, crosswalks, one-way arrows, street lights.</summary>
public partial class RoadRenderer : Node3D
{
    private const int Chunk = 16;
    private const int Chunks = Grid.Size / Chunk;
    private const float H = Grid.CellMeters / 2;

    private static readonly Color Asphalt = new(0.17f, 0.17f, 0.18f);
    private static readonly Color Sidewalk = new(0.62f, 0.61f, 0.58f);
    private static readonly Color White = new(0.92f, 0.92f, 0.9f);
    private static readonly Color Yellow = new(0.95f, 0.75f, 0.2f);

    private readonly MeshInstance3D[] _chunks = new MeshInstance3D[Chunks * Chunks];
    private readonly ulong[] _signature = new ulong[Chunks * Chunks];
    private readonly MeshKit _kit = new();
    private Material _mat = null!;
    private MultiMeshInstance3D _poles = null!, _lamps = null!, _pools = null!;
    private int _lightsVersion = -1;

    public bool Overlay;

    public override void _Ready()
    {
        _mat = Shaders.VertexColor(0.85f);
        for (var i = 0; i < _chunks.Length; i++)
        {
            _chunks[i] = new MeshInstance3D { Mesh = new ArrayMesh(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(_chunks[i]);
        }

        var pole = new MeshKit();
        pole.Box(new Vector3(-0.15f, 0, -0.15f), new Vector3(0.15f, 8, 0.15f), new Color(0.3f, 0.32f, 0.34f));
        pole.Box(new Vector3(-0.1f, 7.7f, -0.1f), new Vector3(0.1f, 7.9f, 2.6f), new Color(0.3f, 0.32f, 0.34f));
        _poles = NewMulti(pole.ToMesh(Shaders.VertexColor(0.6f)));
        var lamp = new MeshKit();
        lamp.Box(new Vector3(-0.35f, 7.45f, 2.0f), new Vector3(0.35f, 7.7f, 2.9f), Colors.White);
        _lamps = NewMulti(lamp.ToMesh(Shaders.Make(Shaders.Lamp)));
        _lamps.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        var pool = new PlaneMesh { Size = new Vector2(40, 40), CenterOffset = new Vector3(0, 0.08f, 2.4f) };
        pool.Material = Shaders.Make(Shaders.LightPool);
        _pools = NewMulti(pool);
        _pools.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
    }

    private MultiMeshInstance3D NewMulti(Mesh mesh)
    {
        var mmi = new MultiMeshInstance3D
        {
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh },
        };
        AddChild(mmi);
        return mmi;
    }

    public void Invalidate()
    {
        System.Array.Fill(_signature, 0UL);
        _lightsVersion = -1;
    }

    /// <summary>Rebuild only chunks whose road data (or congestion, in overlay mode) changed. Call under the sim lock.</summary>
    public void Sync(SimWorld w)
    {
        for (var cy = 0; cy < Chunks; cy++)
        for (var cx = 0; cx < Chunks; cx++)
        {
            var id = cy * Chunks + cx;
            var sig = Signature(w, cx, cy);
            if (sig == _signature[id]) continue;
            _signature[id] = sig;
            BuildChunk(w, cx, cy, (ArrayMesh)_chunks[id].Mesh);
        }
        if (_lightsVersion != w.Roads.Version)
        {
            _lightsVersion = w.Roads.Version;
            BuildLights(w);
        }
    }

    private ulong Signature(SimWorld w, int cx, int cy)
    {
        ulong h = 1469598103934665603UL ^ (Overlay ? 7UL : 0UL);
        var r = w.Roads;
        for (var y = cy * Chunk - 1; y <= cy * Chunk + Chunk; y++)
        for (var x = cx * Chunk - 1; x <= cx * Chunk + Chunk; x++)
        {
            if (x < 0 || y < 0 || x >= Grid.Size || y >= Grid.Size) continue;
            var i = Grid.Index(x, y);
            ulong v = r.Lanes[i] | (ulong)(byte)r.OneWay[i] << 8;
            if (Overlay && r.Lanes[i] > 0)
                for (var d = 0; d < 4; d++)
                    v = v * 31 + (ulong)(w.Traffic.Congestion(RoadNetwork.LinkId(i, d)) * 6);
            h = (h ^ v) * 1099511628211UL;
        }
        return h;
    }

    private static Color Heat(float c)
    {
        var g = new Color(0.25f, 0.75f, 0.35f);
        var y = new Color(0.98f, 0.8f, 0.2f);
        var r = new Color(0.9f, 0.18f, 0.15f);
        return c < 0.5f ? g.Lerp(y, c * 2) : y.Lerp(r, (c - 0.5f) * 2);
    }

    private void BuildChunk(SimWorld w, int cx, int cy, ArrayMesh mesh)
    {
        _kit.Clear();
        var r = w.Roads;
        for (var y = cy * Chunk; y < cy * Chunk + Chunk; y++)
        for (var x = cx * Chunk; x < cx * Chunk + Chunk; x++)
        {
            var i = Grid.Index(x, y);
            if (r.Lanes[i] == 0) continue;
            BuildCell(w, x, y, i);
        }
        _kit.ToMesh(_mat, mesh);
    }

    private void BuildCell(SimWorld w, int x, int y, int i)
    {
        var r = w.Roads;
        var cx = (x + 0.5f) * Grid.CellMeters;
        var cz = (y + 0.5f) * Grid.CellMeters;
        var hw = r.Lanes[i] * 3.5f / 2;
        var conn = new bool[4];
        var n = 0;
        for (var d = 0; d < 4; d++)
        {
            conn[d] = r.IsRoad(Grid.Neighbor(i, d));
            if (conn[d]) n++;
        }
        var intersection = n >= 3;
        var oneWay = r.OneWay[i];

        // asphalt
        var core = Overlay ? Heat(0) : Asphalt;
        _kit.FlatRect(cx - hw, cz - hw, cx + hw, cz + hw, 0.02f, core);
        for (var d = 0; d < 4; d++)
        {
            if (!conn[d]) continue;
            var col = Asphalt;
            if (Overlay)
            {
                var out1 = w.Traffic.Congestion(RoadNetwork.LinkId(i, d));
                var nb = Grid.Neighbor(i, d);
                var in1 = w.Traffic.Congestion(RoadNetwork.LinkId(nb, (d + 2) & 3));
                col = Heat(Math.Max(out1, in1));
            }
            Arm(cx, cz, d, hw, H, -hw, hw, 0.02f, col);
        }

        // sidewalks
        const float sw = 2.4f;
        for (var d = 0; d < 4; d++)
        {
            if (conn[d])
            {
                Arm(cx, cz, d, hw, H, hw, hw + sw, 0.06f, Sidewalk);
                Arm(cx, cz, d, hw, H, -hw - sw, -hw, 0.06f, Sidewalk);
            }
            else Arm(cx, cz, d, hw, hw + sw, -hw - sw, hw + sw, 0.06f, Sidewalk);
        }
        foreach (var (sx, sz) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
            _kit.FlatRect(cx + sx * hw, cz + sz * hw, cx + sx * (hw + sw), cz + sz * (hw + sw), 0.06f, Sidewalk);

        if (Overlay) return;

        // markings
        for (var d = 0; d < 4; d++)
        {
            if (!conn[d]) continue;
            var start = intersection ? hw + (r.Lanes[i] <= 4 ? 4.6f : 0.5f) : 0;
            if (oneWay < 0)
            {
                Arm(cx, cz, d, start, H, -0.12f, 0.12f, 0.04f, Yellow);
                var per = r.Lanes[i] / 2;
                for (var k = 1; k < per; k++)
                {
                    Dashed(cx, cz, d, start, k * 3.5f);
                    Dashed(cx, cz, d, start, -k * 3.5f);
                }
            }
            else
            {
                for (var k = 1; k < r.Lanes[i]; k++) Dashed(cx, cz, d, start, -hw + k * 3.5f);
            }

            if (intersection && r.Lanes[i] <= 4)
            {
                for (var s = -hw + 0.4f; s < hw - 0.3f; s += 1.1f)
                    Arm(cx, cz, d, hw + 1.0f, hw + 3.6f, s, s + 0.55f, 0.04f, White);
                // stop bar on the incoming half (right-hand traffic)
                var (lo, hi) = oneWay >= 0 ? (-hw, hw) : (-hw, 0f);
                Arm(cx, cz, d, hw + 4.0f, hw + 4.5f, lo, hi, 0.04f, White);
            }
        }

        if (oneWay >= 0 && !intersection) Arrow(cx, cz, oneWay);
    }

    /// <summary>Rectangle along direction d from the cell center: along a0..a1, lateral l0..l1 (lateral = +90° clockwise).</summary>
    private void Arm(float cx, float cz, int d, float a0, float a1, float l0, float l1, float y, Color c)
    {
        var off = Dirs.Offsets[d];
        float ax = off.X, az = off.Y;
        float lx = -az, lz = ax;
        var p0 = new Vector2(cx + ax * a0 + lx * l0, cz + az * a0 + lz * l0);
        var p1 = new Vector2(cx + ax * a1 + lx * l1, cz + az * a1 + lz * l1);
        _kit.FlatRect(p0.X, p0.Y, p1.X, p1.Y, y, c);
    }

    private void Dashed(float cx, float cz, int d, float start, float lateral)
    {
        const float dash = 3f, period = 6f;
        var off = Dirs.Offsets[d];
        var world0 = off.X != 0 ? cx : cz;
        var sign = off.X + off.Y;
        for (var a = start; a < H; a += 0.5f)
        {
            var wpos = world0 + sign * a;
            var phase = ((wpos % period) + period) % period;
            if (phase >= dash) continue;
            var len = Math.Min(Math.Min(dash - phase, H - a), 3f);
            Arm(cx, cz, d, a, a + len, lateral - 0.08f, lateral + 0.08f, 0.04f, White);
            a += len - 0.5f;
        }
    }

    private void Arrow(float cx, float cz, int d)
    {
        var off = Dirs.Offsets[d];
        var f = new Vector3(off.X, 0, off.Y);
        var l = new Vector3(-off.Y, 0, off.X);
        var c = new Vector3(cx, 0.05f, cz);
        _kit.Tri(c + f * 4.5f, c + f * 1.0f + l * 2.2f, c + f * 1.0f - l * 2.2f, Vector3.Up, White);
        _kit.Quad(c + f * 1.0f + l * 0.7f, c + f * 1.0f - l * 0.7f, c - f * 4f - l * 0.7f, c - f * 4f + l * 0.7f, Vector3.Up, White);
    }

    private void BuildLights(SimWorld w)
    {
        var r = w.Roads;
        var poles = new System.Collections.Generic.List<Transform3D>();
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (r.Lanes[i] == 0 || r.IsIntersection(i)) continue;
            var p = Grid.FromIndex(i);
            if ((p.X + p.Y) % 2 != 0) continue;
            var horizontal = r.IsRoad(Grid.Neighbor(i, 0)) || r.IsRoad(Grid.Neighbor(i, 2));
            var hw = r.Lanes[i] * 3.5f / 2;
            var side = (p.X / 2 + p.Y / 2) % 2 == 0 ? 1 : -1;
            var center = new Vector3((p.X + 0.5f) * Grid.CellMeters, 0, (p.Y + 0.5f) * Grid.CellMeters);
            // pole arm points along local +Z; rotate so it reaches over the road
            Vector3 pos;
            float yaw;
            if (horizontal)
            {
                pos = center + new Vector3(0, 0, side * (hw + 1.2f));
                yaw = side > 0 ? Mathf.Pi : 0;
            }
            else
            {
                pos = center + new Vector3(side * (hw + 1.2f), 0, 0);
                yaw = side > 0 ? -Mathf.Pi / 2 : Mathf.Pi / 2;
            }
            poles.Add(new Transform3D(new Basis(Vector3.Up, yaw), pos));
        }
        foreach (var mm in new[] { _poles.Multimesh, _lamps.Multimesh, _pools.Multimesh })
        {
            mm.InstanceCount = poles.Count;
            for (var k = 0; k < poles.Count; k++) mm.SetInstanceTransform(k, poles[k]);
        }
    }
}
