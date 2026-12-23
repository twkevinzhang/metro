using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The river: water running south, with a pale sandy rim where it meets the land.</summary>
public partial class TerrainRenderer : Node3D
{
    public const float WaterY = 0.07f;
    private const float Rim = 2.4f;
    private static readonly Color Sand = new(0.72f, 0.68f, 0.52f);

    private MeshInstance3D _water = null!, _banks = null!;
    private SimWorld? _shown;

    public override void _Ready()
    {
        _water = new MeshInstance3D { Mesh = new ArrayMesh(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = Shaders.Make(Shaders.Water) };
        _banks = new MeshInstance3D { Mesh = new ArrayMesh(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = Shaders.VertexColor(0.95f) };
        AddChild(_water);
        AddChild(_banks);
    }

    /// <summary>
    /// Places by the river instead of by the map: how far across the stream (-1 and 1 at the banks), and how many metres
    /// down it. The river runs north to south, so one middle and one width per row of cells say it all.
    /// </summary>
    private static Func<Vector3, Vector2> Stream(SimWorld w)
    {
        const int n = Grid.Size, soft = 3;
        var (mid, half) = (new float[n], new float[n]);
        for (var y = 0; y < n; y++)
        {
            int lo = n, hi = -1;
            for (var x = 0; x < n; x++)
                if (w.Water[Grid.Index(x, y)]) (lo, hi) = (Math.Min(lo, x), x);
            (mid[y], half[y]) = hi < 0 ? (y > 0 ? (mid[y - 1], half[y - 1]) : (0, 1)) : ((lo + hi + 1) / 2f, (hi - lo + 1) / 2f);
        }
        float Smooth(float[] of, int y)
        {
            var sum = 0f;
            for (var d = -soft; d <= soft; d++) sum += of[Math.Clamp(y + d, 0, n - 1)];
            return sum / (2 * soft + 1);
        }
        var (centre, wide, down) = (new float[n], new float[n], new float[n]);
        for (var y = 0; y < n; y++)
        {
            (centre[y], wide[y]) = (Smooth(mid, y) * Grid.CellMeters, Smooth(half, y) * Grid.CellMeters);
            if (y > 0) down[y] = down[y - 1] + new Vector2(Grid.CellMeters, centre[y] - centre[y - 1]).Length();
        }
        return p =>
        {
            var at = Mathf.Clamp(p.Z / Grid.CellMeters - 0.5f, 0, n - 1.001f);
            var y = (int)at;
            var t = at - y;
            return new Vector2((p.X - Mathf.Lerp(centre[y], centre[y + 1], t)) / Mathf.Lerp(wide[y], wide[y + 1], t), Mathf.Lerp(down[y], down[y + 1], t));
        };
    }

    private readonly System.Collections.Generic.List<int> _bankCells = new();
    private ulong _bankSig;

    /// <summary>
    /// The river itself never changes within a city; only the land cells along it matter, because a bank corner
    /// is rounded off only while that cell is open ground. Call under the sim lock.
    /// </summary>
    public void Sync(SimWorld w)
    {
        if (!ReferenceEquals(w, _shown))
        {
            _bankCells.Clear();
            for (var i = 0; i < Grid.CellCount; i++)
            {
                if (w.Water[i]) continue;
                for (var d = 0; d < 4; d++)
                    if (Grid.Neighbor(i, d) is var n and >= 0 && w.Water[n]) { _bankCells.Add(i); break; }
            }
        }
        ulong sig = 1469598103934665603UL;
        foreach (var i in _bankCells) sig = (sig ^ (ulong)((w.Roads.Lanes[i] > 0 || w.Roads.IsRamp(RoadNetwork.Deck(i)) ? 1 : 0) | (w.BuildingAt[i] >= 0 ? 2 : 0))) * 1099511628211UL;
        if (ReferenceEquals(w, _shown) && sig == _bankSig) return;
        _shown = w;
        _bankSig = sig;
        var water = new MeshKit { Map = Stream(w) };
        var banks = new MeshKit();
        const float c = Grid.CellMeters;
        const float h = c / 2;
        bool Wet(int x, int y) => Grid.InBounds(new Int2(x, y)) && w.Water[Grid.Index(x, y)];
        bool Dry(int x, int y) => Grid.InBounds(new Int2(x, y)) && !w.Water[Grid.Index(x, y)];
        // open land with water on the two sides of a corner gives that corner to the river
        bool LandCut(int x, int y, int dx, int dy) =>
            Dry(x, y) && w.Roads.Lanes[Grid.Index(x, y)] == 0 && !w.Roads.IsRamp(RoadNetwork.Deck(Grid.Index(x, y))) && w.BuildingAt[Grid.Index(x, y)] < 0 && Wet(x + dx, y) && Wet(x, y + dy);
        // sand strip along a bank from p0 to p1, reaching Rim metres toward the water side
        void Bank(Vector3 p0, Vector3 p1, Vector3 toWater)
        {
            var o = toWater.Normalized() * Rim;
            banks.Quad(p0, p1, p1 + o, p0 + o, Vector3.Up, Sand);
        }
        var pts = new System.Collections.Generic.List<Vector3>(8);
        var corners = new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) };
        for (var y = 0; y < Grid.Size; y++)
        for (var x = 0; x < Grid.Size; x++)
        {
            float mx = (x + 0.5f) * c, mz = (y + 0.5f) * c;
            var mid = new Vector3(mx, WaterY, mz);
            if (Wet(x, y))
            {
                // the cell, with any corner that juts into the land cut off at 45°: banks run diagonally, not in steps
                pts.Clear();
                foreach (var (dx, dy) in corners)
                {
                    var corner = mid + new Vector3(dx * h, 0, dy * h);
                    if (!(Dry(x + dx, y) && Dry(x, y + dy))) { pts.Add(corner); continue; }
                    // clockwise from above: the midpoint this corner is reached from, then the one it leads to
                    Vector3 alongX = mid + new Vector3(0, 0, dy * h), alongZ = mid + new Vector3(dx * h, 0, 0);
                    var (first, second) = dx == dy ? (alongZ, alongX) : (alongX, alongZ);
                    pts.Add(first);
                    pts.Add(second);
                    Bank(first + Vector3.Up * 0.02f, second + Vector3.Up * 0.02f, mid - corner);
                }
                for (var k = 0; k < pts.Count; k++) water.Tri(mid, pts[k], pts[(k + 1) % pts.Count], Vector3.Up, Colors.White);
                // straight banks, half a side at a time: a half that ends in a cut corner (ours or the land's) has none
                foreach (var (ox, oy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                {
                    if (!Dry(x + ox, y + oy)) continue;
                    int tx = Math.Abs(oy), ty = Math.Abs(ox);
                    foreach (var t in new[] { -1, 1 })
                    {
                        int dx = ox + t * tx, dy = oy + t * ty;
                        if (Dry(x + dx, y) && Dry(x, y + dy)) continue;
                        if (LandCut(x + ox, y + oy, -ox + t * tx, -oy + t * ty)) continue;
                        var e = mid + new Vector3(ox * h, 0.02f, oy * h);
                        var end = e + new Vector3(t * tx * h, 0, t * ty * h);
                        var inner = end - new Vector3(ox * Rim, 0, oy * Rim);
                        banks.FlatRect(e.X, e.Z, inner.X, inner.Z, e.Y, Sand);
                    }
                }
            }
            else
            {
                foreach (var (dx, dy) in corners)
                {
                    if (!LandCut(x, y, dx, dy)) continue;
                    var corner = mid + new Vector3(dx * h, 0, dy * h);
                    Vector3 a = mid + new Vector3(dx * h, 0, 0), b = mid + new Vector3(0, 0, dy * h);
                    water.Tri(corner, a, b, Vector3.Up, Colors.White);
                    Bank(a + Vector3.Up * 0.02f, b + Vector3.Up * 0.02f, corner - mid);
                }
            }
        }
        water.ToMesh(null, (ArrayMesh)_water.Mesh);
        banks.ToMesh(null, (ArrayMesh)_banks.Mesh);
    }
}
