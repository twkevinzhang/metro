using System;
using Godot;
using static OpenCity.Game.ModelShaders;

namespace OpenCity.Game;

/// <summary>The night market and the wholesale market: the place itself, and what is on it at its hours and outside them.</summary>
public static partial class Models
{
    /// <summary>The lanes of the night market run from the street to the back, this far to either side of the middle one; stalls line them from end to end.</summary>
    internal const float NightLane = 17, NightEnd = 29;
    private const float StallStep = 4.8f;
    /// <summary>The two sheds of the wholesale market, by where their platforms begin and end from the back to the street.</summary>
    internal static readonly (float Back, float Front)[] Sheds = [(-36, -20), (2, 18)];
    private const float ShedEnd = 38, Platform = 1.1f;
    internal const float PlatformTop = Platform;

    // ---------------------------------------------------------------- night market

    /// <summary>Where the stalls stand and which way they face, the row next to the middle lane first.</summary>
    private static readonly (float X, float Yaw)[] StallRows = [(-5.6f, 90), (5.6f, -90), (-11.2f, -90), (11.2f, 90), (-22.8f, 90), (22.8f, -90)];

    private static void EachStall(Action<int, float, float, float> draw)
    {
        var n = 0;
        foreach (var (x, yaw) in StallRows)
            for (var z = -NightEnd + 1; z <= NightEnd; z += StallStep) draw(n++, x, z, yaw);
    }

    private static void NightMarket()
    {
        Lot(47.6f, C(0x8c8880, Asphalt), Conc);
        // the lanes, of lighter stone, and one across at each end
        foreach (var x in new[] { -NightLane, 0, NightLane }) Rect(x - 3.4f, -36, x + 3.4f, 36, 0.06f, Paver);
        foreach (var z in new[] { -33f, 33 }) Rect(-30, z - 2.6f, 30, z + 2.6f, 0.07f, Paver);
        // poles the lights hang from
        foreach (var x in new[] { -25.6f, -8.4f, 8.4f, 25.6f })
            for (var z = -28f; z <= 28; z += 14)
            {
                _k.Tube(V(x, 0, z), V(x, 6.6f, z), 0.14f, 6, DarkSteel, 0.09f);
                _k.Tube(V(x, 0, z), V(x, 0.5f, z), 0.3f, 6, Conc);
            }
        // the gate: two red pillars and a board between them that carries the lights
        Color red = C(0xb5322b), gold = C(0xe2ab3a, Gloss);
        foreach (var s in new[] { -1, 1 })
        {
            var x = s * 6.2f;
            Box(x - 0.75f, 0, 35, x + 0.75f, 7.6f, 36.5f, red);
            Box(x - 0.95f, 0, 34.8f, x + 0.95f, 0.9f, 36.7f, Conc);
            Box(x - 0.95f, 7.1f, 34.8f, x + 0.95f, 7.6f, 36.7f, gold);
            foreach (var n in new[] { 34.5f, 37 }) _k.Sphere(V(x, 5.4f, n), 0.62f, 8, 6, C(0xff5a3c, Lamp), 1.15f);
        }
        Box(-7.6f, 7.6f, 35.1f, 7.6f, 9.6f, 36.4f, red, bottom: true);
        Box(-8.2f, 9.6f, 34.7f, 8.2f, 10, 36.8f, gold, bottom: true);
        Box(-6, 7.95f, 36.4f, 6, 9.25f, 36.55f, C(0xffd277, Sign));
        for (var i = 0; i < 4; i++) Box(-4.9f + i * 2.6f, 8.15f, 36.55f, -3 + i * 2.6f, 9.05f, 36.62f, C(0xc2301f, Sign));
        // tables under the trees at the back, and along both sides
        for (var i = 0; i < 7; i++) PicnicTable(-30 + i * 10, -41, 0);
        for (var i = 0; i < 5; i++)
            foreach (var s in new[] { -1, 1 }) PicnicTable(s * 32, -24 + i * 12, 90);
        foreach (var s in new[] { -1, 1 })
        {
            for (var i = 0; i < 7; i++) Tree(s * 42.5f, -40 + i * 13, 1, i % 3);
            for (var i = 0; i < 3; i++) Tree(s * (16 + i * 9), 42.5f, 0.85f, 1);
            GlobeLamp(s * 37, -36);
            GlobeLamp(s * 37, 0);
            GlobeLamp(s * 37, 36);
        }
        // taps, toilets and bins
        Box(-46, 0, -46, -37.5f, 3.4f, -39.5f, C(0xd9d2c2, Concrete));
        Box(-46.4f, 3.4f, -46.4f, -37.1f, 3.8f, -39.1f, C(0x7a4a3a, Roof));
        foreach (var x in new[] { -45f, -40.4f }) Pane4(V(x, 0.1f, -39.45f), Vector3.Right, Vector3.Back, 1.4f, 2.3f, C(0x3a6b8c));
        for (var i = 0; i < 4; i++) Box(36.5f + i * 1.6f, 0, -44.6f, 37.7f + i * 1.6f, 1.3f, -43.4f, C(i % 2 == 0 ? 0x3f7a4au : 0x3a6ea5u));
    }

    /// <summary>The stalls of an evening and the lights over the lanes.</summary>
    private static void NightStalls()
    {
        uint[] body = [0xd8523e, 0x2f7fb8, 0xe0a030, 0x3c9a6a, 0x8a5fb8, 0xd0618a], stripe = [0xe8455a, 0x2f8fd0, 0xf2921e, 0x3fae6a, 0x9a6fd6, 0xe23b3b];
        EachStall((n, x, z, yaw) =>
        {
            var pick = n * 7 % 13;
            Stall(x, z, yaw, body[pick % body.Length], stripe[(pick + n / 5) % stripe.Length]);
            // a paper lantern at every other corner
            if (n % 2 != 0) return;
            var front = Mathf.Sign(Mathf.Sin(Mathf.DegToRad(yaw)));
            _k.Sphere(V(x + front * 2.1f, 2.15f, z + 2.1f), 0.3f, 6, 5, C(pick % 3 == 0 ? 0xffc04du : 0xff5a3cu, Lamp), 1.2f);
        });
        float[] poles = [-25.6f, -8.4f, 8.4f, 25.6f];
        for (var i = 0; i < 5; i++)
        {
            var z = -28 + i * 14;
            for (var j = 0; j < 3; j++) StringLights(V(poles[j], 6.4f, z), V(poles[j + 1], 6.4f, z), 14, 0.9f, i + j);
            if (i == 4) continue;
            // and from corner to corner over the middle lane
            StringLights(V(-8.4f, 6.4f, z), V(8.4f, 6.4f, z + 14), 18, 1.1f, i);
            foreach (var x in new[] { -NightLane, 0, NightLane }) _g.Fan(V(x, 0.14f, z + 7), 8.5f, 14, new Color(0.62f, 0.42f, 0.24f), Colors.Black);
        }
    }

    /// <summary>By day the carts stand folded under their covers.</summary>
    private static void NightCovers()
    {
        uint[] cloth = [0x3d6f9e, 0x5b7f5a, 0x8d8f92, 0x3d6f9e, 0x9a7a52];
        EachStall((n, x, z, yaw) =>
        {
            // some take theirs home
            if (n * 5 % 7 == 0) return;
            var m = _k.Mark();
            var c = C(cloth[n * 3 % cloth.Length]);
            Box(-1.35f, 0.25f, -0.75f, 1.35f, 1.7f, 0.75f, c, bottom: true);
            Box(-1.05f, 1.7f, -0.55f, 1.05f, 2.05f, 0.55f, Mul(c, 1.12f));
            Box(-1.39f, 0.95f, -0.79f, 1.39f, 1.02f, 0.79f, Mul(c, 0.6f));
            foreach (var wx in new[] { -0.9f, 0.9f }) Box(wx - 0.28f, 0, -0.85f, wx + 0.28f, 0.56f, 0.85f, Tyre);
            _k.Place(m, V(x, 0, z), yaw + n * 37 % 9 - 4);
        });
    }

    // ---------------------------------------------------------------- wholesale market

    private static void WholesaleMarket()
    {
        Lot(47.6f, Asph, Conc);
        Color post = C(0x3f7f78, Metal), roof = C(0xd3dadb, Metal), under = C(0xaeb6b8, Metal), edge = C(0xf0bf35, Gloss);
        foreach (var (back, front) in Sheds)
        {
            var mid = (back + front) / 2;
            // a platform as high as the bed of a lorry, with a yellow edge and rubber to back up against
            Box(-ShedEnd, 0, back, ShedEnd, Platform, front, C(0xb0aca2, Concrete));
            foreach (var (z, s) in new[] { (back, -1), (front, 1) })
            {
                Box(-ShedEnd, Platform - 0.02f, z - 0.3f, ShedEnd, Platform + 0.02f, z + 0.02f * s, edge);
                for (var x = -34f; x <= 34; x += 4) Box(x - 1.3f, 0.45f, z, x + 1.3f, 0.85f, z + 0.18f * s, Tyre);
                // bays painted on the yard
                for (var x = -36f; x <= 36; x += 4) Rect(x - 0.07f, z + 0.3f * s, x + 0.07f, z + 8 * s, 0.07f, Line);
            }
            for (var x = -36f; x <= 36; x += 12)
                foreach (var z in new[] { back + 2.4f, front - 2.4f })
                {
                    Box(x - 0.22f, Platform, z - 0.22f, x + 0.22f, 6.2f, z + 0.22f, post);
                    foreach (var s in new[] { -1, 1 }) _k.Beam(V(x, 4.7f, z), V(x + s * 1.9f, 6.2f, z), 0.14f, 0.14f, post);
                }
            // the roof reaches over the lorries on both sides
            Box(-ShedEnd - 1.5f, 6.2f, back - 3.4f, ShedEnd + 1.5f, 6.5f, front + 3.4f, under, bottom: true);
            _k.Vault(-ShedEnd - 1.5f, back - 3.4f, ShedEnd + 1.5f, front + 3.4f, 6.5f, 3.2f, 12, roof, ends: C(0x8fb7b2, Metal));
            for (var x = -33f; x <= 33; x += 11) Box(x - 2.6f, 9.35f, mid - 2.2f, x + 2.6f, 9.85f, mid + 2.2f, C(0x9fd4e8, Curtain));
            for (var x = -38f; x <= 38; x += 9.5f) Box(x - 0.12f, 6.5f, front + 3.35f, x + 0.12f, 6.95f, front + 3.5f, post);
            // offices of the traders down the middle, and pallets for the night to come
            for (var i = 0; i < 5; i++)
            {
                var x = -30 + i * 15;
                Box(x - 2.4f, Platform, mid - 1.5f, x + 2.4f, 4, mid + 1.5f, C(0xe6e2d6));
                foreach (var s in new[] { -1, 1 }) Pane4(V(x - 1.7f, 2, mid + 1.51f * s), Vector3.Right, s * Vector3.Back, 3.4f, 1.2f, Pane(0.4f));
                for (var k = 0; k < 4; k++) Box(x + 5.4f, Platform + k * 0.2f, mid - 0.7f, x + 6.8f, Platform + 0.13f + k * 0.2f, mid + 0.7f, Wood);
            }
        }
        // the name along the front
        var face = Sheds[1].Front + 3.5f;
        Box(-13, 6.7f, face, 13, 9.2f, face + 0.4f, C(0x1d6b63, Sign));
        for (var i = 0; i < 4; i++) Box(-10 + i * 5.4f, 7.2f, face + 0.4f, -6.2f + i * 5.4f, 8.7f, face + 0.5f, C(0xfff2cf, Sign));
        // the house of the market at the side of the yard, and its weighbridge
        Box(31, 0, -15.6f, 45, 7.4f, -2.6f, C(0xe4ddcb));
        Wins(31, -15.6f, 45, -2.6f, 1.3f, 1.5f, 1.5f, 2.6f, 15, White);
        Wins(31, -15.6f, 45, -2.6f, 4.7f, 1.5f, 1.5f, 2.6f, 15, White);
        Parapet(31, -15.6f, 45, -2.6f, 7.4f, 0.7f, 0.3f, C(0x3f7f78, Metal));
        AcUnit(35, -11, 7.4f);
        AcUnit(40.5f, -7, 7.4f, 90);
        Rect(21, -11, 29, -7, 0.09f, C(0x9aa0a6, Metal));
        Box(29.4f, 0, -9.6f, 30, 2.2f, -8.4f, C(0x3f7f78, Metal));
        // round the edge
        foreach (var s in new[] { -1, 1 })
        {
            for (var i = 0; i < 6; i++) Tree(s * 45.2f, -42 + i * 5 + (i > 2 ? 48 : 0), 0.8f, 1);
            StreetLamp(s * 44, 34, s > 0 ? 180 : 0, 8);
            StreetLamp(s * 44, -41, s > 0 ? 180 : 0, 8);
        }
        for (var i = 0; i < 8; i++) Hedge(-44 + i * 5.6f, -45.6f, -39.4f + i * 5.6f, -45.6f);
    }

    private static void MarketLorry(float x, float z, float yaw, int n) =>
        Van(x, z, yaw, C(n % 3 == 0 ? 0xdfe6e4u : 0xf4f2eau), C(n % 4 == 1 ? 0xd9803cu : 0x2f8a7du, Gloss), len: 7.4f, h: 3.2f);

    /// <summary>Before dawn: lamps under the roofs, goods on the platforms and lorries backed up to them.</summary>
    private static void WholesaleNight()
    {
        uint[] goods = [0x5c9a3c, 0xe07a2c, 0xc8352e, 0xe3bf3a, 0x7fae4a, 0xd9d2bd, 0x8a5a86];
        var n = 0;
        foreach (var (back, front) in Sheds)
        {
            foreach (var z in new[] { back - 1.4f, back + 4.2f, front - 4.2f, front + 1.4f })
                for (var x = -33f; x <= 33; x += 11)
                {
                    Box(x - 2, 6.02f, z - 0.16f, x + 2, 6.18f, z + 0.16f, LampCool, bottom: true);
                    _g.Fan(V(x, z > back && z < front ? Platform + 0.06f : 0.14f, z), 6.5f, 12, new Color(0.5f, 0.56f, 0.6f), Colors.Black);
                }
            foreach (var z in new[] { back + 2.2f, back + 4.6f, front - 4.6f, front - 2.2f })
                for (var x = -36f; x <= 36; x += 2.4f)
                {
                    // room to walk between them
                    if (n++ * 11 % 5 == 0 || Mathf.PosMod(x + 36, 12) < 1.2f) continue;
                    var high = 0.6f + n * 7 % 4 * 0.38f;
                    Box(x - 0.8f, Platform, z - 0.75f, x + 0.8f, Platform + 0.14f, z + 0.75f, Wood);
                    Box(x - 0.75f, Platform + 0.14f, z - 0.7f, x + 0.75f, Platform + high, z + 0.7f, n % 3 == 0 ? C(0x3f78a8) : C(0xb98a55));
                    Box(x - 0.66f, Platform + high, z - 0.61f, x + 0.66f, Platform + high + 0.14f, z + 0.61f, C(goods[n * 5 % goods.Length]));
                }
            foreach (var (z, s) in new[] { (back, -1), (front, 1) })
                for (var i = 0; i < 18; i++)
                {
                    var x = -34 + i * 4;
                    // the market's house stands on that side of the yard
                    if (i * 13 % 7 is 0 or 3 || x > 27 && z is > -21 and < 3) continue;
                    MarketLorry(x, z + s * 4.1f, -90 * s, i);
                }
        }
    }

    /// <summary>By day most of the lorries stand in the yard between the sheds.</summary>
    private static void WholesaleDay()
    {
        for (var i = 0; i < 13; i++)
            if (i % 6 != 4) MarketLorry(-34 + i * 4, -9, i % 2 == 0 ? 90 : -90, i);
    }

    // ---------------------------------------------------------------- what the clock changes

    private static readonly ArrayMesh?[] MarketDress = new ArrayMesh?[4];

    /// <summary>What stands on one of the two markets at its hours, or outside them, in the model's own space.</summary>
    public static ArrayMesh DressOf(bool wholesale, bool open)
    {
        ref var mesh = ref MarketDress[(wholesale ? 2 : 0) + (open ? 1 : 0)];
        if (mesh is not null) return mesh;
        (_k, _g, _r) = (new MeshKit(), new MeshKit(), new Random(81));
        Action draw = (wholesale, open) switch { (false, true) => NightStalls, (false, false) => NightCovers, (true, true) => WholesaleNight, _ => WholesaleDay };
        draw();
        mesh = new ArrayMesh();
        _k.AppendSurface(mesh, KitMaterial());
        if (open) _g.AppendSurface(mesh, GlowMaterial());
        return mesh;
    }
}
