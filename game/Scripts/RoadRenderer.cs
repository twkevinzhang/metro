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
    /// <summary>Half as wide as a crosswalk is, along the road.</summary>
    private const float CrossingHalf = 1.3f;
    private const float ShoulderWidth = 1.6f, SidewalkWidth = 2.4f;
    public const float BridgeLift = TerrainRenderer.WaterY + 0.05f;
    /// <summary>Raises the cell being built: bridge decks sit just above the water.</summary>
    private float _lift;
    /// <summary>Height of the road being built at a place (x, z), where it climbs: the highway over a street, or a ramp.</summary>
    private Func<float, float, float>? _slope;
    /// <summary>It climbs along x, not along z.</summary>
    private bool _alongX;
    /// <summary>What carries an elevated road.</summary>
    private const float DeckThick = 0.9f;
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
    /// <summary>Comparing the whole map takes 13 ms on a phone, so each frame takes one part in this many.</summary>
    private const int Turns = 8;
    private int _turn;
    private (bool Overlay, bool Signals) _look;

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

    /// <summary>
    /// Rebuild only chunks whose road data (or congestion, in overlay mode) changed. Roads being built and another look show at once;
    /// what else shows on a road, such as congestion or the land beside it, up to 7 frames later. Call under the sim lock.
    /// </summary>
    public void Sync(SimWorld w)
    {
        // the congestion colours are the point of the overlay: a pale domain map must not wash them out
        ((ShaderMaterial)_mat).SetShaderParameter("clay_keep", Overlay ? 1f : 0f);
        var look = (Overlay, Settings.Signals);
        var all = _lightsVersion != w.Crossings.Version || look != _look;
        _look = look;
        _turn = (_turn + 1) % Turns;
        for (var cy = 0; cy < Chunks; cy++)
        for (var cx = 0; cx < Chunks; cx++)
        {
            var id = cy * Chunks + cx;
            if (!all && id % Turns != _turn) continue;
            _gates -= _gatesOf[id];
            var others = _gates;
            var sig = Signature(w, cx, cy);
            _gatesOf[id] = _gates - others;
            if (sig == _signature[id]) continue;
            _signature[id] = sig;
            BuildChunk(w, cx, cy, (ArrayMesh)_chunks[id].Mesh);
        }
        if (_lightsVersion != w.Crossings.Version || _lightsGates != _gates)
        {
            _lightsGates = _gates;
            _lightsVersion = w.Crossings.Version;
            BuildBeyond(w);
            BuildDecks(w);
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
    private void BuildDecks(SimWorld w)
    {
        var r = w.Roads;
        _kit.Clear();
        const float thick = 1.1f, step = 4;
        foreach (var it in r.Interchanges)
        {
            if (it.Aloft != Aloft.None) continue;
            var c = it.Centre;
            var cell = Grid.Index(c);
            float cx = (c.X + 0.5f) * Grid.CellMeters, cz = (c.Y + 0.5f) * Grid.CellMeters;
            var half = r.Lanes[cell] * 3.5f / 2 + ShoulderWidth + (r.HasSlipLane(RoadNetwork.LinkId(cell, (int)it.Above)) ? 3.5f : 0);
            // a roundabout is bridged from one side of its ring to the other
            var open = it.Hollow > 0 ? it.Hollow * Grid.CellMeters + Interchange.RampLanes * 3.5f / 2 + 3.4f
                : StreetUnder(r, cell) * 3.5f / 2 + 3.4f + (r.HasSlipLane(RoadNetwork.LinkId(Grid.Index(it.OnBelow(-1)), (int)it.Below)) ? 3.5f : 0);
            // drawn as if the road above ran north–south, and turned a quarter if it runs east–west
            Vector3 V(float x, float y, float z) => it.Across ? new(-z, y, x) : new(x, y, z);
            Vector3 P(float x, float y, float z) => new Vector3(cx, 0, cz) + V(x, y, z);
            foreach (var end in new[] { -1, 1 })
            {
                _kit.Quad(P(-half, 0, end * open), P(half, 0, end * open), P(half, Interchange.DeckHeight, end * open), P(-half, Interchange.DeckHeight, end * open), V(0, 0, -end), Concrete);
                for (var z = 0f; z < it.Raised * Grid.CellMeters;)
                {
                    var next = z < open ? open : z + step;
                    float h0 = Interchange.Height(z, it.Raised, it.Level), h1 = Interchange.Height(next, it.Raised, it.Level), z0 = end * z, z1 = end * next;
                    // over the street only the bridge itself, beyond it a wall down to the ground
                    float b0 = z < open ? h0 - thick : 0, b1 = z < open ? h1 - thick : 0;
                    foreach (var side in new[] { -1, 1 })
                        _kit.Quad(P(side * half, b0, z0), P(side * half, b1, z1), P(side * half, h1, z1), P(side * half, h0, z0), V(side, 0, 0), Concrete);
                    _kit.Quad(P(-half, h0 - 0.05f, z0), P(half, h0 - 0.05f, z0), P(half, h1 - 0.05f, z1), P(-half, h1 - 0.05f, z1), Vector3.Up, Concrete);
                    if (z < open) _kit.Quad(P(-half, b0, z0), P(half, b0, z0), P(half, b1, z1), P(-half, b1, z1), Vector3.Down, Concrete);
                    z = next;
                }
            }
        }
        for (var cell = 0; cell < Grid.CellCount; cell++)
        {
            if (r.IsBeside(cell)) BuildBesideBodies(w, cell);
            else if (!r.IsCovered(cell)) continue;
            else if (r.RampAt(Grid.FromIndex(cell)) is { } ramp) BuildRampWalls(r, cell, ramp);
            else if (r.SlopeAt(RoadNetwork.Deck(cell)) is { } slope) BuildSlope(w, cell, slope);
            else BuildDeck(w, cell);
        }
        _kit.ToMesh(_mat, (ArrayMesh)_decks.Mesh);
    }

    /// <summary>The slab under a cell of elevated road, and the pillar that holds it up between the lanes below.</summary>
    private void BuildDeck(SimWorld w, int cell)
    {
        var r = w.Roads;
        var node = RoadNetwork.Deck(cell);
        var c = Grid.FromIndex(cell);
        float cx = (c.X + 0.5f) * Grid.CellMeters, cz = (c.Y + 0.5f) * Grid.CellMeters;
        var half = r.Lanes[node] * 3.5f / 2 + ShoulderWidth;
        const float top = Interchange.DeckHeight - 0.05f, low = top - DeckThick;
        if (r.IsBend(node, out var dA, out var dB))
        {
            Ring(cx, cz, dA, dB, half, (_, _) => low, (_, _) => top, true);
            return;
        }
        var ways = 0;
        for (var d = 0; d < 4; d++)
        {
            if (!r.IsRoad(r.Neighbor(node, d))) continue;
            ways |= 1 << d;
            // at a junction every road that meets there has its own width
            var wide = r.LinkLanes(node, r.Neighbor(node, d)) * 3.5f / 2 + ShoulderWidth;
            if (!r.IsIntersection(node)) wide = half;
            // the lane more beside a ramp lies on it as well
            Slab(d, 0, H, wide + (r.HasSlipLane(RoadNetwork.LinkId(r.Neighbor(node, d), d ^ 2)) ? 3.5f : 0), wide + (r.HasSlipLane(RoadNetwork.LinkId(node, d)) ? 3.5f : 0));
        }
        _kit.Box(new(cx - half, low, cz - half), new(cx + half, top, cz + half), Concrete, bottom: true);

        // no pillar where traffic below turns, nor out of the middle of its lanes
        var below = r.Lanes[cell] > 0;
        if (below && (r.NeighborCount(cell) > 2 || r.IsBend(cell, out _, out _))) return;
        var ground = w.Water[cell] ? TerrainRenderer.WaterY - 3 : 0;
        _kit.Box(new(cx - 0.45f, ground, cz - 0.45f), new(cx + 0.45f, low, cz + 0.45f), Concrete);
        // the beam across the top lies across the road it carries
        var across = half - 0.8f;
        var alongX = (ways & 5) != 0 && (ways & 10) == 0 || (ways & 5) == 5;
        var beam = alongX ? new Vector3(0.6f, 0, across) : new Vector3(across, 0, 0.6f);
        _kit.Box(new Vector3(cx, low - 0.7f, cz) - beam, new Vector3(cx, low, cz) + beam, Concrete, bottom: true);

        void Slab(int d, float a0, float a1, float left, float right)
        {
            var off = Dirs.Offsets[d];
            Vector3 p = new(cx + off.X * a0 - off.Y * right, low, cz + off.Y * a0 + off.X * right), q = new(cx + off.X * a1 + off.Y * left, top, cz + off.Y * a1 - off.X * left);
            _kit.Box(p.Min(q), p.Max(q), Concrete, bottom: true);
        }
    }

    /// <summary>What carries a ramp between a street and an elevated road: earth as far as nobody could drive below it, then a slab on a pillar.</summary>
    private void BuildSlope(SimWorld w, int cell, Slope slope)
    {
        var r = w.Roads;
        var c = Grid.FromIndex(cell);
        float cx = (c.X + 0.5f) * Grid.CellMeters, cz = (c.Y + 0.5f) * Grid.CellMeters;
        const float half = Interchange.RampLanes * 3.5f / 2 + ShoulderWidth;
        float Top(float x, float z) => slope.Height(x, z) - 0.05f;
        float Low(float x, float z) => slope.Height(x, z) is var h && h < Headroom ? 0 : h - 0.05f - DeckThick;
        if (r.IsBend(RoadNetwork.Deck(cell), out var dA, out var dB)) Ring(cx, cz, dA, dB, half, Low, Top, true);
        else
        {
            var alongX = slope.In.IsHorizontal();
            Vector3 P(float along, float side, Func<float, float, float> y)
            {
                var (x, z) = alongX ? (along, cz + side) : (cx + side, along);
                return new(x, y(x, z), z);
            }
            var mid = alongX ? cx : cz;
            foreach (var (a, b) in Pieces(mid - H, mid + H))
            {
                foreach (var side in new[] { -half, half })
                    _kit.Quad(P(a, side, Low), P(b, side, Low), P(b, side, Top), P(a, side, Top), alongX ? new(0, 0, Math.Sign(side)) : new(Math.Sign(side), 0, 0), Concrete);
                _kit.Quad(P(a, -half, Low), P(a, half, Low), P(b, half, Low), P(b, -half, Low), Vector3.Down, Concrete);
            }
        }
        // round a corner the road does not run through the middle of the cell, but near enough
        if (Low(cx, cz) is not (> 0 and var under)) return;
        _kit.Box(new(cx - 0.45f, 0, cz - 0.45f), new(cx + 0.45f, under, cz + 0.45f), Concrete);
    }

    /// <summary>Walls from the ground up to the edges of a ramp, and across it where the elevated road begins.</summary>
    private void BuildRampWalls(RoadNetwork r, int cell, Ramp ramp)
    {
        var node = RoadNetwork.Deck(cell);
        var c = Grid.FromIndex(cell);
        float cx = (c.X + 0.5f) * Grid.CellMeters, cz = (c.Y + 0.5f) * Grid.CellMeters;
        var half = r.Lanes[node] * 3.5f / 2 + ShoulderWidth;
        for (var d = 0; d < 4; d++)
        {
            var beside = r.Neighbor(node, d);
            if (beside < 0 || !RoadNetwork.IsDeck(beside) || r.IsRamp(beside)) continue;
            var off = Dirs.Offsets[d];
            float x = cx + off.X * H, z = cz + off.Y * H, top = Interchange.DeckHeight - 0.05f;
            Vector3 s = new(-off.Y * half, 0, off.X * half), up = new(0, top, 0), at = new(x, 0, z);
            _kit.Quad(at - s, at + s, at + s + up, at - s + up, new Vector3(off.X, 0, off.Y), Concrete);
        }
        if (r.IsBend(node, out var dA, out var dB))
        {
            Ring(cx, cz, dA, dB, half, (_, _) => 0, ramp.Height, false);
            return;
        }
        var alongX = ramp.Way.IsHorizontal();
        Vector3 P(float along, float side, bool up)
        {
            var (x, z) = alongX ? (along, cz + side) : (cx + side, along);
            return new(x, up ? ramp.Height(x, z) : 0, z);
        }
        var mid = alongX ? cx : cz;
        foreach (var (a, b) in Pieces(mid - H, mid + H))
            foreach (var side in new[] { -half, half })
                _kit.Quad(P(a, side, false), P(b, side, false), P(b, side, true), P(a, side, true), alongX ? new(0, 0, Math.Sign(side)) : new(Math.Sign(side), 0, 0), Concrete);
    }

    /// <summary>The two edges of a corner cell from one height to another, and its underside if it can be seen from below.</summary>
    private void Ring(float cx, float cz, int dA, int dB, float half, Func<float, float, float> low, Func<float, float, float> high, bool under)
    {
        Int2 a = Dirs.Offsets[dA], b = Dirs.Offsets[dB];
        float kx = cx + (a.X + b.X) * H, kz = cz + (a.Y + b.Y) * H;
        const int segs = 10;
        Vector3 P(int k, float rad, Func<float, float, float> y)
        {
            var (sin, cos) = MathF.SinCos(k * MathF.PI / 2 / segs);
            float x = kx + (-b.X * cos - a.X * sin) * rad, z = kz + (-b.Y * cos - a.Y * sin) * rad;
            return new(x, y(x, z), z);
        }
        float inner = Math.Max(0, H - half), outer = H + half;
        for (var k = 0; k < segs; k++)
        {
            foreach (var (rad, out_) in new[] { (inner, -1), (outer, 1) })
            {
                if (rad == 0) continue;
                Vector3 p = P(k, rad, low), q = P(k + 1, rad, low);
                _kit.Quad(p, q, P(k + 1, rad, high), P(k, rad, high), out_ * new Vector3(p.X - kx, 0, p.Z - kz).Normalized(), Concrete);
            }
            if (!under) continue;
            _kit.Quad(P(k, inner, low), P(k, outer, low), P(k + 1, outer, low), P(k + 1, inner, low), Vector3.Down, Concrete);
            _kit.Quad(P(k, inner, high), P(k, outer, high), P(k + 1, outer, high), P(k + 1, inner, high), Vector3.Up, Concrete);
        }
    }

    /// <summary>Lanes of the street that passes under the highway.</summary>
    private static byte StreetUnder(RoadNetwork r, int cell) => (r.Climbs(cell) & 1) == 0
        ? Math.Max(r.Lanes[Grid.Neighbor(cell, (int)Dir4.S)], r.Lanes[Grid.Neighbor(cell, (int)Dir4.N)])
        : Math.Max(r.Lanes[Grid.Neighbor(cell, (int)Dir4.E)], r.Lanes[Grid.Neighbor(cell, (int)Dir4.W)]);

    /// <summary>Tells whether any driveway has come or gone: lamp posts and wooden poles stand clear of them.</summary>
    private ulong _gates, _lightsGates;
    /// <summary>What each chunk adds to <see cref="_gates"/>.</summary>
    private readonly ulong[] _gatesOf = new ulong[Chunks * Chunks];

    private ulong Signature(SimWorld w, int cx, int cy)
    {
        ulong h = 1469598103934665603UL ^ (Overlay ? 7UL : 0UL) ^ (Settings.Signals ? 8UL : 0UL);
        var r = w.Roads;
        var crossings = w.Crossings;
        // how a road is marked depends on the junction beside it, and that on the roads it joins
        for (var y = cy * Chunk - 2; y <= cy * Chunk + Chunk + 1; y++)
        for (var x = cx * Chunk - 2; x <= cx * Chunk + Chunk + 1; x++)
        {
            if (x < 0 || y < 0 || x >= Grid.Size || y >= Grid.Size) continue;
            var i = Grid.Index(x, y);
            ulong v = r.Lanes[i] | (ulong)(byte)r.OneWay[i] << 8 | (r.BusLane[i] ? 1UL << 16 : 0) | (r.Highway[i] ? 1UL << 17 : 0) | (w.Water[i] ? 1UL << 18 : 0)
                | ((x == 0 || y == 0 || x == Grid.Size - 1 || y == Grid.Size - 1) && w.IsGate(i) ? 1UL << 19 : 0)
                | (r.IsMerge(i) ? 1UL << 20 : 0) | (r.IsOverpass(i) ? 1UL << 21 : 0) | (ulong)(r.Climbs(i) + 1) << 22 | (r.IsUnder(i) ? 1UL << 25 : 0);
            for (var d = 0; d < 4; d++)
                if (r.HasSlipLane(RoadNetwork.LinkId(i, d))) v |= 1UL << (26 + d);
            v |= (r.IsSmallRoundabout(i) ? 1UL << 31 : 0) | (r.IsRing(i) ? 1UL << 32 : 0) | (r.IsIsland(i) ? 1UL << 33 : 0);
            if (crossings.Midway(i)) v |= 1UL << 30;
            if (Overlay && r.Lanes[i] > 0)
                for (var d = 0; d < 4; d++)
                    v = v * 31 + (ulong)(w.Traffic.Congestion(RoadNetwork.LinkId(i, d)) * 6);
            // the pavements are laid after the land beside the road
            var gates = Entrances.CodeOf(w, i);
            _gates += gates * (ulong)(i + 1) * 0x9E3779B97F4A7C15UL;
            v ^= WalkCode(w, i) << 40 ^ gates << 44 ^ (r.Walkway[i] ? 1UL << 56 : 0) ^ (crossings.Bridge(i) ? 1UL << 57 : 0);
            h = (h ^ v) * 1099511628211UL;
            // a ramp in it, how the road is shared out along the whole of that, and how full it is
            if (r.IsBeside(i))
                foreach (var side in r.RampsBeside(new(x, y)))
                {
                    v = (ulong)(1 + (int)side.Way + (side.Down ? 4 : 0) + (r.InTheMiddle(side) ? 8 : 0)) | (ulong)Grid.Index(side.Start) << 8;
                    foreach (var c in side.Cells) v = v * 31 + r.Lanes[Grid.Index(c)] + r.Lanes[RoadNetwork.Deck(Grid.Index(c))] * 8UL;
                    if (Overlay)
                        for (var k = 0; k < Ramp.Length - 1; k++) v = v * 31 + (ulong)(w.Traffic.Congestion(r.RampLink(side, k)) * 6);
                    h = (h ^ v) * 1099511628211UL;
                }
            if (!r.IsCovered(i)) continue;
            var deck = RoadNetwork.Deck(i);
            v = r.Lanes[deck] | (ulong)(byte)r.OneWay[deck] << 8 | (r.IsMerge(deck) ? 1UL << 16 : 0) | 1UL << 17;
            if (r.RampAt(new(x, y)) is { } ramp) v |= (ulong)(1 + (int)ramp.Way + (ramp.Down ? 4 : 0)) << 18 | (ulong)Grid.Index(ramp.Start) << 24;
            if (r.SlopeAt(deck) is { } slope) v |= (ulong)(uint)(1 + (int)slope.In + 4 * (int)slope.Out + (slope.Up ? 16 : 0)) << 40 | (ulong)(uint)slope.K << 48 | (ulong)(uint)slope.Links << 54;
            for (var d = 0; d < 4; d++)
                if (r.HasSlipLane(RoadNetwork.LinkId(deck, d))) v |= 1UL << (60 + d);
            if (Overlay)
                for (var d = 0; d < 4; d++)
                    v = v * 31 + (ulong)(w.Traffic.Congestion(RoadNetwork.LinkId(deck, d)) * 6);
            h = (h ^ v) * 1099511628211UL;
        }
        return h;
    }

    /// <summary>A stretch on the congestion map, from 0, clear, to 1, at a standstill.</summary>
    internal static Color Heat(float c)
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
        var crossings = w.Crossings;
        for (var y = cy * Chunk; y < cy * Chunk + Chunk; y++)
        for (var x = cx * Chunk; x < cx * Chunk + Chunk; x++)
        {
            var i = Grid.Index(x, y);
            if (r.IsBeside(i))
            {
                BuildBeside(w, i);
                continue;
            }
            if (r.Walkway[i]) BuildWalkway(w, x, y, i);
            else BuildWalk(w, x, y, i);
            if (crossings.Bridge(i)) BuildFootbridge(w, i);
            if (r.IsSmallRoundabout(i)) BuildSmallRoundabout(w, i);
            else if (r.IsRing(i)) BuildRing(w, i);
            else if (r.IsIsland(i)) BuildIsland(i);
            else if (r.Lanes[i] > 0 && !r.Walkway[i]) BuildCell(w, x, y, i);
            if (r.IsCovered(i)) BuildCell(w, x, y, RoadNetwork.Deck(i));
        }
        _kit.ToMesh(_mat, mesh);
        ShowProps(cx, cy);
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
            conn[d] = r.RunsOnTo(i, r.Neighbor(i, d));
            if (conn[d]) n++;
        }
        // a gate's road carries on off the map
        var raised = RoadNetwork.IsDeck(i);
        var way = !raised && w.IsGate(i) ? (int)SimWorld.GateSide(i) : -1;
        if (way >= 0)
        {
            conn[way] = true;
            n++;
        }
        var bridge = !raised && w.Water[i];
        _lift = LiftAt(w, i);
        if (raised && r.RampAt(new(x, y)) is { } ramp) (_slope, _alongX) = (ramp.Height, ramp.Way.IsHorizontal());
        if (raised && r.SlopeAt(i) is { } climb) (_slope, _alongX) = (climb.Height, climb.In.IsHorizontal());
        if (way < 0 && r.IsBend(i, out var bendA, out var bendB))
        {
            BuildBend(w, i, cx, cz, bendA, bendB, r.Lanes[i] * 3.5f / 2, bridge);
            _slope = null;
            return;
        }
        var climbs = r.Climbs(i);
        if (r.IsOverpass(i))
        {
            // the street under it first, then the road above along its own way only
            var across = (climbs & 1) == 0;
            var beside = Grid.Neighbor(i, across ? (int)Dir4.S : (int)Dir4.E);
            Pave(w, i, cx, cz, [!across, across, !across, across], -1, StreetUnder(r, i), r.OneWay[beside], false);
            conn = [across, !across, across, !across];
        }
        if (climbs >= 0)
        {
            var link = RoadNetwork.LinkId(i, climbs);
            (_slope, _alongX) = ((x, z) => r.Height(link, x, z), (climbs & 1) == 0);
        }
        if (!r.IsMerge(i) && !r.IsOverpass(i) && (conn[0] && conn[2] && (conn[1] || conn[3]) || conn[1] && conn[3] && (conn[0] || conn[2]))) PaveJunction(w, i, cx, cz, conn, way);
        else Pave(w, i, cx, cz, conn, way, r.Lanes[i], r.OneWay[i], r.Highway[i] || raised);
        _slope = null;
    }

    private static float LiftAt(SimWorld w, int node) => RoadNetwork.IsDeck(node) ? Interchange.DeckHeight : w.Water[node] ? BridgeLift : 0;

    /// <summary>A straight piece of road, or one that ramps meet, with arms to the sides it is connected on.</summary>
    private void Pave(SimWorld w, int i, float cx, float cz, bool[] conn, int way, byte lanes, sbyte oneWay, bool highway)
    {
        var r = w.Roads;
        var hw = lanes * 3.5f / 2;
        var raised = RoadNetwork.IsDeck(i);
        var bridge = !raised && w.Water[i];
        // where ramps meet the highway or a street without lights it runs straight through, open at the side
        var merge = r.IsMerge(i);
        const float rampHalf = Interchange.RampLanes * 3.5f / 2;
        var plain = highway ? HighwayAsphalt : Asphalt;
        bool Ramp(int d) => merge && r.Neighbor(i, d) is >= 0 and var nb && r.Highway[nb] && r.OneWay[nb] >= 0;
        // the lane more before and after a ramp: on the right of those who leave the cell this way, on the left that of those who come
        float More(int d, int side) => (side > 0 ? r.HasSlipLane(RoadNetwork.LinkId(i, d)) : r.Neighbor(i, d) is >= 0 and var from && r.HasSlipLane(RoadNetwork.LinkId(from, d ^ 2))) ? 3.5f : 0;
        void Widen(int d, float y)
        {
            foreach (var side in new[] { 1, -1 })
                if (More(d, side) > 0) Arm(cx, cz, d, 0, H, side * (hw + 0.08f), side * (hw + 3.5f), y, plain);
        }

        // asphalt; on the congestion map each arm has its own colour and the middle of the cell the worst of them
        var worst = 0f;
        for (var d = 0; d < 4; d++)
        {
            if (!conn[d]) continue;
            var col = plain;
            if (Overlay && d != way)
            {
                var jam = Math.Max(w.Traffic.Congestion(RoadNetwork.LinkId(i, d)), w.Traffic.Congestion(RoadNetwork.LinkId(r.Neighbor(i, d), (d + 2) & 3)));
                worst = Math.Max(worst, jam);
                col = Heat(jam);
            }
            var half = Ramp(d) ? rampHalf : hw;
            Arm(cx, cz, d, hw, H, -half, half, 0.02f, col);
        }
        Strip(cx - hw, cz - hw, cx + hw, cz + hw, 0.02f, Overlay ? Heat(worst) : plain);

        // sidewalks; the highway has hard shoulders, guard rails and a central barrier instead
        const float sw = SidewalkWidth;
        if (highway)
        {
            for (var d = 0; d < 4; d++)
            {
                var side1 = conn[(d + 1) & 3];
                var side3 = conn[(d + 3) & 3];
                if (raised && Ramp(d)) Mouth(d, hw);
                // an elevated road has an edge wherever it does not go on
                if (raised && !conn[d] && !(side1 && side3))
                {
                    Arm(cx, cz, d, hw, hw + ShoulderWidth, -hw - ShoulderWidth, hw + ShoulderWidth, 0.03f, Shoulder);
                    if (!Overlay) ArmBox(cx, cz, d, hw + ShoulderWidth - 0.25f, hw + ShoulderWidth, -hw - ShoulderWidth, hw + ShoulderWidth, 0, 0.75f, Barrier);
                }
                if (!conn[d] || Ramp(d)) continue;
                // lateral + is the side of direction d+1
                var a0 = merge ? rampHalf : 0;
                float right = hw + More(d, 1), left = hw + More(d, -1);
                Widen(d, 0.02f);
                Arm(cx, cz, d, side1 ? a0 : 0, H, right, right + ShoulderWidth, 0.03f, Shoulder);
                Arm(cx, cz, d, side3 ? a0 : 0, H, -left - ShoulderWidth, -left, 0.03f, Shoulder);
                if (Overlay) continue;
                ArmBox(cx, cz, d, side1 ? a0 : 0, H, right + ShoulderWidth - 0.25f, right + ShoulderWidth, 0, 0.75f, Barrier);
                ArmBox(cx, cz, d, side3 ? a0 : 0, H, -left - ShoulderWidth, -left - ShoulderWidth + 0.25f, 0, 0.75f, Barrier);
                Arm(cx, cz, d, side1 ? a0 : 0, H, right - 0.3f, right - 0.12f, 0.04f, White);
                Arm(cx, cz, d, side3 ? a0 : 0, H, -left + 0.12f, -left + 0.3f, 0.04f, White);
                if (right > hw) Dashed(cx, cz, d, 0, H, hw);
                if (left > hw) Dashed(cx, cz, d, 0, H, -hw);
                if (oneWay < 0 && !raised) ArmBox(cx, cz, d, 0, LanesEnd(d), -0.3f, 0.3f, 0, 0.9f, Barrier);
            }
        }
        else
        {
            for (var d = 0; d < 4; d++)
            {
                if (Ramp(d))
                {
                    if (hw > rampHalf + ShoulderWidth)
                        foreach (var side in new[] { -1, 1 }) Arm(cx, cz, d, hw, hw + sw, side * (rampHalf + ShoulderWidth), side * hw, 0.06f, Sidewalk);
                    Mouth(d, hw + sw);
                }
                else if (conn[d])
                {
                    Arm(cx, cz, d, hw, H, hw, hw + sw, 0.06f, Sidewalk);
                    Arm(cx, cz, d, hw, H, -hw - sw, -hw, 0.06f, Sidewalk);
                    // the lane more takes the place of the pavement, which moves out
                    Widen(d, 0.07f);
                    foreach (var side in new[] { 1, -1 })
                        if (More(d, side) > 0)
                        {
                            Arm(cx, cz, d, 0, H, side * (hw + 3.5f), side * (hw + 3.5f + sw), 0.06f, Sidewalk);
                            if (!Overlay) Dashed(cx, cz, d, 0, H, side * hw);
                        }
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

        // the sides of a ramp up to the road it meets
        void Mouth(int d, float rail)
        {
            foreach (var side in new[] { -1, 1 })
            {
                Arm(cx, cz, d, hw, H, side * rampHalf, side * (rampHalf + ShoulderWidth), 0.03f, Shoulder);
                if (Overlay) continue;
                ArmBox(cx, cz, d, rail, H, side * (rampHalf + ShoulderWidth - 0.25f), side * (rampHalf + ShoulderWidth), 0, 0.75f, Barrier);
                Arm(cx, cz, d, hw, H, side * (rampHalf - 0.3f), side * (rampHalf - 0.12f), 0.04f, White);
            }
        }

        if (Overlay) return;

        // markings
        var crossing = !raised && w.Crossings.Midway(i);
        for (var d = 0; d < 4; d++)
        {
            if (!conn[d] || Ramp(d)) continue;
            LaneMarks(r, i, cx, cz, d, d == way, crossing ? CrossingHalf + 0.5f : 0, LanesEnd(d), lanes, oneWay, !highway || raised);
            if (!crossing || d > 1) continue;
            for (var s = -hw + 0.4f; s < hw - 0.3f; s += 1.1f) Arm(cx, cz, d, -CrossingHalf, CrossingHalf, s, s + 0.55f, 0.04f, White);
        }

        if (oneWay >= 0 && !crossing) Arrow(cx, cz, oneWay);
        for (var d = 0; d < 4; d++)
            if (conn[d] && d != way && w.Crossings.LeadsToRoundabout(i, d)) Zebra(cx, cz, d, hw);

        // before a wide junction the crosswalk and the stop line reach into this cell
        float LanesEnd(int d) => d != way && w.Crossings.LeadsToRoundabout(i, d) ? ZebraFrom - 0.35f : d != way && r.Neighbor(i, d) is >= 0 and var next && r.PaintedStopLine(next, (d + 2) & 3) is { } line
            ? Math.Min(H, Grid.CellMeters - line - RoadNetwork.LanesBeyondLine) : H;
    }

    /// <summary>What divides the lanes on one side of a cell, from one distance to another, and the paint of the bus lanes.</summary>
    private void LaneMarks(RoadNetwork r, int i, float cx, float cz, int d, bool gate, float start, float end, int lanes, int oneWay, bool middle)
    {
        if (start >= end) return;
        // bus lanes: the kerb lane of each direction that has one, painted red
        var hw = lanes * 3.5f / 2;
        if (r.BusLaneActive(RoadNetwork.LinkId(i, d))) Arm(cx, cz, d, start, end, hw - 3.3f, hw - 0.25f, 0.03f, BusLanePaint);
        if (!gate && r.BusLaneActive(RoadNetwork.LinkId(r.Neighbor(i, d), (d + 2) & 3))) Arm(cx, cz, d, start, end, -hw + 0.25f, -hw + 3.3f, 0.03f, BusLanePaint);
        if (oneWay < 0)
        {
            if (middle) Arm(cx, cz, d, start, end, -0.12f, 0.12f, 0.04f, Yellow);
            for (var k = 1; k < lanes / 2; k++)
            {
                Dashed(cx, cz, d, start, end, k * 3.5f);
                Dashed(cx, cz, d, start, end, -k * 3.5f);
            }
        }
        else
        {
            for (var k = 1; k < lanes; k++) Dashed(cx, cz, d, start, end, -hw + k * 3.5f);
        }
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
        foreach (var (a, b) in _alongX ? Pieces(x0, x1) : Pieces(z0, z1))
            if (_alongX) _kit.Quad(On(a, y, z0), On(a, y, z1), On(b, y, z1), On(b, y, z0), Vector3.Up, c);
            else _kit.Quad(On(x0, y, a), On(x1, y, a), On(x1, y, b), On(x0, y, b), Vector3.Up, c);
    }

    /// <summary>A place at a height above the road being built.</summary>
    private Vector3 On(float x, float y, float z) => new(x, y + (_slope?.Invoke(x, z) ?? _lift), z);

    /// <summary>A stretch along x or z in pieces short enough to follow the slope, cut at the same places whatever lies on it.</summary>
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
            var (s0, s1) = _alongX ? (Math.Min(p0.Y, p1.Y), Math.Max(p0.Y, p1.Y)) : (Math.Min(p0.X, p1.X), Math.Max(p0.X, p1.X));
            Vector3 Q(float side, float y, float along) => _alongX ? On(along, y, side) : On(side, y, along);
            foreach (var (a, b) in _alongX ? Pieces(p0.X, p1.X) : Pieces(p0.Y, p1.Y))
            {
                _kit.Quad(Q(s0, y1, a), Q(s1, y1, a), Q(s1, y1, b), Q(s0, y1, b), Vector3.Up, c);
                foreach (var (at, out_) in new[] { (s0, -1f), (s1, 1f) })
                    _kit.Quad(Q(at, y0, a), Q(at, y0, b), Q(at, y1, b), Q(at, y1, a), _alongX ? new(0, 0, out_) : new(out_, 0, 0), c);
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
            return On(kx + (-b.X * cos - a.X * sin) * rad, y, kz + (-b.Y * cos - a.Y * sin) * rad);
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

        var ramp = r.Highway[i] || RoadNetwork.IsDeck(i);
        var col = ramp ? HighwayAsphalt : Asphalt;
        if (Overlay)
        {
            var worst = 0f;
            foreach (var d in new[] { dA, dB })
            {
                worst = Math.Max(worst, w.Traffic.Congestion(RoadNetwork.LinkId(i, d)));
                worst = Math.Max(worst, w.Traffic.Congestion(RoadNetwork.LinkId(r.Neighbor(i, d), (d + 2) & 3)));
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

    private void Dashed(float cx, float cz, int d, float start, float end, float lateral)
    {
        const float dash = 3f, period = 6f;
        var off = Dirs.Offsets[d];
        var world0 = off.X != 0 ? cx : cz;
        var sign = off.X + off.Y;
        for (var a = start; a < end; a += 0.5f)
        {
            var wpos = world0 + sign * a;
            var phase = ((wpos % period) + period) % period;
            if (phase >= dash) continue;
            var len = Math.Min(Math.Min(dash - phase, end - a), 3f);
            Arm(cx, cz, d, a, a + len, lateral - 0.08f, lateral + 0.08f, 0.04f, White);
            a += len - 0.5f;
        }
    }

    private void Arrow(float cx, float cz, int d)
    {
        var off = Dirs.Offsets[d];
        var f = new Vector3(off.X, 0, off.Y);
        var l = new Vector3(-off.Y, 0, off.X);
        Vector3 P(float along, float side) => On(cx + f.X * along + l.X * side, 0.05f, cz + f.Z * along + l.Z * side);
        _kit.Tri(P(4.5f, 0), P(1, 2.2f), P(1, -2.2f), Vector3.Up, White);
        _kit.Quad(P(1, 0.7f), P(1, -0.7f), P(-4, -0.7f), P(-4, 0.7f), Vector3.Up, White);
    }

    private void BuildLights(SimWorld w)
    {
        var r = w.Roads;
        _water = w.Water;
        var poles = new System.Collections.Generic.List<Transform3D>();
        var pools = new System.Collections.Generic.List<Transform3D>();
        for (var i = 0; i < RoadNetwork.NodeCount; i++)
        {
            if (r.Lanes[i] == 0 || r.IsIntersection(i) || r.IsBeside(RoadNetwork.CellOf(i)) || r.IsBend(i, out _, out _)) continue;
            var p = Grid.FromIndex(i);
            if ((p.X + p.Y) % 2 != 0) continue;
            var horizontal = r.IsOverpass(i) ? (r.Climbs(i) & 1) == 0 : r.RunsOnTo(i, r.Neighbor(i, 0)) || r.RunsOnTo(i, r.Neighbor(i, 2));
            // where walkways cross nothing may stand on the way of those who walk there
            if (r.Walkway[i] && horizontal && (r.RunsOnTo(i, r.Neighbor(i, 1)) || r.RunsOnTo(i, r.Neighbor(i, 3)))) continue;
            var hw = r.Lanes[i] * 3.5f / 2 + (r.IsWidened(i) ? 3.5f : 0);
            var side = (p.X / 2 + p.Y / 2) % 2 == 0 ? 1 : -1;
            float cx = (p.X + 0.5f) * Grid.CellMeters, cz = (p.Y + 0.5f) * Grid.CellMeters;
            var link = RoadNetwork.LinkId(i, (int)Dir4.S);
            float At(float along) => horizontal ? r.Height(link, cx + along, cz) : r.Height(link, cx, cz + along);
            // pole arm points along local +Z; rotate so it reaches over the road
            var off = side * (hw + 1.2f);
            // out of the way of those who cross
            var along = RoadNetwork.IsDeck(i) ? 0f : Entrances.Beside(w, i, horizontal ? side > 0 ? 1 : 3 : side > 0 ? 0 : 2, horizontal ? 0 : 1, w.Crossings.Midway(i) || w.Crossings.Bridge(i) ? 3 : r.MeetsWalkway(i) ? 8 : 0, 0.8f);
            var pos = new Vector3(cx, At(along), cz) + (horizontal ? new Vector3(along, 0, off) : new Vector3(off, 0, along));
            var yaw = horizontal ? side > 0 ? Mathf.Pi : 0 : side > 0 ? -Mathf.Pi / 2 : Mathf.Pi / 2;
            var stands = new Basis(Vector3.Up, yaw);
            // below an elevated road there is only room for a short one
            var pole = !RoadNetwork.IsDeck(i) && r.IsCovered(i) ? stands.ScaledLocal(new(1, 0.6f, 1)) : stands;
            poles.Add(new Transform3D(pole, pos));
            // the light lies on the road, which may slope
            var climb = MathF.Atan2(At(4) - At(-4), 8);
            pools.Add(new Transform3D(new Basis(horizontal ? Vector3.Back : Vector3.Left, climb) * stands, pos));
        }
        foreach (var (mm, list) in new[] { (_poles.Multimesh, poles), (_lamps.Multimesh, poles), (_pools.Multimesh, pools) })
        {
            mm.InstanceCount = list.Count;
            for (var k = 0; k < list.Count; k++) mm.SetInstanceTransform(k, list[k]);
        }
        BuildUtilityPoles(w);
    }

    /// <summary>Poles on odd cells (lamps use even ones), always on the north / west side; wires span pole to pole.</summary>
    private void BuildUtilityPoles(SimWorld w)
    {
        var r = w.Roads;
        var poles = new System.Collections.Generic.List<Transform3D>();
        var spans = new System.Collections.Generic.List<Transform3D>();
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (!HasUtilityPole(r, i, out var horizontal)) continue;
            var p = Grid.FromIndex(i);
            var hw = r.Lanes[i] * 3.5f / 2 + (r.IsWidened(i) ? 3.5f : 0);
            var center = new Vector3((p.X + 0.5f) * Grid.CellMeters, 0, (p.Y + 0.5f) * Grid.CellMeters);
            var pos = horizontal ? center + new Vector3(0, 0, -(hw + 3.2f)) : center + new Vector3(-(hw + 3.2f), 0, 0);
            // out of the way of those who cross; the wires reach that much less far, or farther
            float Aside(int cell) => Entrances.Beside(w, cell, horizontal ? 3 : 2, horizontal ? 0 : 1, w.Crossings.Midway(cell) || w.Crossings.Bridge(cell) ? 3 : 0, 0.8f);
            pos += horizontal ? new Vector3(Aside(i), 0, 0) : new Vector3(0, 0, Aside(i));
            // crossarm across the road direction
            var basis = horizontal ? new Basis(Vector3.Up, Mathf.Pi / 2) : Basis.Identity;
            poles.Add(new Transform3D(basis, pos));
            var ahead = horizontal ? Grid.Index(p.X + 2, p.Y) : Grid.Index(p.X, p.Y + 2);
            var mid = horizontal ? Grid.Index(p.X + 1, p.Y) : Grid.Index(p.X, p.Y + 1);
            var inBounds = horizontal ? p.X + 2 < Grid.Size : p.Y + 2 < Grid.Size;
            if (!inBounds || r.Lanes[mid] == 0 || r.IsCovered(mid) || r.IsBeside(mid) || !HasUtilityPole(r, ahead, out var h2) || h2 != horizontal) continue;
            // the span mesh runs along +Z; horizontal roads run along +X
            var spanBasis = horizontal ? new Basis(Vector3.Up, Mathf.Pi / 2) : Basis.Identity;
            var reach = 2 * Grid.CellMeters;
            spans.Add(new Transform3D(spanBasis * Basis.FromScale(new Vector3(1, 1, (reach + Aside(ahead) - Aside(i)) / reach)), pos));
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
        if (i < 0 || r.Lanes[i] == 0 || r.Walkway[i] || r.MeetsWalkway(i) || r.IsIntersection(i) || r.Highway[i] || _water[i] || r.IsUnder(i) || r.IsCovered(i) || r.IsBeside(i) || r.IsRamp(r.Neighbor(i, 0)) || r.IsRamp(r.Neighbor(i, 1)) || r.IsRamp(r.Neighbor(i, 2)) || r.IsRamp(r.Neighbor(i, 3)) || r.IsBend(i, out _, out _)) return false;
        var p = Grid.FromIndex(i);
        if ((p.X + p.Y) % 2 != 1) return false;
        horizontal = r.RunsOnTo(i, Grid.Neighbor(i, 0)) || r.RunsOnTo(i, Grid.Neighbor(i, 2));
        return true;
    }
}
