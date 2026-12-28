using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Where roads cross: each keeps its own width up to the edge of the other, with round kerbs between them.</summary>
public partial class RoadRenderer
{
    private void PaveJunction(SimWorld w, int i, float cx, float cz, bool[] conn, int way)
    {
        var r = w.Roads;
        var raised = RoadNetwork.IsDeck(i);
        int[] lanes = new int[4], oneWay = new int[4];
        float[] half = new float[4], verge = new float[4];
        var fast = new bool[4];
        var colour = new Color[4];
        var middle = r.Highway[i] || raised ? HighwayAsphalt : Asphalt;
        var worst = 0f;
        for (var d = 0; d < 4; d++)
        {
            if (!conn[d]) continue;
            var next = d == way ? i : r.Neighbor(i, d);
            lanes[d] = r.LinkLanes(i, next);
            half[d] = lanes[d] * 3.5f / 2;
            fast[d] = raised || r.Highway[next] || RoadNetwork.IsDeck(next);
            verge[d] = fast[d] ? ShoulderWidth : SidewalkWidth;
            oneWay[d] = Along(r.OneWay[next], d) ? r.OneWay[next] : Along(r.OneWay[i], d) ? r.OneWay[i] : -1;
            colour[d] = fast[d] ? HighwayAsphalt : Asphalt;
            if (!Overlay || d == way) continue;
            var jam = Math.Max(w.Traffic.Congestion(RoadNetwork.LinkId(i, d)), w.Traffic.Congestion(RoadNetwork.LinkId(next, (d + 2) & 3)));
            worst = Math.Max(worst, jam);
            colour[d] = Heat(jam);
        }
        if (Overlay) middle = Heat(worst);

        for (var d = 0; d < 4; d++)
        {
            if (!conn[d]) continue;
            foreach (var side in new[] { 1, -1 })
            {
                int beside = (d + side) & 3, across = (d - side) & 3, back = (d + 2) & 3;
                // up to the road that turns off here, or to where the one on the other side would come out
                var edge = conn[beside] ? half[beside] : half[across];
                Arm(cx, cz, d, edge, H, 0, side * half[d], 0.02f, colour[d]);
                if (side > 0 || !conn[beside]) Arm(cx, cz, d, 0, edge, 0, side * half[d], 0.02f, middle);
                if (side > 0 && conn[beside]) KerbCorner(cx, cz, d, half[beside], half[d], verge[beside], verge[d], middle, !fast[d] && !fast[beside]);

                var from = conn[beside] ? half[beside] + verge[beside] : 0;
                float inner = half[d], outer = half[d] + verge[d];
                var (y, kerb) = fast[d] ? (0.03f, Shoulder) : (0.06f, Sidewalk);
                // the road narrows here: its wider half ends in a kerb
                if (!conn[beside] && conn[back] && half[back] > half[d]) Arm(cx, cz, d, 0, verge[d], side * outer, side * (half[back] + verge[back]), y, kerb);
                if (from >= H) continue;
                Arm(cx, cz, d, from, H, side * inner, side * outer, y, kerb);
                if (Overlay) continue;
                if (fast[d])
                {
                    ArmBox(cx, cz, d, from, H, side * (outer - 0.25f), side * outer, 0, 0.75f, Barrier);
                    Arm(cx, cz, d, from, H, side * (inner - 0.3f), side * (inner - 0.12f), 0.04f, White);
                }
                else if (!raised && w.Water[i]) ArmBox(cx, cz, d, from, H, side * (outer - 0.3f), side * outer, 0, 1.1f, Barrier);
            }
        }
        if (Overlay) return;

        for (var d = 0; d < 4; d++)
        {
            if (!conn[d]) continue;
            var across = Math.Max(half[(d + 1) & 3], half[(d + 3) & 3]);
            var line = r.PaintedStopLine(i, d);
            LaneMarks(r, i, cx, cz, d, d == way, line + RoadNetwork.LanesBeyondLine ?? across + 0.5f, H, lanes[d], oneWay[d], true);
            if (line is not { } at) continue;
            // nobody walks along the highway
            if (raised || !fast[d])
                for (var s = -half[d] + 0.4f; s < half[d] - 0.3f; s += 1.1f) Paint(d, at - 3.25f, at - 0.65f, s, s + 0.55f);
            // where there are traffic lights, the light on the road is the stop line (SignalRenderer)
            if (Settings.Signals || oneWay[d] == d) continue;
            // on the half that comes in (right-hand traffic)
            Paint(d, at - 0.25f, at + 0.25f, -half[d], oneWay[d] >= 0 ? half[d] : 0);
        }

        static bool Along(int oneWay, int d) => oneWay >= 0 && ((oneWay ^ d) & 1) == 0;

        // white paint that may reach into the next cell, which can lie on a bridge
        void Paint(int d, float a0, float a1, float l0, float l1)
        {
            if (a0 < H) Arm(cx, cz, d, a0, Math.Min(a1, H), l0, l1, 0.04f, White);
            if (a1 <= H) return;
            var here = _lift;
            _lift = LiftAt(w, r.Neighbor(i, d));
            Arm(cx, cz, d, Math.Max(a0, H), a1, l0, l1, 0.04f, White);
            _lift = here;
        }
    }
    /// <summary>The kerb between two roads, round towards the lanes: beyond half the width of the one, <paramref name="a"/>, and of the other, <paramref name="l"/>, to the right of the way <paramref name="d"/>.</summary>
    private void KerbCorner(float cx, float cz, int d, float a, float l, float wide, float side, Color road, bool paved)
    {
        var (y, kerb) = paved ? (0.06f, Sidewalk) : (0.03f, Shoulder);
        float a1 = a + wide, l1 = l + side;
        var radius = Math.Min(Math.Min(side, wide), H - Math.Max(a, l));
        Arm(cx, cz, d, a, a + radius, l, l + radius, 0.02f, road);
        if (a1 > a + radius) Arm(cx, cz, d, a + radius, a1, l, l1, y, kerb);
        if (l1 > l + radius) Arm(cx, cz, d, a, a + radius, l + radius, l1, y, kerb);
        var off = Dirs.Offsets[d];
        Vector3 P(float along, float lateral) => On(cx + off.X * along - off.Y * lateral, y, cz + off.Y * along + off.X * lateral);
        const int segs = 6;
        for (var k = 0; k < segs; k++)
        {
            var (s0, c0) = MathF.SinCos(k * MathF.PI / 2 / segs);
            var (s1, c1) = MathF.SinCos((k + 1) * MathF.PI / 2 / segs);
            float am = a + radius, lm = l + radius;
            _kit.Tri(P(am, lm), P(am - radius * c0, lm - radius * s0), P(am - radius * c1, lm - radius * s1), Vector3.Up, kerb);
        }
    }
}
