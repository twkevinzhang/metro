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
    private static readonly Color Sidewalk = new(0.52f, 0.51f, 0.49f);
    private static readonly Color White = new(0.92f, 0.92f, 0.9f);
    private static readonly Color Yellow = new(0.95f, 0.75f, 0.2f);
    private static readonly Color HighwayAsphalt = new(0.12f, 0.12f, 0.13f);
    private static readonly Color Shoulder = new(0.4f, 0.4f, 0.4f);
    private static readonly Color Barrier = new(0.74f, 0.74f, 0.72f);
    private const float ShoulderWidth = 1.6f;
    /// <summary>Raises the cell being built: bridge decks sit just above the water.</summary>
    private float _lift;
    /// <summary>Height of the road being built at a place along z, where the highway climbs over a street.</summary>
    private Func<float, float>? _slope;
    private static readonly Color Concrete = new(0.6f, 0.6f, 0.58f);
    private static readonly Color BusLanePaint = new(0.33f, 0.12f, 0.1f);

    private readonly MeshInstance3D[] _chunks = new MeshInstance3D[Chunks * Chunks];
    private readonly ulong[] _signature = new ulong[Chunks * Chunks];
    private readonly MeshKit _kit = new();
    /// <summary>How far, in cells, a road that leaves the map runs on into the haze.</summary>
    private const int BeyondCells = 60;
    private MeshInstance3D _beyond = null!, _decks = null!;
    private Material _mat = null!;
    private MultiMeshInstance3D _poles = null!, _lamps = null!, _pools = null!, _utilityPoles = null!, _wires = null!;
    private const float WireHeight = 9.4f;
    private int _lightsVersion = -1;

    public bool Overlay;

    public override void _Ready()
    {
        _mat = Shaders.TexturedMaterial("asphalt", 6f, 0.55f, 0.35f, keepBright: true, clayTone: 0.74f);
        for (var i = 0; i < _chunks.Length; i++)
        {
            _chunks[i] = new MeshInstance3D { Mesh = new ArrayMesh(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(_chunks[i]);
        }
        _beyond = new MeshInstance3D { Mesh = new ArrayMesh(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_beyond);
        _decks = new MeshInstance3D { Mesh = new ArrayMesh() };
        AddChild(_decks);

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

        // wooden utility pole with a crossarm (arm along local X)
        var wood = new Color(0.42f, 0.32f, 0.22f);
        var up = new MeshKit();
        up.Prism(Vector3.Zero, 0.22f, 0.16f, 10f, 6, wood);
        up.Box(new Vector3(-1.2f, 9.2f, -0.1f), new Vector3(1.2f, 9.45f, 0.1f), wood);
        foreach (var x in new[] { -1f, 1f })
            up.Box(new Vector3(x - 0.07f, 9.45f, -0.07f), new Vector3(x + 0.07f, 9.75f, 0.07f), new Color(0.82f, 0.85f, 0.8f));
        _utilityPoles = NewMulti(up.ToMesh(Shaders.VertexColor(0.85f)));
        _wires = NewMulti(WireSpan());
        _wires.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
    }

    /// <summary>Two sagging wires running along local +Z from 0 to two cells, hung from crossarm ends.</summary>
    private static ArrayMesh WireSpan()
    {
        var k = new MeshKit();
        var len = Grid.CellMeters * 2;
        var col = new Color(0.12f, 0.12f, 0.13f);
        const int segs = 8;
        foreach (var x in new[] { -1f, 1f })
        for (var i = 0; i < segs; i++)
        {
            float Y(float t) => WireHeight + 0.3f - 1.1f * 4 * t * (1 - t);
            var t0 = i / (float)segs;
            var t1 = (i + 1) / (float)segs;
            var a = new Vector3(x, Y(t0), t0 * len);
            var b = new Vector3(x, Y(t1), t1 * len);
            var w = new Vector3(0, 0.05f, 0);
            k.Quad(a - w, b - w, b + w, a + w, Vector3.Right, col);
            var s = new Vector3(0.05f, 0, 0);
            k.Quad(a - s, a + s, b + s, b - s, Vector3.Up, col);
        }
        return k.ToMesh(Shaders.VertexColor(0.9f));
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
        // the congestion colours are the point of the overlay: a pale domain map must not wash them out
        ((ShaderMaterial)_mat).SetShaderParameter("clay_keep", Overlay ? 1f : 0f);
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
            BuildBeyond(w);
            BuildDecks(w.Roads);
            BuildLights(w);
        }
    }

    /// <summary>The roads beyond the edge: scenery only, so plain strips with the lines that the last cell ends on.</summary>
    private void BuildBeyond(SimWorld w)
    {
        _kit.Clear();
        const float end = BeyondCells * Grid.CellMeters;
        foreach (var gate in w.Gates)
        {
            var c = Grid.FromIndex(gate);
            float cx = (c.X + 0.5f) * Grid.CellMeters, cz = (c.Y + 0.5f) * Grid.CellMeters;
            var d = (int)SimWorld.GateSide(gate);
            var hw = w.Roads.Lanes[gate] * 3.5f / 2;
            var highway = w.Roads.Highway[gate];
            _lift = w.Water[gate] ? TerrainRenderer.WaterY + 0.05f : 0;
            Arm(cx, cz, d, H, end, -hw, hw, 0.02f, highway ? HighwayAsphalt : Asphalt);
            var verge = highway ? ShoulderWidth : 2.4f;
            foreach (var s in new[] { 1, -1 })
            {
                Arm(cx, cz, d, H, end, s * hw, s * (hw + verge), highway ? 0.03f : 0.06f, highway ? Shoulder : Sidewalk);
                if (highway) Arm(cx, cz, d, H, end, s * (hw - 0.3f), s * (hw - 0.12f), 0.04f, White);
                for (var k = 1; k < w.Roads.Lanes[gate] / 2; k++)
                    for (var a = H; a < end; a += 6) Arm(cx, cz, d, a, a + 3, s * k * 3.5f - 0.08f, s * k * 3.5f + 0.08f, 0.04f, White);
            }
            if (highway) ArmBox(cx, cz, d, H, end, -0.3f, 0.3f, 0, 0.9f, Barrier);
            else Arm(cx, cz, d, H, end, -0.12f, 0.12f, 0.04f, Yellow);
        }
        _kit.ToMesh(_mat, (ArrayMesh)_beyond.Mesh);
    }

    /// <summary>What carries the highway over a street: walls that hold up the ramps of earth on both sides, and the bridge between them.</summary>
    private void BuildDecks(RoadNetwork r)
    {
        _kit.Clear();
        const float thick = 1.1f, step = 4;
        foreach (var it in r.Interchanges)
        {
            var c = it.Centre;
            var cell = Grid.Index(c);
            float cx = (c.X + 0.5f) * Grid.CellMeters, cz = (c.Y + 0.5f) * Grid.CellMeters;
            var half = r.Lanes[cell] * 3.5f / 2 + ShoulderWidth;
            var open = StreetUnder(r, cell) * 3.5f / 2 + 3.4f;
            Vector3 P(float x, float y, float z) => new(cx + x, y, cz + z);
            foreach (var end in new[] { -1, 1 })
            {
                _kit.Quad(P(-half, 0, end * open), P(half, 0, end * open), P(half, Interchange.DeckHeight, end * open), P(-half, Interchange.DeckHeight, end * open), new Vector3(0, 0, -end), Concrete);
                for (var z = 0f; z < Interchange.Half * Grid.CellMeters;)
                {
                    var next = z < open ? open : z + step;
                    float h0 = Interchange.Height(z), h1 = Interchange.Height(next), z0 = end * z, z1 = end * next;
                    // over the street only the bridge itself, beyond it a wall down to the ground
                    float b0 = z < open ? h0 - thick : 0, b1 = z < open ? h1 - thick : 0;
                    foreach (var side in new[] { -1, 1 })
                        _kit.Quad(P(side * half, b0, z0), P(side * half, b1, z1), P(side * half, h1, z1), P(side * half, h0, z0), new Vector3(side, 0, 0), Concrete);
                    _kit.Quad(P(-half, h0 - 0.05f, z0), P(half, h0 - 0.05f, z0), P(half, h1 - 0.05f, z1), P(-half, h1 - 0.05f, z1), Vector3.Up, Concrete);
                    if (z < open) _kit.Quad(P(-half, b0, z0), P(half, b0, z0), P(half, b1, z1), P(-half, b1, z1), Vector3.Down, Concrete);
                    z = next;
                }
            }
        }
        _kit.ToMesh(_mat, (ArrayMesh)_decks.Mesh);
    }

    /// <summary>Lanes of the street that passes under the highway.</summary>
    private static byte StreetUnder(RoadNetwork r, int cell) => Math.Max(r.Lanes[Grid.Neighbor(cell, (int)Dir4.E)], r.Lanes[Grid.Neighbor(cell, (int)Dir4.W)]);

    private ulong Signature(SimWorld w, int cx, int cy)
    {
        ulong h = 1469598103934665603UL ^ (Overlay ? 7UL : 0UL) ^ (Settings.Signals ? 8UL : 0UL);
        var r = w.Roads;
        for (var y = cy * Chunk - 1; y <= cy * Chunk + Chunk; y++)
        for (var x = cx * Chunk - 1; x <= cx * Chunk + Chunk; x++)
        {
            if (x < 0 || y < 0 || x >= Grid.Size || y >= Grid.Size) continue;
            var i = Grid.Index(x, y);
            ulong v = r.Lanes[i] | (ulong)(byte)r.OneWay[i] << 8 | (r.BusLane[i] ? 1UL << 16 : 0) | (r.Highway[i] ? 1UL << 17 : 0) | (w.Water[i] ? 1UL << 18 : 0)
                | ((x == 0 || y == 0 || x == Grid.Size - 1 || y == Grid.Size - 1) && w.IsGate(i) ? 1UL << 19 : 0)
                | (r.IsMerge(i) ? 1UL << 20 : 0) | (r.IsOverpass(i) ? 1UL << 21 : 0) | (ulong)(r.Level(RoadNetwork.LinkId(i, (int)Dir4.S)) + 1) << 22;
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
        var conn = new bool[4];
        var n = 0;
        for (var d = 0; d < 4; d++)
        {
            conn[d] = r.IsRoad(Grid.Neighbor(i, d));
            if (conn[d]) n++;
        }
        // a gate's road carries on off the map
        var way = w.IsGate(i) ? (int)SimWorld.GateSide(i) : -1;
        if (way >= 0)
        {
            conn[way] = true;
            n++;
        }
        var bridge = w.Water[i];
        _lift = bridge ? TerrainRenderer.WaterY + 0.05f : 0;
        if (way < 0 && r.IsBend(i, out var bendA, out var bendB))
        {
            BuildBend(w, i, cx, cz, bendA, bendB, r.Lanes[i] * 3.5f / 2, bridge);
            return;
        }
        var climbs = r.Level(RoadNetwork.LinkId(i, (int)Dir4.S)) > 0 || r.Level(RoadNetwork.LinkId(i, (int)Dir4.N)) > 0;
        if (r.IsOverpass(i))
        {
            var beside = Grid.Neighbor(i, (int)Dir4.E);
            Pave(w, i, cx, cz, [true, false, true, false], -1, StreetUnder(r, i), r.OneWay[beside], false);
            conn = [false, true, false, true];
        }
        if (climbs)
        {
            var link = RoadNetwork.LinkId(i, (int)(r.Level(RoadNetwork.LinkId(i, (int)Dir4.S)) > 0 ? Dir4.S : Dir4.N));
            _slope = z => r.Height(link, z);
        }
        Pave(w, i, cx, cz, conn, way, r.Lanes[i], r.OneWay[i], r.Highway[i]);
        _slope = null;
    }

    /// <summary>A straight piece of road or a junction, with arms to the sides it is connected on.</summary>
    private void Pave(SimWorld w, int i, float cx, float cz, bool[] conn, int way, byte lanes, sbyte oneWay, bool highway)
    {
        var r = w.Roads;
        var hw = lanes * 3.5f / 2;
        var bridge = w.Water[i];
        // where ramps meet the highway or a street without lights it runs straight through, open at the side
        var merge = r.IsMerge(i);
        const float rampHalf = Interchange.RampLanes * 3.5f / 2;
        var intersection = !merge && conn[0] && conn[1] && (conn[2] || conn[3]) || !merge && conn[2] && conn[3] && (conn[0] || conn[1]);
        bool Ramp(int d) => merge && Grid.Neighbor(i, d) is >= 0 and var nb && r.Highway[nb] && r.OneWay[nb] >= 0;

        // asphalt; on the congestion map each arm has its own colour and the middle of the cell the worst of them
        var plain = highway ? HighwayAsphalt : Asphalt;
        var worst = 0f;
        for (var d = 0; d < 4; d++)
        {
            if (!conn[d]) continue;
            var col = plain;
            if (Overlay && d != way)
            {
                var jam = Math.Max(w.Traffic.Congestion(RoadNetwork.LinkId(i, d)), w.Traffic.Congestion(RoadNetwork.LinkId(Grid.Neighbor(i, d), (d + 2) & 3)));
                worst = Math.Max(worst, jam);
                col = Heat(jam);
            }
            var half = Ramp(d) ? rampHalf : hw;
            Arm(cx, cz, d, hw, H, -half, half, 0.02f, col);
        }
        Strip(cx - hw, cz - hw, cx + hw, cz + hw, 0.02f, Overlay ? Heat(worst) : plain);

        // sidewalks; the highway has hard shoulders, guard rails and a central barrier instead
        const float sw = 2.4f;
        if (highway)
        {
            for (var d = 0; d < 4; d++)
            {
                var side1 = conn[(d + 1) & 3];
                var side3 = conn[(d + 3) & 3];
                if (!conn[d] || Ramp(d)) continue;
                // lateral + is the side of direction d+1
                var a0 = merge ? rampHalf : intersection ? hw + ShoulderWidth : 0;
                Arm(cx, cz, d, side1 ? a0 : 0, H, hw, hw + ShoulderWidth, 0.03f, Shoulder);
                Arm(cx, cz, d, side3 ? a0 : 0, H, -hw - ShoulderWidth, -hw, 0.03f, Shoulder);
                if (Overlay) continue;
                ArmBox(cx, cz, d, side1 ? a0 : 0, H, hw + ShoulderWidth - 0.25f, hw + ShoulderWidth, 0, 0.75f, Barrier);
                ArmBox(cx, cz, d, side3 ? a0 : 0, H, -hw - ShoulderWidth, -hw - ShoulderWidth + 0.25f, 0, 0.75f, Barrier);
                Arm(cx, cz, d, side1 ? a0 : 0, H, hw - 0.3f, hw - 0.12f, 0.04f, White);
                Arm(cx, cz, d, side3 ? a0 : 0, H, -hw + 0.12f, -hw + 0.3f, 0.04f, White);
                if (!intersection && oneWay < 0) ArmBox(cx, cz, d, 0, H, -0.3f, 0.3f, 0, 0.9f, Barrier);
            }
        }
        else
        {
            for (var d = 0; d < 4; d++)
            {
                if (Ramp(d))
                {
                    foreach (var side in new[] { -1, 1 })
                    {
                        if (hw > rampHalf + ShoulderWidth) Arm(cx, cz, d, hw, hw + sw, side * (rampHalf + ShoulderWidth), side * hw, 0.06f, Sidewalk);
                        Arm(cx, cz, d, hw, H, side * rampHalf, side * (rampHalf + ShoulderWidth), 0.03f, Shoulder);
                        if (Overlay) continue;
                        ArmBox(cx, cz, d, hw + sw, H, side * (rampHalf + ShoulderWidth - 0.25f), side * (rampHalf + ShoulderWidth), 0, 0.75f, Barrier);
                        Arm(cx, cz, d, hw, H, side * (rampHalf - 0.3f), side * (rampHalf - 0.12f), 0.04f, White);
                    }
                }
                else if (conn[d])
                {
                    Arm(cx, cz, d, hw, H, hw, hw + sw, 0.06f, Sidewalk);
                    Arm(cx, cz, d, hw, H, -hw - sw, -hw, 0.06f, Sidewalk);
                    if (bridge && !Overlay)
                    {
                        // parapets
                        ArmBox(cx, cz, d, 0, H, hw + sw - 0.3f, hw + sw, 0, 1.1f, Barrier);
                        ArmBox(cx, cz, d, 0, H, -hw - sw, -hw - sw + 0.3f, 0, 1.1f, Barrier);
                    }
                }
                else Arm(cx, cz, d, hw, hw + sw, -hw - sw, hw + sw, 0.06f, Sidewalk);
            }
            foreach (var (sx, sz) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
                _kit.FlatRect(cx + sx * hw, cz + sz * hw, cx + sx * (hw + sw), cz + sz * (hw + sw), 0.06f + _lift, Sidewalk);
        }

        if (Overlay) return;

        // markings
        for (var d = 0; d < 4; d++)
        {
            if (!conn[d] || Ramp(d)) continue;
            var start = intersection ? hw + (lanes <= 4 ? 4.6f : 0.5f) : 0;

            // bus lanes: the kerb lane of each direction that has one, painted red
            var nb = d == way ? i : Grid.Neighbor(i, d);
            var armHw = (intersection ? r.Lanes[nb] : lanes) * 3.5f / 2;
            if (r.BusLaneActive(RoadNetwork.LinkId(i, d))) Arm(cx, cz, d, start, H, armHw - 3.3f, armHw - 0.25f, 0.03f, BusLanePaint);
            if (d != way && r.BusLaneActive(RoadNetwork.LinkId(nb, (d + 2) & 3))) Arm(cx, cz, d, start, H, -armHw + 0.25f, -armHw + 3.3f, 0.03f, BusLanePaint);
            if (oneWay < 0)
            {
                if (!highway || intersection) Arm(cx, cz, d, start, H, -0.12f, 0.12f, 0.04f, Yellow);
                var per = lanes / 2;
                for (var k = 1; k < per; k++)
                {
                    Dashed(cx, cz, d, start, k * 3.5f);
                    Dashed(cx, cz, d, start, -k * 3.5f);
                }
            }
            else
            {
                for (var k = 1; k < lanes; k++) Dashed(cx, cz, d, start, -hw + k * 3.5f);
            }

            if (intersection && r.PaintedStopLine(i) is { } line)
            {
                for (var s = -hw + 0.4f; s < hw - 0.3f; s += 1.1f)
                    Arm(cx, cz, d, hw + 1.0f, hw + 3.6f, s, s + 0.55f, 0.04f, White);
                // where there are traffic lights, the light on the road is the stop line (SignalRenderer)
                if (Settings.Signals) continue;
                // stop bar on the incoming half (right-hand traffic)
                var (lo, hi) = oneWay >= 0 ? (-hw, hw) : (-hw, 0f);
                Arm(cx, cz, d, line - 0.25f, line + 0.25f, lo, hi, 0.04f, White);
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
        Strip(p0.X, p0.Y, p1.X, p1.Y, y, c);
    }

    /// <summary>Rectangle between two corners, laid on the slope if there is one.</summary>
    private void Strip(float x0, float z0, float x1, float z1, float y, Color c)
    {
        if (_slope is null)
        {
            _kit.FlatRect(x0, z0, x1, z1, y + _lift, c);
            return;
        }
        foreach (var (a, b) in Pieces(z0, z1))
            _kit.Quad(new(x0, y + _slope(a), a), new(x1, y + _slope(a), a), new(x1, y + _slope(b), b), new(x0, y + _slope(b), b), Vector3.Up, c);
    }

    /// <summary>A stretch along z in pieces short enough to follow the slope, cut at the same places whatever lies on it.</summary>
    private static System.Collections.Generic.IEnumerable<(float A, float B)> Pieces(float z0, float z1)
    {
        if (z1 < z0) (z0, z1) = (z1, z0);
        const float step = 2;
        for (var a = z0; a < z1 - 0.001f;)
        {
            var b = Math.Min(z1, (MathF.Floor(a / step + 0.001f) + 1) * step);
            yield return (a, b);
            a = b;
        }
    }

    /// <summary>Like <see cref="Arm"/>, but a box from height y0 to y1.</summary>
    private void ArmBox(float cx, float cz, int d, float a0, float a1, float l0, float l1, float y0, float y1, Color c)
    {
        var off = Dirs.Offsets[d];
        float ax = off.X, az = off.Y;
        float lx = -az, lz = ax;
        var p0 = new Vector2(cx + ax * a0 + lx * l0, cz + az * a0 + lz * l0);
        var p1 = new Vector2(cx + ax * a1 + lx * l1, cz + az * a1 + lz * l1);
        if (_slope is not null)
        {
            float x0 = Math.Min(p0.X, p1.X), x1 = Math.Max(p0.X, p1.X);
            foreach (var (a, b) in Pieces(p0.Y, p1.Y))
            {
                float ha = _slope(a), hb = _slope(b);
                _kit.Quad(new(x0, y1 + ha, a), new(x1, y1 + ha, a), new(x1, y1 + hb, b), new(x0, y1 + hb, b), Vector3.Up, c);
                foreach (var (x, out_) in new[] { (x0, Vector3.Left), (x1, Vector3.Right) })
                    _kit.Quad(new(x, y0 + ha, a), new(x, y0 + hb, b), new(x, y1 + hb, b), new(x, y1 + ha, a), out_, c);
            }
            return;
        }
        _kit.Box(new Vector3(Math.Min(p0.X, p1.X), y0 + _lift, Math.Min(p0.Y, p1.Y)), new Vector3(Math.Max(p0.X, p1.X), y1 + _lift, Math.Max(p0.Y, p1.Y)), c);
    }

    /// <summary>
    /// A corner cell as a quarter-circle around the cell's inner corner: the centre line has radius half a cell,
    /// so it meets the straight road in the middle of each side. Vehicles follow the same arc (Traffic.Place).
    /// </summary>
    private void BuildBend(SimWorld w, int i, float cx, float cz, int dA, int dB, float hw, bool bridge)
    {
        var r = w.Roads;
        Int2 a = Dirs.Offsets[dA], b = Dirs.Offsets[dB];
        float kx = cx + (a.X + b.X) * H, kz = cz + (a.Y + b.Y) * H;
        const int segs = 10;
        const float sw = 2.4f;

        Vector3 P(float t, float rad, float y)
        {
            var th = t * Mathf.Pi / 2;
            float cos = Mathf.Cos(th), sin = Mathf.Sin(th);
            return new Vector3(kx + (-b.X * cos - a.X * sin) * rad, y + _lift, kz + (-b.Y * cos - a.Y * sin) * rad);
        }
        void Band(float r0, float r1, float t0, float t1, float y, Color c)
        {
            r0 = Math.Max(0, r0);
            if (r1 <= r0) return;
            var n = Math.Max(1, (int)MathF.Ceiling((t1 - t0) * segs));
            for (var s = 0; s < n; s++)
            {
                float u0 = t0 + (t1 - t0) * s / n, u1 = t0 + (t1 - t0) * (s + 1) / n;
                _kit.Quad(P(u0, r0, y), P(u0, r1, y), P(u1, r1, y), P(u1, r0, y), Vector3.Up, c);
            }
        }
        void Dashes(float rad)
        {
            for (var k = 0; k < 4; k++) Band(rad - 0.08f, rad + 0.08f, k / 4f + 0.03f, k / 4f + 0.15f, 0.04f, White);
        }

        var ramp = r.Highway[i];
        var col = ramp ? HighwayAsphalt : Asphalt;
        if (Overlay)
        {
            var worst = 0f;
            foreach (var d in new[] { dA, dB })
            {
                worst = Math.Max(worst, w.Traffic.Congestion(RoadNetwork.LinkId(i, d)));
                worst = Math.Max(worst, w.Traffic.Congestion(RoadNetwork.LinkId(Grid.Neighbor(i, d), (d + 2) & 3)));
            }
            col = Heat(worst);
        }
        Band(H - hw, H + hw, 0, 1, 0.02f, col);
        var verge = ramp ? ShoulderWidth : sw;
        Band(H - hw - verge, H - hw, 0, 1, ramp ? 0.03f : 0.06f, ramp ? Shoulder : Sidewalk);
        Band(H + hw, H + hw + verge, 0, 1, ramp ? 0.03f : 0.06f, ramp ? Shoulder : Sidewalk);
        if (Overlay) return;

        if (ramp)
        {
            foreach (var edge in new[] { H - hw + 0.12f, H + hw - 0.3f }) Band(edge, edge + 0.18f, 0, 1, 0.04f, White);
            foreach (var edge in new[] { H - hw - verge, H + hw + verge - 0.25f })
            {
                Band(edge, edge + 0.25f, 0, 1, 0.75f, Barrier);
                for (var s = 0; s < segs; s++)
                    foreach (var rad in new[] { edge, edge + 0.25f })
                    {
                        Vector3 p0 = P(s / (float)segs, rad, 0), p1 = P((s + 1) / (float)segs, rad, 0), up = new(0, 0.75f, 0);
                        var out_ = (p0 - new Vector3(kx, p0.Y, kz)).Normalized();
                        _kit.Quad(p0, p1, p1 + up, p0 + up, rad == edge ? -out_ : out_, Barrier);
                    }
            }
        }
        else if (bridge)
            for (var s = 0; s < segs; s++)
            {
                // parapet along the outer kerb
                Vector3 p0 = P(s / (float)segs, H + hw + sw - 0.15f, 0), p1 = P((s + 1) / (float)segs, H + hw + sw - 0.15f, 0);
                var up = new Vector3(0, 1.1f, 0);
                _kit.Quad(p0, p1, p1 + up, p0 + up, (p0 - new Vector3(kx, p0.Y, kz)).Normalized(), Barrier);
                _kit.Quad(p0, p1, p1 + up, p0 + up, (new Vector3(kx, p0.Y, kz) - p0).Normalized(), Barrier);
            }

        var lanes = r.Lanes[i];
        if (r.BusLane[i] && (r.OneWay[i] >= 0 ? lanes : lanes / 2) >= 2)
        {
            Band(H + hw - 3.3f, H + hw - 0.25f, 0, 1, 0.03f, BusLanePaint);
            if (r.OneWay[i] < 0) Band(H - hw + 0.25f, H - hw + 3.3f, 0, 1, 0.03f, BusLanePaint);
        }
        if (r.OneWay[i] < 0)
        {
            Band(H - 0.12f, H + 0.12f, 0, 1, 0.04f, Yellow);
            for (var k = 1; k < lanes / 2; k++)
            {
                Dashes(H + k * 3.5f);
                Dashes(H - k * 3.5f);
            }
        }
        else
            for (var k = 1; k < lanes; k++) Dashes(H - hw + k * 3.5f);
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
        _water = w.Water;
        var poles = new System.Collections.Generic.List<Transform3D>();
        var pools = new System.Collections.Generic.List<Transform3D>();
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (r.Lanes[i] == 0 || r.IsIntersection(i) || r.IsBend(i, out _, out _)) continue;
            var p = Grid.FromIndex(i);
            if ((p.X + p.Y) % 2 != 0) continue;
            var horizontal = !r.IsOverpass(i) && (r.IsRoad(Grid.Neighbor(i, 0)) || r.IsRoad(Grid.Neighbor(i, 2)));
            var hw = r.Lanes[i] * 3.5f / 2;
            var side = (p.X / 2 + p.Y / 2) % 2 == 0 ? 1 : -1;
            var z = (p.Y + 0.5f) * Grid.CellMeters;
            var center = new Vector3((p.X + 0.5f) * Grid.CellMeters, r.Height(RoadNetwork.LinkId(i, (int)Dir4.S), z), z);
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
            var stands = new Basis(Vector3.Up, yaw);
            poles.Add(new Transform3D(stands, pos));
            // the light lies on the road, which may slope
            var link = RoadNetwork.LinkId(i, (int)Dir4.S);
            var climb = MathF.Atan2(r.Height(link, z + 4) - r.Height(link, z - 4), 8);
            pools.Add(new Transform3D(new Basis(Vector3.Left, climb) * stands, pos));
        }
        foreach (var (mm, list) in new[] { (_poles.Multimesh, poles), (_lamps.Multimesh, poles), (_pools.Multimesh, pools) })
        {
            mm.InstanceCount = list.Count;
            for (var k = 0; k < list.Count; k++) mm.SetInstanceTransform(k, list[k]);
        }
        BuildUtilityPoles(r);
    }

    /// <summary>Poles on odd cells (lamps use even ones), always on the north / west side; wires span pole to pole.</summary>
    private void BuildUtilityPoles(RoadNetwork r)
    {
        var poles = new System.Collections.Generic.List<Transform3D>();
        var spans = new System.Collections.Generic.List<Transform3D>();
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (!HasUtilityPole(r, i, out var horizontal)) continue;
            var p = Grid.FromIndex(i);
            var hw = r.Lanes[i] * 3.5f / 2;
            var center = new Vector3((p.X + 0.5f) * Grid.CellMeters, 0, (p.Y + 0.5f) * Grid.CellMeters);
            var pos = horizontal ? center + new Vector3(0, 0, -(hw + 3.2f)) : center + new Vector3(-(hw + 3.2f), 0, 0);
            // crossarm across the road direction
            var basis = horizontal ? new Basis(Vector3.Up, Mathf.Pi / 2) : Basis.Identity;
            poles.Add(new Transform3D(basis, pos));
            var ahead = horizontal ? Grid.Index(p.X + 2, p.Y) : Grid.Index(p.X, p.Y + 2);
            var mid = horizontal ? Grid.Index(p.X + 1, p.Y) : Grid.Index(p.X, p.Y + 1);
            var inBounds = horizontal ? p.X + 2 < Grid.Size : p.Y + 2 < Grid.Size;
            if (!inBounds || r.Lanes[mid] == 0 || !HasUtilityPole(r, ahead, out var h2) || h2 != horizontal) continue;
            // the span mesh runs along +Z; horizontal roads run along +X
            var spanBasis = horizontal ? new Basis(Vector3.Up, Mathf.Pi / 2) : Basis.Identity;
            spans.Add(new Transform3D(spanBasis, pos));
        }
        foreach (var (mm, list) in new[] { (_utilityPoles.Multimesh, poles), (_wires.Multimesh, spans) })
        {
            mm.InstanceCount = list.Count;
            for (var k = 0; k < list.Count; k++) mm.SetInstanceTransform(k, list[k]);
        }
    }

    private bool[] _water = [];

    /// <summary>No poles on bridges (they would stand in the river) or along the highway.</summary>
    private bool HasUtilityPole(RoadNetwork r, int i, out bool horizontal)
    {
        horizontal = false;
        if (i < 0 || r.Lanes[i] == 0 || r.IsIntersection(i) || r.Highway[i] || _water[i] || r.Level(RoadNetwork.LinkId(i, (int)Dir4.E)) < 0 || r.IsBend(i, out _, out _)) return false;
        var p = Grid.FromIndex(i);
        if ((p.X + p.Y) % 2 != 1) return false;
        horizontal = r.IsRoad(Grid.Neighbor(i, 0)) || r.IsRoad(Grid.Neighbor(i, 2));
        return true;
    }
}
