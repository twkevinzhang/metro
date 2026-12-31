using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using static OpenCity.Game.ModelShaders;

namespace OpenCity.Game;

/// <summary>The two landmarks: the central park (120 m) and the convention center (96 m).</summary>
public static partial class Models
{
    /// <summary>A broadleaf with one crown and few faces, for woods.</summary>
    private static void WoodTree(float x, float z, float s, uint? leaf = null)
    {
        var green = C(leaf ?? Greens[_r.Next(Greens.Length)], Leaf);
        _k.Tube(V(x, 0, z), V(x, 2.6f * s, z), 0.32f * s, 4, Trunk, 0.22f * s, caps: false);
        _k.Lathe(V(x, 0, z), Sc([(0.6f, 1.8f), (2.5f, 3.2f), (2.2f, 5.4f), (0f, 7.2f)], s), 7, Mul(green, R(0.88f, 1.12f)), phase: R(0, 6.28f), sx: R(0.88f, 1.15f), sz: R(0.88f, 1.15f));
    }

    private static void CentralPark()
    {
        const float half = 59.6f, wall = 58.6f;
        Lot(half, Lawn, C(0xa9a294, Concrete));
        Color gravel = C(0xe0cc9c, Dirt), stone = C(0xb9ac93, Concrete), terra = C(0xd6a07c, Concrete);
        var lake = V(-19, 0, -21);
        var boats = new Vector2(-49.8f, -21);
        float LakeR(float a) => 21f + 3.6f * Mathf.Sin(2 * a + 0.6f) + 2.2f * Mathf.Sin(3 * a + 1.9f) + 1.1f * Mathf.Sin(5 * a);
        Vector2 Shore(float a, float off) => new(lake.X + Mathf.Cos(a) * (LakeR(a) + off), lake.Z + Mathf.Sin(a) * (LakeR(a) + off));

        // --- paths: round the lake, round the great lawn, the avenue, and one to every side
        var paths = new List<Vector2[]>();
        void Path(float wide, params Vector2[] at)
        {
            paths.Add(at);
            _k.Strip(at, wide, 0.07f, gravel);
        }
        Vector2[] Ring(int n, Func<float, Vector2> at) => [.. Enumerable.Range(0, n + 1).Select(i => at(Mathf.Tau * (i % n) / n))];
        // the great lawn, mown in stripes
        var (gx, gz, grx, grz) = (31f, 12f, 18.5f, 25f);
        for (var i = 0; i < 10; i++)
        {
            float x0 = -1 + i * 0.2f, x1 = x0 + 0.2f, z0 = Mathf.Sqrt(1 - x0 * x0), z1 = Mathf.Sqrt(Mathf.Max(0, 1 - x1 * x1));
            var tone = i % 2 == 0 ? LawnLight : Mul(LawnLight, 0.9f);
            _k.Quad(V(gx + x0 * grx, 0.055f, gz - z0 * grz), V(gx + x1 * grx, 0.055f, gz - z1 * grz), V(gx + x1 * grx, 0.055f, gz + z1 * grz), V(gx + x0 * grx, 0.055f, gz + z0 * grz), Up, tone);
        }
        Path(3f, Ring(36, a => new(gx + Mathf.Cos(a) * (grx + 2.4f), gz + Mathf.Sin(a) * (grz + 2.4f))));
        Path(3f, Ring(44, a => Shore(a, 4.2f)));
        Path(2.4f, new(-59.4f, 0), new(-50, 3), new(-40, 6), new(-31, 10), new(-22, 14), new(-10, 16), new(0, 17));
        Path(2.4f, new(0, -59.4f), new(4, -50), new(10, -40), new(17, -30), new(24, -21), new(28, -15));
        Path(2.4f, new(59.4f, 0), new(54, 3), new(51, 6));
        Path(2.2f, new(8, -42), new(24, -46), new(40, -44), new(50, -34), new(52, -20), new(47, -8));
        Path(2.2f, new(-31, 10), new(-38, 20), new(-44, 32), new(-38, 44), new(-26, 49), new(-12, 47), new(-3.5f, 44));
        Path(2.2f, new(-22, 14), new(-24, 24), new(-22, 36), new(-26, 49));

        // --- the avenue and the round square with its fountain
        Rect(-5.5f, 22, 5.5f, half, 0.08f, terra);
        Rect(-3.6f, 22, 3.6f, half, 0.09f, Paver);
        _k.Disc(V(0, 0.085f, 14), 11.5f, 40, terra);
        for (var i = 0; i < 16; i++) _k.Arc(V(0, 0.095f, 14), 5.4f, 9.6f, Mathf.Tau * i / 16, Mathf.Tau * (i + 1) / 16, 3, i % 2 == 0 ? Paver : C(0xefe5cf, Concrete));
        Fountain(0, 14, 4.2f);
        _g.Fan(V(0, 0.15f, 14), 13, 20, new Color(0.45f, 0.55f, 0.62f), Colors.Black);

        // --- the lake: sand, water, an island with a pavilion, lilies, reeds, rowing boats
        _k.Blob(lake + Up * 0.075f, a => LakeR(a) + 1.3f, 60, Sand);
        _k.Blob(lake + Up * 0.11f, LakeR, 60, C(0x3f93b8, Water));
        _k.Blob(lake + Up * 0.125f, a => LakeR(a) * 0.62f, 40, C(0x3a8aad, Water));
        var isle = lake + V(-3, 0, -3);
        _k.Lathe(isle, [(6.4f, 0.05f), (6f, 0.35f), (5.2f, 0.7f), (2.6f, 1f), (0f, 1.05f)], 18, Lawn, [Sand, Lawn, Lawn, Lawn], sx: 1.15f, sz: 0.9f);
        var pavilion = _k.Mark();
        Gazebo(0, 0);
        _k.Place(pavilion, isle + Up * 0.95f);
        foreach (var (x, z, s) in new[] { (-4.6f, -1.6f, 0.7f), (-3.6f, 2.4f, 0.6f), (4.4f, -2.4f, 0.7f) }) Tree(isle.X + x, isle.Z + z, s, 3);
        for (var i = 0; i < 26; i++)
        {
            float a = R(0, 6.28f), d = R(0.72f, 0.94f) * LakeR(a);
            _k.Disc(lake + V(Mathf.Cos(a) * d, 0.14f, Mathf.Sin(a) * d), R(0.4f, 0.75f), 7, C(0x4f9a4a, Leaf));
        }
        for (var i = 0; i < 26; i++)
        {
            float a = (i < 13 ? 2.4f : 4.6f) + i % 13 * 0.07f, d = LakeR(a) - 0.5f;
            var q = lake + V(Mathf.Cos(a) * d, 0.1f, Mathf.Sin(a) * d);
            _k.Tube(q, q + V(R(-0.15f, 0.15f), R(1.2f, 2f), R(-0.15f, 0.15f)), 0.07f, 4, C(0x6a8f3a, Leaf), 0.02f, false);
        }
        foreach (var (x, z, yaw, paint) in new[] { (9f, 7f, 30f, 0xf2b61eu), (-12f, 9f, 140f, 0xe8455au), (11f, -8f, 80f, 0x2f8fd0u), (2f, 13f, 200f, 0xfafafau), (-15f, -4f, 60f, 0x3fae5au) }) PedalBoat(lake.X + x, lake.Z + z, yaw, paint);
        // the boathouse on the west shore, with a landing stage over the path
        var house = _k.Mark();
        Box(-6, 0, -3.4f, 6, 4, 3.4f, C(0xf1e6cf));
        Wins(-6, -3.4f, 6, 3.4f, 1.1f, 1.5f, 1.8f, 2.6f, 15, White, 0.8f);
        _k.HipRoof(-7, -4.4f, 7, 4.4f, 4, 2.6f, C(0x3f7d6b, Roof));
        Box(-7, 0.3f, -12.4f, 7, 0.55f, -3.4f, Wood);
        for (var i = 0; i < 4; i++) Box(-5.4f + i * 3.6f - 0.7f, 0.3f, -16.5f, -5.4f + i * 3.6f + 0.7f, 0.5f, -12.4f, Wood);
        _k.Place(house, V(boats.X, 0, boats.Y), -90);
        // a long bow bridge over the narrow end
        var (from, to) = (Shore(-0.62f, 2.4f), Shore(0.42f, 2.4f));
        Vector3 Bow(float t) => V(Mathf.Lerp(from.X, to.X, t), 0.4f + Mathf.Sin(Mathf.Pi * t) * 2.6f, Mathf.Lerp(from.Y, to.Y, t));
        var across = (to - from).Normalized();
        var rim = V(-across.Y, 0, across.X) * 1.45f;
        for (var i = 0; i < 12; i++)
        {
            Vector3 p = Bow(i / 12f), q = Bow((i + 1) / 12f);
            _k.Beam(p, q, 3.1f, 0.35f, C(0xe9e2d2, Concrete));
            foreach (var s in new[] { -1, 1 })
            {
                _k.Beam(p + rim * s + Up, q + rim * s + Up, 0.14f, 0.14f, White);
                _k.Beam(p + rim * s, p + rim * s + Up, 0.12f, 0.12f, White);
            }
        }

        // --- the woods: thick along the edge, thinner inside; never on water, a path or the lawns
        float Off(Vector2 at)
        {
            var least = float.MaxValue;
            foreach (var path in paths)
                for (var i = 0; i + 1 < path.Length; i++) least = Mathf.Min(least, Geometry2D.GetClosestPointToSegment(at, path[i], path[i + 1]).DistanceTo(at));
            return least;
        }
        bool Free(Vector2 at)
        {
            if (Mathf.Abs(at.X) < 9.5f && at.Y > 0 || at.DistanceTo(new(0, 14)) < 15) return false;
            float lx = at.X - lake.X, lz = at.Y - lake.Z, ex = (at.X - gx) / (grx + 5), ez = (at.Y - gz) / (grz + 5);
            if (Mathf.Sqrt(lx * lx + lz * lz) < LakeR(Mathf.Atan2(lz, lx)) + 7 || ex * ex + ez * ez < 1) return false;
            return at.DistanceTo(boats) > 10 && at.DistanceTo(new(-33, 34)) > 8.5f && Off(at) > 3;
        }
        var trees = new List<Vector2>();
        for (var i = 0; i < 1500 && trees.Count < 210; i++)
        {
            var at = new Vector2(R(-56.5f, 56.5f), R(-56.5f, 56.5f));
            var edge = Mathf.Max(Mathf.Abs(at.X), Mathf.Abs(at.Y));
            if (!Free(at) || edge < 44 && R(0, 1) < 0.45f || trees.Exists(t => t.DistanceTo(at) < (edge > 46 ? 4.2f : 5.2f))) continue;
            trees.Add(at);
            var kind = R(0, 1);
            if (kind < 0.12f) Tree(at.X, at.Y, R(0.95f, 1.3f), 1);
            else WoodTree(at.X, at.Y, R(0.95f, 1.45f), kind > 0.93f ? 0xc9a13au : kind > 0.86f ? 0xb9cf5au : null);
        }
        // the avenue is lined on both sides, blossom next to the square
        for (var i = 0; i < 6; i++)
            foreach (var s in new[] { -1, 1 }) Tree(s * 7.4f, 27.5f + i * 5.6f, 1.15f, i == 0 ? 3 : 0);
        for (var i = 0; i < 8; i++)
        {
            var a = Mathf.Tau * (i + 0.5f) / 8;
            if (Mathf.Sin(a) < 0.8f) Tree(Mathf.Cos(a) * 13.4f, 14 + Mathf.Sin(a) * 13.4f, 0.85f, 3);
        }

        // --- a rose garden in the south-west
        _k.Disc(V(-33, 0.075f, 34), 7.6f, 26, gravel);
        FlowerBed(-33, 34, 2f, [0xe8455a, 0xf08ab0, 0xfafafa]);
        for (var i = 0; i < 6; i++)
        {
            var a = Mathf.Tau * i / 6;
            FlowerBed(-33 + Mathf.Cos(a) * 5.2f, 34 + Mathf.Sin(a) * 5.2f, 1.3f, Blooms);
        }
        foreach (var s in new[] { -1, 1 })
            for (var i = 0; i < 3; i++) FlowerBed(s * 4.6f, 31 + i * 9.4f, 0.8f, [0xf2c230, 0xe9762b, 0xfafafa], 1, 2.4f);
        PicnicTable(24, 2, 20);
        PicnicTable(37, 24, -40);
        PicnicTable(30, 30, 70);

        // --- lamps along every path, benches between them
        var lamps = new List<Vector2>();
        foreach (var path in paths)
        {
            var walked = 6f;
            for (var i = 0; i + 1 < path.Length; i++)
            {
                var (a, b) = (path[i], path[i + 1]);
                var along = (b - a).Normalized();
                var side = new Vector2(-along.Y, along.X);
                for (walked += a.DistanceTo(b); walked >= 12; walked -= 12)
                {
                    var at = b - along * (walked - 12);
                    var post = at + side * 2.1f;
                    if (lamps.Exists(l => l.DistanceTo(post) < 8) || Mathf.Max(Mathf.Abs(post.X), Mathf.Abs(post.Y)) > 57) continue;
                    lamps.Add(post);
                    GlobeLamp(post.X, post.Y, 3.8f);
                    if (lamps.Count % 2 == 0) Bench(at.X - side.X * 2.2f, at.Y - side.Y * 2.2f, Mathf.RadToDeg(Mathf.Atan2(side.X, side.Y)));
                }
            }
        }
        for (var i = 0; i < 4; i++)
            foreach (var s in new[] { -1, 1 })
            {
                GlobeLamp(s * 5.9f, 30.3f + i * 8, 4.4f);
                Bench(s * 5.4f, 34.4f + i * 8, s * -90);
            }

        // --- a low stone wall all round, open at the avenue
        foreach (var (x0, z0, x1, z1) in new[] { (-wall, -wall, wall, -wall), (-wall, -wall, -wall, wall), (wall, -wall, wall, wall), (-wall, wall, -6.4f, wall), (6.4f, wall, wall, wall) })
        {
            Box(x0 - 0.3f, 0, z0 - 0.3f, x1 + 0.3f, 1f, z1 + 0.3f, stone);
            Box(x0 - 0.42f, 1f, z0 - 0.42f, x1 + 0.42f, 1.18f, z1 + 0.42f, C(0xd8cdb6, Concrete));
        }
        foreach (var s in new[] { -1, 1 })
        {
            Box(s * 7 - 1f, 0, wall - 1f, s * 7 + 1f, 4.6f, wall + 0.9f, stone);
            Box(s * 7 - 1.2f, 4.6f, wall - 1.2f, s * 7 + 1.2f, 5f, wall + 1.1f, White);
            _k.Sphere(V(s * 7, 5.7f, wall), 0.7f, 10, 6, LampWarm);
            _g.Fan(V(s * 7, 0.15f, wall - 2), 9, 14, new Color(0.62f, 0.48f, 0.28f), Colors.Black);
        }
    }

    // ---------------------------------------------------------------- convention center

    /// <summary>Where the front of the halls stands, and how far the square before it runs.</summary>
    internal const float FairFront = 19, FairSquare = 47;

    private static void ConventionCenter()
    {
        Lot(47.6f, C(0xcfc6b4, Concrete), Conc);
        Color shell = C(0xe9edef, Gloss), rib = C(0xc9d0d4, Metal), glass = C(0x7fc0dc, Curtain), dark = C(0x59636b, Metal), band = C(0x2b6fb3, Gloss);
        // --- three halls side by side, each under a roof of its own; the middle one stands taller and further out
        var halls = new[] { (X0: -44f, X1: -15.5f, Wall: 10f, Rise: 6.5f, Front: FairFront), (X0: 15.5f, X1: 44f, Wall: 10f, Rise: 6.5f, Front: FairFront), (X0: -15.5f, X1: 15.5f, Wall: 13f, Rise: 10f, Front: FairFront + 7) };
        const float back = -39;
        foreach (var (x0, x1, high, rise, front) in halls)
        {
            Box(x0, 0, back, x1, high, front - 0.6f, C(0xdfe3e4, Metal));
            // the whole front is glass, up into the curve of the roof
            Box(x0 + 0.5f, 0.3f, front - 0.6f, x1 - 0.5f, high, front, glass);
            _k.Vault(x0, back - 1, x1, front + 0.05f, high, rise, 22, shell, alongZ: true, ends: glass);
            var (mid, span) = ((x0 + x1) / 2, x1 - x0);
            Vector3 On(float t, float z, float off) => V(mid - Mathf.Cos(Mathf.Pi * t) * (span / 2 + off), high + Mathf.Sin(Mathf.Pi * t) * (rise + off), z);
            // ribs over the roof, the first and last of them thick
            for (var z = back - 1; z <= front + 0.1f; z += (front - back + 1) / 7f)
            {
                var end = z < back || z > front - 1;
                for (var i = 0; i < 14; i++) _k.Beam(On(i / 14f, z, 0.1f), On((i + 1) / 14f, z, 0.1f), end ? 1.1f : 0.45f, end ? 0.9f : 0.4f, end ? White : rib);
            }
            // a strip of skylight along the ridge
            Box(mid - 1.6f, high + rise - 0.1f, back + 3, mid + 1.6f, high + rise + 0.5f, front - 3, C(0x9fd4e8, Curtain));
            // mullions that follow the curve
            for (var x = x0 + 3.5f; x < x1 - 2; x += 3.5f)
            {
                var u = (x - mid) / (span / 2);
                Box(x - 0.09f, 0, front, x + 0.09f, high + rise * Mathf.Sqrt(Mathf.Max(0, 1 - u * u)) - 0.2f, front + 0.28f, White);
            }
            Box(x0, high - 0.35f, front, x1, high + 0.35f, front + 0.32f, White);
        }
        // side windows of the outer halls and the plant on the low roofs at the back
        foreach (var s in new[] { -1, 1 })
        {
            Box(s * 44, 3.2f, -34, s * 44.15f, 8.6f, 14, glass);
            for (var i = 0; i < 7; i++) Box(s * 44 - 0.3f, 0, -36 + i * 8.4f - 0.35f, s * 44 + 0.7f, 10.2f, -36 + i * 8.4f + 0.35f, White);
        }
        Box(-40, 0, -46.4f, 40, 6, back, C(0xb9c0c4, Metal));
        Box(-40.2f, 5.6f, -46.6f, 40.2f, 6.2f, back, dark);
        for (var i = 0; i < 10; i++) AcUnit(-34 + i * 7.6f, -42.6f, 6.2f, i % 2 * 90);
        for (var i = 0; i < 9; i++)
        {
            Box(-37 + i * 8.4f, 0.9f, -46.55f, -32.6f + i * 8.4f, 4.6f, -46.4f, C(0x8d969c, Metal));
            Box(-37.3f + i * 8.4f, 4.6f, -47.2f, -32.3f + i * 8.4f, 4.9f, -46.4f, Yellow, bottom: true);
        }

        // --- the entrance: a broad canopy on slanted masts, the name over it, doors behind
        const float gate = FairFront + 7;
        Box(-19, 6.2f, gate, 19, 6.9f, gate + 9, White, bottom: true);
        Box(-18.6f, 6.1f, gate + 0.6f, 18.6f, 6.2f, gate + 8.6f, LampCool, bottom: true);
        Box(-9, 7.2f, gate + 8.1f, 9, 9.4f, gate + 8.5f, C(0x1f6fd0, Sign));
        for (var i = 0; i < 6; i++) Box(-7.7f + i * 2.7f, 7.75f, gate + 8.5f, -5.9f + i * 2.7f, 8.85f, gate + 8.62f, C(0xffffff, Sign));
        for (var i = 0; i < 5; i++)
        {
            var x = -16.4f + i * 8.2f;
            _k.Tube(V(x - 1.4f, 0, gate + 6.2f), V(x, 6.2f, gate + 7.4f), 0.24f, 8, White);
            _k.Tube(V(x + 1.4f, 0, gate + 6.2f), V(x, 6.2f, gate + 7.4f), 0.24f, 8, White);
        }
        for (var i = 0; i < 6; i++) Box(-14 + i * 4.9f, 0.3f, gate + 0.3f, -10.4f + i * 4.9f, 3.3f, gate + 0.42f, new Color(1, 0.1f, 0, Alpha(Glass)));
        Box(-15, 3.3f, gate + 0.3f, 15, 3.7f, gate + 0.6f, band);

        // --- the square: paving, planters with trees, lamps, and light thrown up the glass
        Rect(-46, FairFront + 0.5f, 46, 46.6f, 0.06f, C(0xd9cfba, Concrete));
        for (var i = 0; i < 12; i++) Rect(-46 + i * 8, FairFront + 0.5f, -45.4f + i * 8, 46.6f, 0.075f, C(0xb4a88f, Concrete));
        for (var i = 0; i < 3; i++) Rect(-46, 27 + i * 8, 46, 27.6f + i * 8, 0.075f, C(0xb4a88f, Concrete));
        // where cars set people down: the drive from the street runs into it
        Rect(-45, 35, 45, 38.8f, 0.09f, C(0x44474c, ModelShaders.Asphalt));
        for (var i = 0; i < 15; i++) Rect(-43.6f + i * 6, 36.8f, -40.8f + i * 6, 37, 0.1f, White);
        foreach (var s in new[] { -1, 1 })
        {
            for (var i = 0; i < 3; i++)
            {
                var (x, z) = (s * (25f + i * 8), 30.5f);
                Box(x - 2.4f, 0, z - 2.4f, x + 2.4f, 0.75f, z + 2.4f, C(0xe6e1d5, Concrete));
                Rect(x - 2.1f, z - 2.1f, x + 2.1f, z + 2.1f, 0.78f, Soil);
                Tree(x, z, 1.05f, 0);
                Bench(x, z + 3.1f, 0);
                StreetLamp(x + s * 4, 40, s > 0 ? 180 : 0, 7, cool: true);
            }
            _k.Tube(V(s * 21.5f, 0, 42.5f), V(s * 21.5f, 14, 42.5f), 0.3f, 6, dark);
            Box(s * 21.5f - 1.5f, 3.4f, 42.1f, s * 21.5f + 1.5f, 13.4f, 42.9f, C(0x1f6fd0, Sign));
            Box(s * 21.5f - 1.1f, 8.6f, 42.05f, s * 21.5f + 1.1f, 12.8f, 42.95f, C(0xffc940, Sign));
            Box(s * 21.5f - 1.1f, 4f, 42.05f, s * 21.5f + 1.1f, 7.8f, 42.95f, C(0xf4f7fa, Sign));
        }
        foreach (var x in new[] { -37f, -29f, -21.5f, -10f, 0f, 10f, 21.5f, 29f, 37f }) _g.Fan(V(x, 0.15f, (Mathf.Abs(x) < 15 ? gate : FairFront) + 3), 8, 14, new Color(0.45f, 0.56f, 0.68f), Colors.Black);
    }

    private static ArrayMesh? _fairFlags;

    /// <summary>What the convention center puts out on the days of a fair, in the model's own space: banners on the halls and flags along the street.</summary>
    public static ArrayMesh FairFlags()
    {
        if (_fairFlags is not null) return _fairFlags;
        (_k, _g) = (new MeshKit(), new MeshKit());
        uint[] cloth = [0xe8455a, 0xf2b61e, 0x2f8fd0, 0x3fae5a, 0x8f6fd6];
        for (var i = 0; i < 12; i++)
        {
            var x = -38.5f + i * 7f;
            var paint = cloth[i % cloth.Length];
            _k.Tube(V(x, 0, 45), V(x, 11, 45), 0.12f, 6, C(0xe6e9ea, Metal), 0.07f);
            // it hangs from an arm and bellies a little in the wind
            _k.Beam(V(x, 10.6f, 45), V(x + 2.4f, 10.6f, 45), 0.09f, 0.09f, C(0xe6e9ea, Metal));
            for (var j = 0; j < 4; j++)
            {
                float y1 = 10.4f - j * 1.5f, y0 = y1 - 1.5f, b1 = Mathf.Sin(j * 0.9f) * 0.3f, b0 = Mathf.Sin((j + 1) * 0.9f) * 0.3f;
                foreach (var toward in new[] { Vector3.Back, Vector3.Forward })
                    _k.QuadAuto(V(x + 0.2f, y1, 45 + b1), V(x + 2.3f, y1, 45 + b1), V(x + 2.3f, y0, 45 + b0), V(x + 0.2f, y0, 45 + b0), toward, C(j == 1 ? 0xfafafau : paint, Paint));
            }
        }
        foreach (var s in new[] { -1, 1 })
            for (var i = 0; i < 3; i++)
            {
                var x = s * (21.5f + i * 8);
                Box(x - 1.7f, 1.6f, FairFront + 0.3f, x + 1.7f, 9.4f, FairFront + 0.4f, C(cloth[i + (s > 0 ? 2 : 0)]));
                Box(x - 1.7f, 6.2f, FairFront + 0.4f, x + 1.7f, 7.4f, FairFront + 0.44f, White);
            }
        var mesh = new ArrayMesh();
        _k.AppendSurface(mesh, KitMaterial());
        return _fairFlags = mesh;
    }
}
