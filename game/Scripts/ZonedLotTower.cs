using System;
using System.Collections.Generic;
using Godot;

namespace OpenCity.Game;

/// <summary>Residential towers put together from a foot, a body, a way to treat the walls and a top, each drawn on its own.</summary>
internal sealed partial class ZonedLot
{
    /// <summary>An upright block of a tower: its middle, its size, and from what height to what height.</summary>
    private readonly record struct Block(float X, float Z, float W, float D, float Y0, float Y1);

    internal const int TowerBodies = 7;

    private enum Walls { Plain, Balconies, Piers, Bands, GlassCorner }

    private Color Tower()
    {
        var h = 40 + R(3) * 46;
        // brick and stone with cornices and pointed tops, or plaster and concrete with flat and slanted ones
        var classic = Chance(20, 0.42f);
        var wall = Palette.Tower(H(11));
        var wall2 = wall.Lerp(Chance(12, 0.5f) ? White : Dark, 0.3f);
        var mat = classic ? Chance(13, 0.7f) ? MBrick : MPlaster : Chance(13, 0.55f) ? MPlaster : MConcrete;
        var style = classic && Chance(23, 0.45f) ? StPunched : StFlats;
        var trim = Chance(14, 0.7f) ? Stone : White;
        var accent = Palette.Accent(H(15));
        var glow = Chance(16, 0.35f) ? 1 + N(18, 3) + Hue(19) : 0;
        var side = Chance(1, 0.5f) ? 1 : -1;

        var foot = N(21, 4);
        var lift = foot switch { 0 => 7.7f, 1 => 9.4f, 2 => 5.4f, _ => 4.2f };
        var top = lift + h;
        var blocks = Body(N(17, TowerBodies), lift, h, side);
        // a wing at the side needs a tower that leaves room for it
        float x0 = 99, x1 = -99, z0 = 99, z1 = -99;
        foreach (var b in blocks)
        {
            if (b.Y0 > lift + 0.1f) continue;
            (x0, x1) = (Math.Min(x0, b.X - b.W / 2), Math.Max(x1, b.X + b.W / 2));
            (z0, z1) = (Math.Min(z0, b.Z - b.D / 2), Math.Max(z1, b.Z + b.D / 2));
        }
        var front = Foot(foot, lift, (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z1 - z0, trim, wall2, classic, side);
        Lobby(front, accent);

        var walls = (Walls)(classic ? N(24, 3) : N(24, 5));
        var highest = 0;
        for (var i = 1; i < blocks.Count; i++) if (blocks[i].Y1 > blocks[highest].Y1) highest = i;
        for (var i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            var c = i % 2 == 0 ? wall : wall2;
            B(b.X, b.Y0, b.Z, b.W, b.Y1 - b.Y0, b.D, c, style, mat, i == highest ? glow : 0);
            if (b.Y1 - b.Y0 > 9) Treat(walls, b, trim, accent, side);
            if (classic) Cornice(b.X, b.Y1, b.Z, b.W, b.D, trim);
            if (i != highest) Terrace(b, blocks);
        }
        Top(classic ? N(25, 4) switch { 0 => 0, 1 => 3, 2 => 6, _ => 3 } : N(25, 5) switch { 0 => 0, 1 => 1, 2 => 2, 3 => 4, _ => 5 }, blocks[highest], wall, trim, accent, side);

        Tree(-10.2f, 10.3f, 0.8f, 252);
        Tree(10.2f, 10.3f, 0.8f, 258);
        return Plaza;
    }

    /// <summary>The shape of the tower, from the top of its foot up.</summary>
    private List<Block> Body(int kind, float y, float h, int side)
    {
        var top = y + h;
        switch (kind)
        {
            case 0:   // one slim shaft to a side
            {
                float w = Mix(30, 11, 14), d = Mix(31, 11, 14);
                return [new(side * 2.6f, -1.4f, w, d, y, top)];
            }
            case 1:   // set back twice, towards one corner
            {
                float a = y + h * Mix(30, 0.32f, 0.5f), b = a + (top - a) * Mix(31, 0.4f, 0.65f);
                return [new(0, -0.4f, 17.6f, 16, y, a), new(side * 1.6f, -1.6f, 13.6f, 12.6f, a, b), new(side * 3, -2.6f, 9.8f, 9.4f, b, top)];
            }
            case 2:   // two of unlike height, joined by a neck
            {
                var low = y + h * Mix(30, 0.55f, 0.85f);
                return [new(side * 5.3f, -1.6f, 8.6f, 12.6f, y, top), new(0, -1, 2.6f, 6, y, low - 5), new(side * -5.3f, 0.8f, 8.6f, 12.6f, y, low)];
            }
            case 3:   // a cross, one arm a storey higher
                return [new(0, -0.6f, 8.4f, 16.4f, y, top), new(0, -0.6f, 17.6f, 8, y, top - 3.1f - 3.1f * N(30, 3))];
            case 4:   // boxes put on each other out of line
            {
                var n = h > 62 ? 4 : 3;
                var each = h / n;
                var list = new List<Block>();
                for (var i = 0; i < n; i++)
                {
                    var off = (i % 2 == 0 ? 1 : -1) * side * 1.5f;
                    list.Add(new(off, -0.8f + (i % 2 == 0 ? 0.7f : -0.7f), 13.4f, 12.8f, y + i * each + (i > 0 ? 1.1f : 0), y + (i + 1) * each));
                }
                // the dark joints between them
                for (var i = 1; i < n; i++) B(0, y + i * each, -0.8f, 11, 1.1f, 10.6f, Dark, StPlain, MConcrete);
                return list;
            }
            case 5:   // a slab in two halves, one lower
            {
                var low = top - h * Mix(30, 0.12f, 0.38f);
                return [new(side * 4.6f, -1, 9.6f, 10.8f, y, top), new(side * -4.9f, -0.4f, 9.4f, 10.4f, y, low)];
            }
            default:  // an L: a tower at the corner, a lower wing along each street
            {
                var low = y + h * Mix(30, 0.4f, 0.62f);
                return [new(side * 4.4f, -4.4f, 10.4f, 9.6f, y, top), new(side * 4.4f, 4.6f, 8.6f, 8.6f, y, low), new(side * -5.6f, -4.9f, 9.6f, 8, y, low - 6.2f)];
            }
        }
    }

    /// <summary>What the tower stands on; returns how far out its front wall is.</summary>
    private float Foot(int kind, float lift, float x, float z, float w, float d, Color trim, Color wall, bool classic, int side)
    {
        switch (kind)
        {
            case 0:   // a broad foot of two layers with a garden on it
                B(0, 0, 0.4f, 20.6f, 4.4f, 18.6f, trim, StPunched, MConcrete);
                B(0, 4.4f, 0.4f, 19.6f, lift - 4.4f, 17.6f, wall, StPunched, MConcrete);
                foreach (var gx in new[] { -8.2f, 8.2f })
                {
                    if (gx > x - w / 2 - 1.4f && gx < x + w / 2 + 1.4f) continue;
                    Slab(gx, 0.4f, 2.6f, 15, Lawn, lift + 0.02f);
                    Tree(gx, 5.6f, 0.55f, gx < 0 ? 240 : 243, lift);
                    Tree(gx, -3.6f, 0.5f, gx < 0 ? 246 : 249, lift);
                }
                return 9.7f;
            case 1:   // three storeys of stone, a little wider than what they carry
                (w, d) = (Math.Min(w + 1.2f, 20.6f), Math.Min(d + 1.2f, 19));
                B(x, 0, z, w, lift, d, trim, StPunched, MConcrete);
                Cornice(x, lift, z, w, d, classic ? trim : wall);
                return z + d / 2;
            case 2:   // glass set back behind columns
            {
                B(x, 0, z, w - 2.6f, lift - 0.6f, d - 2.6f, Lin(0.40f, 0.62f, 0.74f), StCurtain, MConcrete);
                B(x, lift - 0.7f, z, w + 0.5f, 0.75f, d + 0.5f, trim);
                foreach (var cx in new[] { -1f, -0.33f, 0.33f, 1f })
                    foreach (var cz in new[] { -1f, 1f }) B(x + cx * (w / 2 - 0.5f), 0, z + cz * (d / 2 - 0.5f), 0.75f, lift - 0.6f, 0.75f, trim, StPlain, MConcrete);
                return z + d / 2 - 1.3f;
            }
            default:  // a low wing beside it, as far as there is room
            {
                B(x, 0, z, w + 0.4f, lift, d + 0.4f, trim, StPunched, MConcrete);
                float from = x > 0 ? -10.2f : x + w / 2, to = x > 0 ? x - w / 2 : 10.2f;
                if (x == 0 || to - from < 4) return z + d / 2 + 0.2f;
                var high = 6.4f + 3.1f * N(32, 3);
                B((from + to) / 2, 0, -0.4f, to - from, high, 15.6f, wall, StFlats, MPlaster);
                Hedge((from + to) / 2, 6.6f, to - from - 1, 0.8f, 0.8f, high);
                Tree((from + to) / 2, 2, 0.5f, 240, high);
                return z + d / 2 + 0.2f;
            }
        }
    }

    private void Treat(Walls walls, Block b, Color trim, Color accent, int side)
    {
        var high = b.Y1 - b.Y0;
        switch (walls)
        {
            case Walls.Balconies:
                foreach (var out_ in new[] { 1, -1 })
                    B(b.X, b.Y0, b.Z + out_ * (b.D / 2 + 0.6f), Math.Min(5.4f, b.W * 0.45f), high - 3.1f, 1.3f, trim, StRibbon, MConcrete);
                break;
            case Walls.Piers:
            {
                // the outer ones stay inside the side walls, or they would cover the windows there
                var n = Math.Max(2, Mathf.RoundToInt(b.W / 4.4f));
                for (var i = 0; i <= n; i++)
                    B(b.X - b.W / 2 + 0.4f + i * (b.W - 0.8f) / n, b.Y0, b.Z, 0.6f, high + 0.5f, b.D + 0.7f, trim, StPlain, MConcrete);
                break;
            }
            case Walls.Bands:
                for (var y = b.Y0 + 9.3f; y < b.Y1 - 4; y += 9.3f) B(b.X, y - 0.3f, b.Z, b.W + 0.9f, 0.6f, b.D + 0.9f, trim);
                break;
            case Walls.GlassCorner:
                B(b.X - side * (b.W / 2 - 1.5f), b.Y0, b.Z + b.D / 2 - 1.5f, 3.6f, high + 1.2f, 3.6f, Palette.Glass(H(4)).Lerp(GlassDark, 0.35f), StCurtain, MConcrete);
                break;
        }
    }

    /// <summary>Something green on a roof that other blocks rise from or stand next to.</summary>
    private void Terrace(Block b, List<Block> all)
    {
        if (b.W < 6 || b.D < 6) return;
        var k = 230 + (int)(b.Y1 * 7) % 40;
        // along the edge that no other block stands on
        foreach (var (x, z, w, d) in new[] { (b.X, b.Z + b.D / 2 - 0.9f, b.W - 1.4f, 0.9f), (b.X + b.W / 2 - 0.9f, b.Z, 0.9f, b.D - 1.4f), (b.X - b.W / 2 + 0.9f, b.Z, 0.9f, b.D - 1.4f) })
        {
            if (all.Exists(o => o.Y1 > b.Y1 + 0.5f && Math.Abs(o.X - x) < (o.W + w) / 2 && Math.Abs(o.Z - z) < (o.D + d) / 2)) continue;
            Hedge(x, z, w, d, 0.9f, b.Y1);
            if (w > d) Tree(x + w * 0.3f, z - 0.6f, 0.45f, k, b.Y1);
        }
    }

    private void Top(int kind, Block b, Color wall, Color trim, Color accent, int side)
    {
        float y = b.Y1, w = b.W, d = b.D, small = Math.Min(w, d);
        switch (kind)
        {
            case 1:   // plant room under a cap that reaches over
                B(b.X, y, b.Z, w * 0.72f, 3.2f, d * 0.72f, Dark, StPlain, MCorr);
                B(b.X, y + 3.2f, b.Z, w + 0.8f, 0.5f, d + 0.8f, wall.Lerp(Dark, 0.55f));
                y += 3.7f;
                break;
            case 2:   // one slope
                Roof(Part.Shed, true, b.X, y, b.Z, w, small * 0.5f, d, Palette.Roof(H(2)), side > 0 ? 0 : Mathf.Pi, wall);
                return;
            case 3:   // a pointed roof on a narrower storey
                B(b.X, y, b.Z, w * 0.8f, 3.4f, d * 0.8f, wall, StPunched, MPlaster);
                Cornice(b.X, y + 3.6f, b.Z, w * 0.8f, d * 0.8f, trim);
                Roof(Part.Pyramid, true, b.X, y + 3.4f, b.Z, w * 0.82f, small * Mix(33, 0.45f, 1.1f), d * 0.82f, Palette.Roof(H(2)));
                return;
            case 4:   // an open frame
            {
                var up = Mix(33, 3.6f, 6.4f);
                foreach (var sx in new[] { -1, 1 })
                    foreach (var sz in new[] { -1, 1 }) B(b.X + sx * (w / 2 - 0.35f), y, b.Z + sz * (d / 2 - 0.35f), 0.7f, up, 0.7f, trim, StPlain, MConcrete);
                foreach (var s in new[] { -1, 1 })
                {
                    B(b.X, y + up, b.Z + s * (d / 2 - 0.35f), w, 0.7f, 0.7f, trim);
                    B(b.X + s * (w / 2 - 0.35f), y + up, b.Z, 0.7f, 0.7f, d - 1.4f, trim);
                }
                B(b.X, y, b.Z, w * 0.5f, 2.8f, d * 0.5f, Dark, StPlain, MCorr);
                y += up;
                break;
            }
            case 5:   // a garden with a pergola
                Hedge(b.X, b.Z + d / 2 - 0.8f, w - 1.2f, 0.8f, 1, y);
                Hedge(b.X, b.Z - d / 2 + 0.8f, w - 1.2f, 0.8f, 1, y);
                Tree(b.X - w * 0.28f, b.Z + d * 0.2f, 0.7f, 270, y);
                Tree(b.X + w * 0.3f, b.Z - d * 0.22f, 0.6f, 276, y);
                B(b.X + side * w * 0.18f, y, b.Z - d * 0.1f, w * 0.42f, 3, d * 0.42f, trim, StPunched, MPlaster);
                B(b.X + side * w * 0.18f, y + 3, b.Z - d * 0.1f, w * 0.62f, 0.35f, d * 0.62f, accent.Lerp(Dark, 0.3f));
                return;
            case 6:   // two steps and a lantern
                B(b.X, y, b.Z, w * 0.7f, 4.2f, d * 0.7f, wall, StPunched, MPlaster);
                B(b.X, y + 4.2f, b.Z, w * 0.42f, 3.6f, d * 0.42f, trim, StPunched, MPlaster);
                Roof(Part.Pyramid, true, b.X, y + 7.8f, b.Z, w * 0.46f, 3.6f, d * 0.46f, Palette.Roof(H(2)));
                Cyl(true, b.X, y + 10.8f, b.Z, 0.12f, 4, Steel);
                return;
            default:
                RoofKit(b.X, y, b.Z, w, d, 3, 200);
                break;
        }
        if (y > 66) Beacon(b.X + side * w * 0.3f, y, b.Z - d * 0.3f, 2.4f);
    }
}
