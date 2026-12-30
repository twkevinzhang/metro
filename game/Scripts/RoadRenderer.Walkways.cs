using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The streets for people on foot, paved from house to house, and the footbridges over the others.</summary>
public partial class RoadRenderer
{
    /// <summary>Metres from the ground to what people walk on.</summary>
    public const float FootbridgeHeight = 6;
    private static readonly Color BridgeWhite = new(0.86f, 0.87f, 0.86f), BridgeFloor = new(0.5f, 0.52f, 0.54f), BridgeGlass = new(0.42f, 0.58f, 0.64f), BridgeRail = new(0.3f, 0.36f, 0.4f);
    private static readonly Color[] Parasols = [new(0.92f, 0.86f, 0.72f), new(0.25f, 0.48f, 0.5f), new(0.85f, 0.62f, 0.25f)];

    /// <summary>Where a walkway comes in at the side of a street: level all the way, with bollards to keep cars out.</summary>
    private void Mouth(float room)
    {
        Pad(-H, H, Kerb, Math.Max(room, SidewalkWidth), 0.075f, Stone);
        Pad(-H, H, Kerb, Kerb + 0.4f, 0.085f, StoneBand);
        if (room < 4) return;
        foreach (var a in Places(0.2f, room - 0.5f, -9, -6.5f, -2.2f, 0, 2.2f, 6.5f, 9)) _props.Prism(Spot(a, room - 0.5f), 0.14f, 0.12f, 0.9f, 6, StoneBand);
    }

    /// <summary>The ground, the darker bands across it and what it is edged with, after the land beside it.</summary>
    private static (Color Ground, Color Runner, Color Joint, Color Leaf) Walkway(Pavement p) => p switch
    {
        Pavement.Homes => (Pavers, Stone, PaverJoint, new(0.38f, 0.58f, 0.27f)),
        Pavement.Shops => (Brick, BrickEdge, BrickDark, new(0.34f, 0.55f, 0.25f)),
        Pavement.Offices or Pavement.Labs => (Slate, Granite, SlateJoint, new(0.22f, 0.44f, 0.25f)),
        _ => (Stone, StoneBand.Lerp(Stone, 0.55f), StoneBand.Lerp(Stone, 0.35f), new(0.3f, 0.52f, 0.24f)),
    };

    private void BuildWalkway(SimWorld w, int x, int y, int i)
    {
        var r = w.Roads;
        float cx = (x + 0.5f) * Grid.CellMeters, cz = (y + 0.5f) * Grid.CellMeters;
        var conn = new bool[4];
        var beside = new Pavement[4];
        var style = Pavement.Plain;
        var n = 0;
        for (var d = 0; d < 4; d++)
        {
            conn[d] = r.RunsOnTo(i, r.Neighbor(i, d));
            if (conn[d]) n++;
            else if ((beside[d] = WalkOf(w, Grid.Neighbor(i, d))) != Pavement.Plain && (style == Pavement.Plain || beside[d] is Pavement.HighStreet or Pavement.Shops)) style = beside[d];
        }
        // the corners tell what is there where walkways meet
        for (var d = 0; d < 4 && style == Pavement.Plain; d++)
            if (Grid.Neighbor(i, d) is >= 0 and var next && Grid.Neighbor(next, (d + 1) & 3) is >= 0 and var corner && WalkOf(w, corner) is not Pavement.Walkway and var there) style = there;
        var (ground, runner, joint, leaf) = Walkway(style);
        _lift = LiftAt(w, i);
        Strip(cx - H, cz - H, cx + H, cz + H, 0.07f, ground);
        if (Overlay)
        {
            _lift = 0;
            return;
        }
        for (var a = -8f; a <= 8; a += 4)
            foreach (var d in new[] { 0, 1 }) Arm(cx, cz, d, a - 0.04f, a + 0.04f, -H, H, 0.078f, joint);
        for (var d = 0; d < 4; d++)
        {
            if (conn[d]) Arm(cx, cz, d, 0, H, -2.4f, 2.4f, 0.086f, runner);
            else Arm(cx, cz, d, H - 0.5f, H, -H, H, 0.09f, runner);
            if (!conn[d] && w.Water[i]) ArmBox(cx, cz, d, H - 0.3f, H, -H, H, 0, 1.1f, Barrier);
        }
        Strip(cx - 2.4f, cz - 2.4f, cx + 2.4f, cz + 2.4f, 0.086f, runner);
        var dry = !w.Water[i];
        _lift = 0;
        // nothing grows in the river or below an elevated road
        if (!dry || r.IsCovered(i)) return;
        var straight = n < 3 && conn[0] == conn[2] && conn[1] == conn[3] || n == 1;
        var seed = x * 7349 + y * 911;
        (_first, _last, _gapFrom, _gapTo) = (Until.Cell, Until.Cell, 0, 0);
        (_sideX, _sideZ, _kerb, _side, _axis) = (cx, cz, 0, 1, conn[0] || conn[2] ? 0 : 1);
        if (!straight)
        {
            // round a great tree
            var middle = new Vector3(cx, 0, cz);
            _props.Prism(middle, 2.3f, 2.3f, 0.5f, 10, BrickEdge);
            _props.Prism(middle, 1.95f, 1.95f, 0.62f, 10, HedgeGreen);
            Tree(middle, 0.85f, 3.6f, leaf);
            return;
        }
        var odd = (x + y) % 2 != 0;
        foreach (var a in new[] { -6f, 6f })
        {
            foreach (var (half, high, c) in new[] { (1.3f, 0.42f, BrickEdge), (1.1f, 0.5f, Bed) }) Block(a - half, a + half, -half, half, 0, high, c);
            var g = 0.88f + Rand(seed + (int)a) * 0.24f;
            Tree(Spot(a, 0), 0.6f, 3.2f, new Color(leaf.R * g, leaf.G * g, leaf.B * g));
        }
        if (odd)
        {
            // two benches back to back
            foreach (var l in new[] { -0.75f, 0.2f }) Block(-1.7f, 1.7f, l, l + 0.55f, 0.38f, 0.48f, Wood);
            Block(-1.7f, 1.7f, -0.12f, 0.12f, 0.48f, 0.95f, Wood);
            foreach (var a in new[] { -1.5f, 1.35f }) Block(a, a + 0.15f, -0.7f, 0.7f, 0, 0.38f, StoneBand);
        }
        else
        {
            Block(-1.8f, 1.8f, -0.8f, 0.8f, 0, 0.45f, BrickEdge);
            Block(-1.65f, 1.65f, -0.65f, 0.65f, 0, 0.62f, Palette.Pick(Flowers, (int)(Rand(seed) * 997)));
        }
        // what belongs to the houses stands before them, clear of their doors
        for (var d = 0; d < 4; d++)
        {
            if (conn[d]) continue;
            (_axis, _side) = ((d & 1) ^ 1, d is 1 or 2 ? 1 : -1);
            switch (beside[d])
            {
                case Pavement.Homes:
                    foreach (var a in new[] { -7f, 7f }) Block(a - 3.5f, a + 3.5f, 10.7f, 11.3f, 0, 0.7f, HedgeGreen);
                    break;
                case Pavement.Shops or Pavement.HighStreet:
                    foreach (var a in new[] { -7f, 7f })
                    {
                        if (Rand(seed * 5 + d * 31 + (int)a) < 0.35f) continue;
                        var at = Spot(a, 9.6f);
                        _props.Prism(at, 0.05f, 0.05f, 2.5f, 5, StoneBand);
                        _props.Prism(at + new Vector3(0, 2.2f, 0), 1.5f, 0.08f, 0.55f, 8, Palette.Pick(Parasols, (int)(Rand(seed + d) * 997)));
                        _props.Prism(at + new Vector3(0, 0.7f, 0), 0.5f, 0.5f, 0.06f, 8, BridgeWhite);
                        foreach (var side in new[] { -0.95f, 0.95f }) Block(a + side - 0.22f, a + side + 0.22f, 9.38f, 9.82f, 0, 0.45f, Wood);
                    }
                    break;
            }
        }
    }

    /// <summary>A footbridge: stairs in a glass tower at either end, and a deck with railings from the one to the other.</summary>
    private void BuildFootbridge(SimWorld w, int cell)
    {
        if (Overlay) return;
        var r = w.Roads;
        static Vector3 Middle(int c) => new((Grid.FromIndex(c).X + 0.5f) * Grid.CellMeters, 0, (Grid.FromIndex(c).Y + 0.5f) * Grid.CellMeters);
        static Vector3 Off(int d) => new(Dirs.Offsets[d].X, 0, Dirs.Offsets[d].Y);
        Vector3 a, b;
        var piers = 0;
        if (w.Crossings.Span(cell) is var (from, to, dir))
        {
            (a, b) = (Middle(from) + Off(dir) * Footpaths.StairsAt, Middle(to) - Off(dir) * Footpaths.StairsAt);
            piers = Grid.FromIndex(from).ManhattanTo(Grid.FromIndex(to)) - 1;
        }
        else
        {
            var across = r.RunsOnTo(cell, r.Neighbor(cell, 0)) || r.RunsOnTo(cell, r.Neighbor(cell, 2)) ? 1 : 0;
            Vector3 End(int d) => Middle(cell) + Off(d) * (r.Lanes[cell] * 3.5f / 2 + Math.Max(1, StreetLife.OutFrom(w, cell, d)));
            (a, b) = (End(across ^ 2), End(across));
        }
        var along = (b - a).Normalized();
        var aside = new Vector3(-along.Z, 0, along.X);
        var far = (b - a).Length();
        void Part(float a0, float a1, float l0, float l1, float y0, float y1, Color c)
        {
            Vector3 p = a + along * a0 + aside * l0, q = a + along * a1 + aside * l1;
            _props.Box(new(Math.Min(p.X, q.X), y0, Math.Min(p.Z, q.Z)), new(Math.Max(p.X, q.X), y1, Math.Max(p.Z, q.Z)), c, bottom: y0 > 0);
        }
        const float top = FootbridgeHeight, half = 1.15f, tower = 1.05f;
        Part(-tower, far + tower, -half, half, top - 0.45f, top - 0.08f, BridgeWhite);
        Part(-tower + 0.1f, far + tower - 0.1f, -half + 0.12f, half - 0.12f, top - 0.08f, top + 0.05f, BridgeFloor);
        foreach (var l in new[] { -half, half - 0.08f })
        {
            Part(tower, far - tower, l, l + 0.08f, top + 0.1f, top + 0.9f, BridgeGlass);
            Part(tower, far - tower, l - 0.02f, l + 0.1f, top + 0.95f, top + 1.05f, BridgeRail);
            for (var s = tower; s < far - tower; s += 2.4f) Part(s, s + 0.1f, l - 0.01f, l + 0.09f, top - 0.08f, top + 1, BridgeRail);
        }
        foreach (var end in new[] { 0, far })
        {
            Part(end - tower + 0.12f, end + tower - 0.12f, -half + 0.12f, half - 0.12f, 0.1f, top + 2.3f, BridgeGlass);
            foreach (var s in new[] { -tower, tower - 0.16f })
                foreach (var l in new[] { -half, half - 0.16f }) Part(end + s, end + s + 0.16f, l, l + 0.16f, 0, top + 2.4f, BridgeWhite);
            for (var y = 1.9f; y < top; y += 1.9f) Part(end - tower, end + tower, -half, half, y, y + 0.14f, BridgeWhite);
            Part(end - tower - 0.25f, end + tower + 0.25f, -half - 0.25f, half + 0.25f, top + 2.4f, top + 2.62f, BridgeWhite);
        }
        // between the carriageways
        for (var k = 1; k < piers; k++)
        {
            var s = Grid.CellMeters / 2 - Footpaths.StairsAt + k * Grid.CellMeters;
            Part(s - 0.35f, s + 0.35f, -0.7f, 0.7f, 0, top - 0.45f, BridgeWhite);
        }
    }
}
