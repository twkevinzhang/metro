using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Roundabouts: a small one within its cell, a large one as a ring of eight round a green.</summary>
public partial class RoadRenderer
{
    private const float LaneHalf = RoadNetwork.LaneWidth, Curb = 0.6f, Raised = 0.14f;
    /// <summary>Where the crosswalk before a roundabout begins and ends, metres from the middle of the last cell of the street.</summary>
    private const float ZebraFrom = 8f, ZebraTo = 10.6f;

    /// <summary>On the traffic map green says that a road is clear.</summary>
    private Color Green => Overlay ? Sidewalk : Bed;

    /// <summary>Whether people cross the street here, before the roundabout it leads to that way.</summary>
    private static bool WalksHere(RoadNetwork r, int i, int d) =>
        !RoadNetwork.IsDeck(i) && !r.IsRing(i) && !r.IsIntersection(i) && r.Neighbor(i, d) is >= 0 and var next && (r.IsSmallRoundabout(next) || r.IsRingJoint(next));

    private void Zebra(float cx, float cz, int d, float half)
    {
        for (var s = -half + 0.4f; s < half - 0.3f; s += 1.1f) Arm(cx, cz, d, ZebraFrom, ZebraTo, s, s + 0.55f, 0.04f, White);
    }

    /// <summary>Broken line across the lanes of those who come in and have to give way.</summary>
    private void GiveWay(RoadNetwork r, int i, float cx, float cz, int d, float half)
    {
        if (Overlay || r.Neighbor(i, d) is not (>= 0 and var from) || !r.LinkExists(RoadNetwork.LinkId(from, d ^ 2)) || r.PaintedStopLine(i, d) is not { } at) return;
        for (var s = -half + 0.25f; s < (r.OneWay[from] >= 0 ? half : 0) - 0.6f; s += 1.2f) Arm(cx, cz, d, at - 0.25f, at + 0.25f, s, s + 0.7f, 0.04f, White);
    }

    private float Jam(SimWorld w, int i, int d) => w.Roads.Neighbor(i, d) is >= 0 and var next
        ? Math.Max(w.Traffic.Congestion(RoadNetwork.LinkId(i, d)), w.Traffic.Congestion(RoadNetwork.LinkId(next, d ^ 2))) : 0;

    private void BuildSmallRoundabout(SimWorld w, int i)
    {
        var r = w.Roads;
        _lift = LiftAt(w, i);
        var at = Center(i, 0.02f + _lift);
        const float edge = Roundabout.OuterRadius, half = LaneHalf, walk = SidewalkWidth;
        // where the sides of a street cut the circle
        var cut = MathF.Asin(half / edge);
        var reach = MathF.Sqrt(edge * edge - half * half);
        var worst = 0f;
        var last = -1;
        for (var d = 0; d < 4; d++)
        {
            var open = r.IsRoad(r.Neighbor(i, d));
            var mid = d * MathF.PI / 2;
            // the pavement beside this side of the circle, up to the next
            float from = open ? mid + cut : mid, to = mid + MathF.PI / 2 - (r.IsRoad(r.Neighbor(i, (d + 1) & 3)) ? cut : 0);
            _kit.Arc(at with { Y = 0.06f + _lift }, edge, edge + walk, from, to, 12, Sidewalk);
            if (!open) continue;
            last = d;
            var jam = Overlay ? Jam(w, i, d) : 0;
            worst = Math.Max(worst, jam);
            Arm(at.X, at.Z, d, reach, H, -half, half, 0.02f, Overlay ? Heat(jam) : Asphalt);
            foreach (var side in new[] { 1, -1 })
            {
                Arm(at.X, at.Z, d, reach, H, side * half, side * (half + walk), 0.06f, Sidewalk);
                if (!Overlay && w.Water[i]) ArmBox(at.X, at.Z, d, reach, H, side * (half + walk - 0.3f), side * (half + walk), 0, 1.1f, Barrier);
            }
            GiveWay(r, i, at.X, at.Z, d, half);
            // the two directions part before the island
            if (!Overlay && r.OneWay[r.Neighbor(i, d)] < 0) Arm(at.X, at.Z, d, edge + 0.4f, H, -0.12f, 0.12f, 0.04f, Yellow);
        }
        if (last < 0) return;
        _kit.Arc(at, Roundabout.IslandRadius, edge, 0, Mathf.Tau, 48, Overlay ? Heat(worst) : Asphalt);
        Vector3 ground = at with { Y = _lift };
        _kit.Prism(ground, Roundabout.IslandRadius, Roundabout.IslandRadius, Raised, 32, Sidewalk);
        _kit.Disc(ground + new Vector3(0, Raised + 0.02f, 0), Roundabout.IslandRadius - Curb, 32, Green);
        if (Overlay) return;
        Tree(ground + new Vector3(0, Raised, 0), 0.8f, 2.6f, LeafOf(i));
        _lift = 0;
    }

    private static Color LeafOf(int cell) => new Color(0.2f, 0.42f, 0.2f).Lerp(new Color(0.32f, 0.5f, 0.2f), Rand(cell));

    /// <summary>One of the eight cells of a large one: the ring itself, the edge of the green, and the road that meets it.</summary>
    private void BuildRing(SimWorld w, int i)
    {
        var r = w.Roads;
        _lift = 0;
        var c = Grid.FromIndex(i);
        var round = r.RoundaboutAt(c)!.Value;
        var at = Center(i, 0);
        var off = new Int2(c.X - round.Centre.X, c.Y - round.Centre.Y);
        const float inner = LaneHalf + Curb;
        if (off.X != 0 && off.Y != 0)
        {
            // a quarter of a circle about the corner of the green
            var hub = at - new Vector3(off.X, 0, off.Y) * H;
            var from = MathF.Atan2(off.Y, off.X) - MathF.PI / 4;
            var jam = 0f;
            for (var d = 0; d < 4 && Overlay; d++)
                if (r.LinkExists(RoadNetwork.LinkId(i, d))) jam = Jam(w, i, d);
            void Band(float r0, float r1, float y, Color col) => _kit.Arc(hub with { Y = y }, r0, r1, from, from + MathF.PI / 2, 12, col);
            Band(0, H - inner, Raised + 0.02f, Green);
            Band(H - inner, H - LaneHalf, Raised, Sidewalk);
            Wall(hub, H - LaneHalf, from);
            Band(H - LaneHalf, H + LaneHalf, 0.02f, Overlay ? Heat(jam) : Asphalt);
            Band(H + LaneHalf, H + LaneHalf + SidewalkWidth, 0.06f, Sidewalk);
            if (Overlay) return;
            for (var k = 0; k < 3; k++)
                _kit.Arc(hub with { Y = 0.04f }, H - 0.08f, H + 0.08f, from + (k + 0.25f) / 3 * MathF.PI / 2, from + (k + 0.75f) / 3 * MathF.PI / 2, 3, White);
            return;
        }
        var side = off.X > 0 ? 0 : off.Y > 0 ? 1 : off.X < 0 ? 2 : 3;
        int back = side ^ 2, right = (side + 1) & 3, left = (side + 3) & 3;
        var arm = r.Neighbor(i, side) is >= 0 and var next && r.IsRoad(next) ? next : -1;
        // the ring runs across the way out
        Arm(at.X, at.Z, back, inner, H, -H, H, Raised + 0.02f, Green);
        ArmBox(at.X, at.Z, back, LaneHalf, inner, -H, H, 0, Raised, Sidewalk);
        foreach (var d in new[] { right, left }) Arm(at.X, at.Z, d, 0, H, -LaneHalf, LaneHalf, 0.02f, Overlay ? Heat(Jam(w, i, d)) : Asphalt);
        if (!Overlay)
            for (var k = 0; k < 4; k++) Arm(at.X, at.Z, right, -H + 1.5f + k * 6, -H + 4.5f + k * 6, -0.08f, 0.08f, 0.04f, White);
        if (arm < 0)
        {
            Arm(at.X, at.Z, side, LaneHalf, LaneHalf + SidewalkWidth, -H, H, 0.06f, Sidewalk);
            return;
        }
        var lanes = r.LinkLanes(i, arm);
        var half = lanes * RoadNetwork.LaneWidth / 2;
        Arm(at.X, at.Z, side, LaneHalf, H, -half, half, 0.02f, Overlay ? Heat(Jam(w, i, side)) : Asphalt);
        KerbCorner(at.X, at.Z, side, LaneHalf, half, SidewalkWidth, Math.Min(SidewalkWidth, H - half), Overlay ? Heat(Jam(w, i, side)) : Asphalt, true);
        KerbCorner(at.X, at.Z, left, half, LaneHalf, Math.Min(SidewalkWidth, H - half), SidewalkWidth, Overlay ? Heat(Jam(w, i, side)) : Asphalt, true);
        foreach (var s in new[] { 1, -1 })
        {
            Arm(at.X, at.Z, side, LaneHalf + SidewalkWidth, H, s * half, s * Math.Min(H, half + SidewalkWidth), 0.06f, Sidewalk);
            if (half + SidewalkWidth < H) Arm(at.X, at.Z, side, LaneHalf, LaneHalf + SidewalkWidth, s * (half + SidewalkWidth), s * H, 0.06f, Sidewalk);
        }
        if (Overlay) return;
        LaneMarks(r, arm, at.X, at.Z, side, true, (r.PaintedStopLine(i, side) ?? LaneHalf + 4) + RoadNetwork.LanesBeyondLine, H, lanes, r.OneWay[arm], true);
        GiveWay(r, i, at.X, at.Z, side, half);
    }

    /// <summary>The kerb stone round a corner of the green.</summary>
    private void Wall(Vector3 hub, float radius, float from)
    {
        const int segs = 12;
        for (var k = 0; k < segs; k++)
        {
            var (s0, c0) = MathF.SinCos(from + k * MathF.PI / 2 / segs);
            var (s1, c1) = MathF.SinCos(from + (k + 1) * MathF.PI / 2 / segs);
            Vector3 p = hub + new Vector3(c0, 0, s0) * radius, q = hub + new Vector3(c1, 0, s1) * radius, up = new(0, Raised, 0);
            _kit.Quad(p, q, q + up, p + up, new Vector3(c0, 0, s0), Sidewalk);
        }
    }

    /// <summary>The green in the middle of a large one.</summary>
    private void BuildIsland(int i)
    {
        var at = Center(i, 0);
        _kit.FlatRect(at.X - H, at.Z - H, at.X + H, at.Z + H, Raised + 0.02f, Green);
        if (Overlay) return;
        Tree(at, 1.7f, 4f, LeafOf(i));
        for (var k = 0; k < 6; k++)
        {
            var (s, c) = MathF.SinCos(k * MathF.PI / 3 + Rand(i) * 2);
            Tree(at + new Vector3(c, 0, s) * 12.5f, 0.75f + 0.3f * Rand(i * 7 + k), 2.2f, LeafOf(i * 7 + k));
            _kit.Disc(at + new Vector3(MathF.Cos(k * MathF.PI / 3 + 0.5f), 0, MathF.Sin(k * MathF.PI / 3 + 0.5f)) * 7.5f + new Vector3(0, Raised + 0.05f, 0), 1.6f, 12, Flowers[(i + k) % Flowers.Length]);
        }
    }

    private static Vector3 Center(int cell, float y)
    {
        var c = Grid.FromIndex(cell);
        return new Vector3((c.X + 0.5f) * Grid.CellMeters, y, (c.Y + 0.5f) * Grid.CellMeters);
    }
}
