using System;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Roads along which ramps go up or down within their own width: street, deck and ramp share it, and the kerbs and rails follow the lanes.</summary>
public partial class RoadRenderer
{
    private const float Lane = RoadNetwork.LaneWidth, Walk = 2.4f, Rail = 0.25f, RailHeight = 0.75f;
    /// <summary>From one end of a ramp to the other.</summary>
    private const float Run = (Ramp.Length - 1) * Grid.CellMeters;
    /// <summary>Metres over which an edge moves to its new place.</summary>
    private const float Taper = 12, Nose = 6;
    /// <summary>A ramp lower than this stands on a wall of earth.</summary>
    private const float Headroom = 3.6f;
    /// <summary>What is left of the deck's hard shoulder beside a ramp.</summary>
    private const float Narrow = 0.1f;

    private static float Ease(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>One direction of a cell of such a road, seen the way it is driven: metres along it from the middle of the cell, and to the right of the middle of the road.</summary>
    private readonly struct Half(RoadNetwork r, int cell, int way)
    {
        public readonly int Cell = cell, Way = way;
        public readonly Ramp? Ramp = r.RampsBeside(Grid.FromIndex(cell)).Where(o => (int)o.Way == way).Cast<Ramp?>().FirstOrDefault();
        /// <summary>From the beginning of the ramp to the middle of the cell.</summary>
        public float Start => Ramp is { } o ? (Math.Abs(Grid.FromIndex(Cell).X - o.Start.X) + Math.Abs(Grid.FromIndex(Cell).Y - o.Start.Y)) * Grid.CellMeters : 0;
        public bool Middle => Ramp is { } o && r.InTheMiddle(o);
        /// <summary>Lanes of the deck that go on beside the ramp.</summary>
        public int Kept => Ramp is { } o ? r.KeptBeside(o) : 1;

        /// <summary>Whether the ramp runs along here.</summary>
        public bool On(float a) => Ramp is not null && Start + a is >= 0 and <= Run;
        private float FromLow(float a) => Ramp!.Value.Down ? Run - Start - a : Start + a;
        public float FromHigh(float a) => Run - FromLow(a);
        /// <summary>Metres past the end of the ramp.</summary>
        private float Past(float a) => Ramp is null ? -1 : Start + a - Run;

        public float Top(float a) => Ramp!.Value.HeightAt(Start + a);
        public float Mid(float a)
        {
            var s = Math.Clamp(Start + a, 0, Run);
            var k = Math.Min(Sim.Ramp.Length - 2, (int)(s / Grid.CellMeters));
            return r.Lateral(r.RampLink(Ramp!.Value, k), 0, s - k * Grid.CellMeters);
        }
        /// <summary>Where the ramp and the deck are still, or again, one road.</summary>
        public bool Open(float a) => Top(a) > Interchange.DeckHeight - 0.3f || !Middle && FromHigh(a) < Grid.CellMeters && Mid(a) - Lane / 2 < Kept * Lane - 0.2f;
        /// <summary>Hard shoulder of the ramp where it meets the deck.</summary>
        public float Verge(float a) => Middle ? 0 : ShoulderWidth * (1 - Ease(FromHigh(a) / Taper));

        /// <summary>The link along which one drives in a half of the cell; its lanes at a place.</summary>
        public int Link(int node, bool ahead) => ahead ? RoadNetwork.LinkId(node, Way) : r.Neighbor(node, (Way + 2) & 3) is >= 0 and var before ? RoadNetwork.LinkId(before, Way) : -1;
        public int Lanes(bool ahead) => On(ahead ? 1 : -1) ? r.LanesForward(Link(Cell, ahead)) : r.Lanes[Cell] / 2;
        public float LaneMid(int lane, float a, bool ahead) => On(ahead ? 1 : -1) ? r.Lateral(Link(Cell, ahead), lane, ahead ? a : a + Grid.CellMeters) : (lane + 0.5f) * Lane;

        /// <summary>The kerb of the street.</summary>
        public float Kerb(float a, bool ahead)
        {
            var plain = r.Lanes[Cell] * Lane / 2;
            if (Ramp is not { } o) return plain;
            if (!On(ahead ? 1 : -1)) return o.Down && Past(a) >= 0 ? Merging(plain, a) : plain;
            // where the street ends below the ramp it stays as wide as it is there
            var goesOn = r.IsRoad(r.Neighbor(Cell, ahead ? Way : Way ^ 2));
            var side = goesOn ? ahead : !ahead;
            var street = LaneMid(Lanes(side) - 1, goesOn ? a : 0, side) + Lane / 2;
            var ramp = Mid(a) + Lane / 2;
            return Math.Max(street, Mathf.Lerp(ramp, street, Ease((Top(a) - Headroom) / (Interchange.DeckHeight - Headroom))));
        }

        /// <summary>Where the lanes of the deck end, and its hard shoulder.</summary>
        public (float Edge, float Verge) Deck(float a, bool ahead)
        {
            var plain = r.Lanes[RoadNetwork.Deck(Cell)] * Lane / 2;
            if (Ramp is not { } o) return (plain, ShoulderWidth);
            if (!On(ahead ? 1 : -1)) return (!o.Down && Past(a) >= 0 ? Merging(plain, a) : plain, ShoulderWidth);
            var t = Ease(FromLow(a) / Taper);
            return (Mathf.Lerp(plain, Kept * Lane, t), Mathf.Lerp(ShoulderWidth, Narrow, t));
        }

        /// <summary>A lane that came off the ramp goes on for a while beside the others.</summary>
        private float Merging(float plain, float a) => Math.Max(plain, Mathf.Lerp(Mid(a) + Lane / 2, plain, Ease(Past(a) / Taper)));
    }

    /// <summary>Everything drawn on a cell beside ramps, on both levels.</summary>
    private void BuildBeside(SimWorld w, int cell)
    {
        var r = w.Roads;
        var c = Grid.FromIndex(cell);
        float cx = (c.X + 0.5f) * Grid.CellMeters, cz = (c.Y + 0.5f) * Grid.CellMeters;
        var axis = (int)r.RampsBeside(c).First().Way;
        var node = RoadNetwork.Deck(cell);
        foreach (var way in new[] { axis, axis ^ 2 })
        {
            var half = new Half(r, cell, way);
            foreach (var ahead in new[] { false, true })
            {
                var (from, to) = ahead ? (0f, H) : (-H, 0f);
                var on = half.On(ahead ? 1 : -1);
                var lift = w.Water[cell] ? TerrainRenderer.WaterY + 0.05f : 0;
                if (r.IsRoad(cell)) Street(half, ahead, from, to, on, _ => lift);
                if (r.Lanes[node] > 0) DeckHalf(half, ahead, from, to, on);
                if (on) OnRamp(half, from, to);
            }

            void Street(Half h, bool ahead, float from, float to, bool on, Func<float, float> lift)
            {
                var link = h.Link(cell, ahead);
                var ends = link < 0 || !r.IsRoad(r.Neighbor(cell, ahead ? way : way ^ 2));
                float Kerb(float a) => h.Kerb(a, ahead);
                if (ends)
                {
                    var stop = r.Lanes[cell] * Lane / 2;
                    (from, to) = ahead ? (0f, stop) : (-stop, 0f);
                    var (e0, e1) = ahead ? (stop, stop + Walk) : (-stop - Walk, -stop);
                    Band(way, e0, e1, _ => 0, a => Math.Max(stop, Kerb(a)) + Walk, a => lift(a) + 0.06f, Sidewalk);
                }
                Band(way, from, to, _ => 0, Kerb, a => lift(a) + 0.02f, Overlay && !ends ? Heat(w.Traffic.Congestion(Driven(link, cell, ahead))) : Asphalt);
                Band(way, from, to, Kerb, a => Math.Max(Kerb(a) + 1, Math.Min(Kerb(a) + Walk, H)), a => lift(a) + 0.06f, Sidewalk);
                if (Overlay) return;
                if (w.Water[cell]) Wall(way, from, to, a => Math.Min(Kerb(a) + Walk, H) - 0.3f, 0.3f, lift, 1.1f, _ => true);
                Middle(cell, from, to, lift, a => !on || !h.Middle || h.Top(a) < 0.35f);
                if (ends) return;
                var lanes = h.Lanes(ahead);
                for (var k = 1; k < lanes; k++)
                {
                    var lane = k;
                    float Between(float a) => (h.LaneMid(lane - 1, a, ahead) + h.LaneMid(lane, a, ahead)) / 2;
                    // not where the ramp goes between them
                    if (h.LaneMid(lane, (from + to) / 2, ahead) - h.LaneMid(lane - 1, (from + to) / 2, ahead) < Lane + 0.2f)
                        Band(way, from, to, a => Between(a) - 0.08f, a => Between(a) + 0.08f, a => lift(a) + 0.04f, White, Dash);
                }
                if (r.BusLaneActive(link)) Band(way, from, to, a => h.LaneMid(lanes - 1, a, ahead) - 1.55f, a => h.LaneMid(lanes - 1, a, ahead) + 1.5f, a => lift(a) + 0.03f, BusLanePaint);
                // nobody drives between the lanes that have made room and the middle
                if (on && !h.Middle && r.Lanes[cell] == 4 && h.LaneMid(0, (from + to) / 2, ahead) > 2 * Lane && h.Mid(from) > Lane && h.Mid(to) > Lane)
                    Band(way, from, to, _ => 0.2f, _ => Lane - 0.3f, a => lift(a) + 0.07f, Sidewalk);
            }

            void DeckHalf(Half h, bool ahead, float from, float to, bool on)
            {
                const float top = Interchange.DeckHeight;
                var link = h.Link(node, ahead);
                if (link < 0 || !r.IsRoad(r.Neighbor(node, ahead ? way : way ^ 2)))
                {
                    var (n0, n1) = ahead ? (0f, Nose) : (-Nose, 0f);
                    var inner = DeckInner(on);
                    float Out(float a) => DeckNose(r, node, on, a);
                    Band(way, n0, n1, _ => inner, a => Math.Max(inner, Out(a)), _ => top + 0.02f, Overlay ? Shoulder : HighwayAsphalt);
                    if (!Overlay) Wall(way, n0, n1, a => Out(a) - Rail, Rail, _ => top, RailHeight, a => Out(a) - Rail > inner);
                    return;
                }
                float Edge(float a) => h.Deck(a, ahead).Edge;
                float Outer(float a) => Edge(a) + h.Deck(a, ahead).Verge;
                Band(way, from, to, _ => 0, Edge, _ => top + 0.02f, Overlay ? Heat(w.Traffic.Congestion(Driven(link, node, ahead))) : HighwayAsphalt);
                Band(way, from, to, Edge, Outer, _ => top + 0.015f, Shoulder);
                if (Overlay) return;
                bool Closed(float a) => !on || !h.Open(a);
                Wall(way, from, to, a => Outer(a) - Rail, Rail, _ => top, RailHeight, Closed);
                Band(way, from, to, a => Edge(a) - 0.3f, a => Edge(a) - 0.12f, _ => top + 0.04f, White, a => Closed(a) || Dash(a));
                Middle(node, from, to, _ => top, _ => true);
                for (var k = 1; k < (on ? h.Kept : r.Lanes[node] / 2); k++)
                {
                    var at = k * Lane;
                    Band(way, from, to, _ => at - 0.08f, _ => at + 0.08f, _ => top + 0.04f, White, Dash);
                }
            }

            void OnRamp(Half h, float from, float to)
            {
                var k = Math.Clamp((int)((h.Start + (from + to) / 2) / Grid.CellMeters), 0, Ramp.Length - 2);
                float Lo(float a) => h.Mid(a) - Lane / 2;
                float Hi(float a) => h.Mid(a) + Lane / 2;
                float Out(float a) => Hi(a) + h.Verge(a);
                bool Up(float a) => h.Top(a) > 0.03f;
                Band(way, from, to, Lo, Hi, a => h.Top(a) + 0.03f, Overlay ? Heat(w.Traffic.Congestion(r.RampLink(h.Ramp!.Value, k))) : HighwayAsphalt, Up);
                Band(way, from, to, Hi, Out, a => h.Top(a) + 0.025f, Shoulder, Up);
                if (Overlay) return;
                bool Left(float a) => h.Top(a) > 0.35f && (h.Middle || !h.Open(a) && h.Top(a) < Interchange.DeckHeight - 1.2f);
                Wall(way, from, to, a => Math.Max(Hi(a), Out(a) - Rail), Rail, h.Top, RailHeight, a => h.Top(a) > 0.35f && !(h.Middle && h.FromHigh(a) < Nose));
                Wall(way, from, to, Lo, Rail, h.Top, RailHeight, Left);
                Band(way, from, to, a => Lo(a) + 0.3f, a => Lo(a) + 0.42f, a => h.Top(a) + 0.045f, White, a => Up(a) && (h.Middle || !h.Open(a)));
                Band(way, from, to, a => Hi(a) - 0.3f, a => Hi(a) - 0.18f, a => h.Top(a) + 0.045f, White, Up);
            }

            // one direction from the other, or on a one-way road just a lane from the next
            void Middle(int road, float from, float to, Func<float, float> y, Func<float, bool> where)
            {
                if (r.OneWay[road] < 0) Band(way, from, to, _ => 0, _ => 0.12f, a => y(a) + 0.04f, Yellow, where);
                else Band(way, from, to, _ => 0, _ => 0.08f, a => y(a) + 0.04f, White, a => where(a) && Dash(a));
            }

            // on a one-way road both halves are driven the same way
            int Driven(int link, int road, bool ahead) =>
                r.LinkExists(link) || r.OneWay[road] < 0 ? link : ahead ? RoadNetwork.LinkId(r.Neighbor(road, way), way ^ 2) : RoadNetwork.LinkId(road, way ^ 2);

            // the same places as on the roads that lead here
            bool Dash(float a) => ((Dirs.Offsets[way].X + Dirs.Offsets[way].Y) * a % 6 + 6) % 6 < 3;
        }

        // laid between two lines along the road, at a height
        void Band(int way, float from, float to, Func<float, float> lo, Func<float, float> hi, Func<float, float> y, Color col, Func<float, bool>? where = null)
        {
            for (var a = from; a < to - 0.01f; a += 1)
            {
                var b = Math.Min(to, a + 1);
                if (where?.Invoke((a + b) / 2) == false || hi(a) - lo(a) < 0.01f && hi(b) - lo(b) < 0.01f) continue;
                _kit.Quad(Along(cx, cz, way, a, lo(a), y(a)), Along(cx, cz, way, a, hi(a), y(a)), Along(cx, cz, way, b, hi(b), y(b)), Along(cx, cz, way, b, lo(b), y(b)), Vector3.Up, col);
            }
        }

        // a low wall that stands on the road, its left face at a line along it
        void Wall(int way, float from, float to, Func<float, float> at, float thick, Func<float, float> y, float height, Func<float, bool> where)
        {
            for (var a = from; a < to - 0.01f; a += 1)
            {
                var b = Math.Min(to, a + 1);
                if (!where((a + b) / 2)) continue;
                Shell(cx, cz, way, a, b, at(a), at(a) + thick, at(b), at(b) + thick, y(a), y(b), y(a) + height, y(b) + height, Barrier, top: true);
                if (!where(a - 0.5f) || a == from) Face(way, a, at(a), at(a) + thick, y(a), y(a) + height, -1);
                if (!where(b + 0.5f) || b == to) Face(way, b, at(b), at(b) + thick, y(b), y(b) + height, 1);
            }
        }

        void Face(int way, float a, float lo, float hi, float y0, float y1, int toward)
        {
            var off = Dirs.Offsets[way];
            _kit.Quad(Along(cx, cz, way, a, lo, y0), Along(cx, cz, way, a, hi, y0), Along(cx, cz, way, a, hi, y1), Along(cx, cz, way, a, lo, y1), new Vector3(off.X, 0, off.Y) * toward, Barrier);
        }
    }

    /// <summary>A place on a cell: metres along a way from its middle, to the right of it, and up.</summary>
    private static Vector3 Along(float cx, float cz, int way, float a, float side, float y)
    {
        var off = Dirs.Offsets[way];
        return new(cx + off.X * a - off.Y * side, y, cz + off.Y * a + off.X * side);
    }

    /// <summary>The sides of a piece of road or wall between two places along it, and its top or its underside.</summary>
    private void Shell(float cx, float cz, int way, float a, float b, float lo0, float hi0, float lo1, float hi1, float under0, float under1, float over0, float over1, Color col, bool top = false, bool bottom = false)
    {
        Vector3 P(float at, float side, float y) => Along(cx, cz, way, at, side, y);
        var off = Dirs.Offsets[way];
        var right = new Vector3(-off.Y, 0, off.X);
        _kit.Quad(P(a, lo0, under0), P(b, lo1, under1), P(b, lo1, over1), P(a, lo0, over0), -right, col);
        _kit.Quad(P(a, hi0, under0), P(b, hi1, under1), P(b, hi1, over1), P(a, hi0, over0), right, col);
        if (top) _kit.Quad(P(a, lo0, over0), P(a, hi0, over0), P(b, hi1, over1), P(b, lo1, over1), Vector3.Up, col);
        if (bottom) _kit.Quad(P(a, lo0, under0), P(a, hi0, under0), P(b, hi1, under1), P(b, lo1, under1), Vector3.Down, col);
    }

    /// <summary>Where a deck stops short, its end closes in on the ramps up its middle, or on the middle itself.</summary>
    private static float DeckNose(RoadNetwork r, int node, bool ramp, float a) =>
        Mathf.Lerp(r.Lanes[node] * Lane / 2 + ShoulderWidth, DeckInner(ramp) + (ramp ? Rail : 0), Math.Abs(a) / Nose);

    private static float DeckInner(bool ramp) => ramp ? Lane : 0;

    /// <summary>What carries the deck and the ramps over a cell beside ramps: slabs, walls of earth where a ramp is low, and pillars.</summary>
    private void BuildBesideBodies(SimWorld w, int cell)
    {
        var r = w.Roads;
        var c = Grid.FromIndex(cell);
        float cx = (c.X + 0.5f) * Grid.CellMeters, cz = (c.Y + 0.5f) * Grid.CellMeters;
        var axis = (int)r.RampsBeside(c).First().Way;
        var node = RoadNetwork.Deck(cell);
        const float top = Interchange.DeckHeight - 0.05f, low = top - DeckThick;
        var ground = w.Water[cell] ? TerrainRenderer.WaterY - 3 : 0;
        foreach (var way in new[] { axis, axis ^ 2 })
        {
            var h = new Half(r, cell, way);
            var off = Dirs.Offsets[way];
            foreach (var ahead in new[] { false, true })
            {
                var (from, to) = ahead ? (0f, H) : (-H, 0f);
                var on = h.On(ahead ? 1 : -1);
                if (r.Lanes[node] > 0)
                {
                    var ends = !r.IsRoad(r.Neighbor(node, ahead ? way : way ^ 2));
                    var inner = ends ? DeckInner(on) : 0;
                    float Out(float a) => ends ? Math.Max(inner, DeckNose(r, node, on, a)) : h.Deck(a, ahead).Edge + h.Deck(a, ahead).Verge;
                    var (d0, d1) = !ends ? (from, to) : ahead ? (0, Nose) : (-Nose, 0f);
                    for (var a = d0; a < d1 - 0.01f; a += 1) Shell(cx, cz, way, a, a + 1, inner, Out(a), inner, Out(a + 1), low, low, top, top, Concrete, top: true, bottom: true);
                }
                if (!on) continue;
                for (var a = from; a < to - 0.01f; a += 1)
                {
                    float b = a + 1, y0 = h.Top(a), y1 = h.Top(b);
                    if (y0 < 0.03f && y1 < 0.03f) continue;
                    // on earth as far as nobody could drive below
                    var solid = Math.Max(y0, y1) < Headroom;
                    float u0 = solid ? ground : y0 - 0.05f - DeckThick, u1 = solid ? ground : y1 - 0.05f - DeckThick;
                    float Lo(float at) => h.Mid(at) - Lane / 2;
                    float Hi(float at) => h.Mid(at) + Lane / 2 + Math.Max(Rail, h.Verge(at));
                    Shell(cx, cz, way, a, b, Lo(a), Hi(a), Lo(b), Hi(b), u0, u1, y0, y1, Concrete, bottom: !solid);
                    // the wall that ends the earth
                    if (!solid && Math.Max(h.Top(a - 1), y0) < Headroom) End(a, -1, y0);
                    if (!solid && Math.Max(h.Top(b + 1), y1) < Headroom) End(b, 1, y1);

                    void End(float at, int toward, float y) =>
                        _kit.Quad(Along(cx, cz, way, at, Lo(at), ground), Along(cx, cz, way, at, Hi(at), ground), Along(cx, cz, way, at, Hi(at), y), Along(cx, cz, way, at, Lo(at), y), new Vector3(off.X, 0, off.Y) * -toward, Concrete);
                }
            }
            // a pillar of its own where it is high and the deck does not carry it yet
            if (h.On(0) && h.Top(0) > Headroom && h.Top(0) < Interchange.DeckHeight - 0.5f) Pillar(h.Mid(0), h.Top(0) - 0.05f - DeckThick, way);
        }
        if (r.Lanes[node] == 0) return;
        Pillar(0, low, axis);
        var reach = Math.Min(new Half(r, cell, axis).Deck(0, true).Edge, new Half(r, cell, axis ^ 2).Deck(0, true).Edge);
        var beam = Dirs.Offsets[axis].X != 0 ? new Vector3(0.6f, 0, reach) : new Vector3(reach, 0, 0.6f);
        _kit.Box(new Vector3(cx, low - 0.7f, cz) - beam, new Vector3(cx, low, cz) + beam, Concrete, bottom: true);

        void Pillar(float side, float up, int way)
        {
            var p = Along(cx, cz, way, 0, side, 0);
            _kit.Box(new(p.X - 0.45f, ground, p.Z - 0.45f), new(p.X + 0.45f, up, p.Z + 0.45f), Concrete);
        }
    }
}
