using Godot;

namespace OpenCity.Game;

/// <summary>Housing: detached houses and rows, mid-rise flats, residential towers.</summary>
internal sealed partial class ZonedLot
{
    private const float Half = Mathf.Pi / 2;

    // ---------- level 1: houses ----------

    /// <summary>What stands on the land before flats replace it.</summary>
    private Color Houses()
    {
        var wall = Palette.House(H(11));
        var roof = Palette.Roof(H(12));
        var mat = WallMat(13);
        var trim = Chance(14, 0.75f) ? White : Dark;
        var door = Palette.Accent(H(15));
        var g = Chance(16, 0.5f) ? 1f : -1f;      // which side the drive is on
        var kind = N(17, 7);
        float driveX = 99;
        if (kind >= 5) kind = 3;                  // rows are common where land is dear

        switch (kind)
        {
            case 0:   // bungalow with a porch
            {
                float w = Mix(1, 10, 12.5f), d = Mix(2, 7.5f, 8.5f), h = 3.3f, x0 = -g * 1.5f, z0 = -2.5f;
                B(x0, 0, z0, w, h, d, wall, StHouse, mat);
                Roof(Part.Hip, true, x0, h, z0, w + 1.1f, Mix(5, 2.2f, 3f), d + 1.1f, roof);
                D(x0 + w * 0.27f, h, z0 - d * 0.1f, 0.9f, 3.4f, 0.9f, BrickRed, StPlain, MBrick);
                var px = x0 - g * w * 0.15f;
                var fz = z0 + d / 2;
                D(px, 0, fz + 1.2f, 5f, 0.3f, 2.4f, Wood, StPlain, MSiding);
                D(px - 2.3f, 0.3f, fz + 2.2f, 0.18f, 2.2f, 0.18f, trim, StPlain, MPaint);
                D(px + 2.3f, 0.3f, fz + 2.2f, 0.18f, 2.2f, 0.18f, trim, StPlain, MPaint);
                Roof(Part.Shed, false, px, 2.5f, fz + 1.25f, 5.4f, 0.8f, 2.7f, roof.Darkened(0.12f));
                FrontDoor(px, fz, door, 31);
                Slab(px, (fz + 2.4f + 12) / 2, 1.4f, 12 - fz - 2.4f, Paving);
                driveX = g * 8.6f;
                Slab(driveX, 6.5f, 3.2f, 11, Concrete);
                if (Chance(32, 0.7f)) Car(driveX, 5 + R(33) * 2, Half, 34);
                break;
            }
            case 1:   // two storeys, side garage, dormers
            {
                float w = Mix(1, 7.5f, 9), d = 8, h = 6f, x0 = -g * 2.6f, z0 = -2f;
                B(x0, 0, z0, w, h, d, wall, StHouse, mat);
                Roof(Part.Gable, true, x0, h, z0, w + 0.9f, 2.9f, d + 1f, roof, 0, wall);
                foreach (var sx in new[] { -0.24f, 0.24f })
                {
                    var dx = x0 + sx * w;
                    D(dx, h + 0.5f, z0 + d * 0.27f, 1.5f, 1.35f, 1.8f, wall, StPlain, mat);
                    D(dx, h + 0.75f, z0 + d * 0.27f + 0.92f, 1f, 0.85f, 0.06f, GlassDark, StPlain, MPaint);
                    Roof(Part.Gable, false, dx, h + 1.85f, z0 + d * 0.27f - 0.3f, 2.6f, 0.75f, 1.9f, roof, Half, wall);
                }
                D(x0 - g * w * 0.3f, h, z0 - 1.5f, 0.9f, 4.2f, 0.9f, BrickRed, StPlain, MBrick);
                var gx = x0 + g * (w / 2 + 2.5f);
                B(gx, 0, z0 + 0.6f, 5f, 2.9f, 6.6f, wall, StPlain, mat);
                Roof(Part.Shed, true, gx, 2.9f, z0 + 0.6f, 5.4f, 1.1f, 7.2f, roof, 0, wall);
                D(gx, 0, z0 + 3.92f, 3.6f, 2.35f, 0.1f, White, StDoor, MPaint);
                driveX = gx;
                Slab(gx, (z0 + 3.9f + 12) / 2, 4f, 12 - z0 - 3.9f, Concrete);
                if (Chance(32, 0.65f)) Car(gx, 7.5f + R(33), Half, 34);
                FrontDoor(x0 - g * 1f, z0 + d / 2, door, 31);
                Slab(x0 - g * 1f, (z0 + d / 2 + 1.4f + 12) / 2, 1.3f, 12 - z0 - d / 2 - 1.4f, Paving);
                break;
            }
            case 2:   // L-shaped under hip roofs, patio in the nook
            {
                float h = 3.4f, zb = -4.8f;
                B(0, 0, zb, 13, h, 6.6f, wall, StHouse, mat);
                Roof(Part.Hip, true, 0, h, zb, 14, 2.5f, 7.6f, roof);
                B(g * 3.4f, 0, zb + 5.4f, 6.2f, h, 9f, wall, StHouse, mat);
                Roof(Part.Hip, true, g * 3.4f, h, zb + 4.6f, 11.6f, 2.4f, 7.2f, roof, Half);
                D(-g * 4.5f, h, zb - 0.5f, 0.9f, 3.3f, 0.9f, BrickRed, StPlain, MBrick);
                Slab(-g * 3f, zb + 6.3f, 6.2f, 5.6f, Paving, 0.04f);
                D(-g * 3.2f, 0, zb + 6.6f, 1.6f, 0.75f, 1.6f, Wood, StPlain, MSiding);
                D(-g * 4.8f, 0, zb + 6.6f, 0.5f, 0.45f, 1.4f, White, StPlain, MPaint);
                FrontDoor(g * 3.4f, zb + 9.9f, door, 31);
                Slab(g * 3.4f, (zb + 11.3f + 12) / 2, 1.4f, 12 - zb - 11.3f, Paving);
                driveX = -g * 8.6f;
                Slab(driveX, 8f, 3.2f, 8, Concrete);
                if (Chance(32, 0.6f)) Car(driveX, 7.5f, Half, 34);
                break;
            }
            case 3:   // row of three townhouses
            {
                for (var i = -1; i <= 1; i++)
                {
                    var c = Palette.House(H(40 + i));
                    var m = WallMat(44 + i);
                    var h = Mix(48 + i, 6f, 7.4f);
                    var x = i * 6.9f;
                    B(x, 0, -1.5f, 6.9f, h, 9, c, StHouse, m);
                    Roof(Part.Gable, true, x, h, -1.5f, 6.9f, 2.7f, 9.7f, Palette.Roof(H(52 + i / 2)), 0, c);
                    D(x + 3.45f, h - 0.3f, -1.5f, 0.35f, 2.4f, 10f, Stone);
                    D(x - 1.6f, 0, 3.7f, 1.7f, 0.6f, 1.5f, Stone);
                    D(x - 1.6f, 0.6f, 3.04f, 1f, 2.1f, 0.1f, Palette.Accent(H(56 + i)), StPlain, MPaint);
                    if (Chance(60 + i, 0.7f)) D(x - 0.7f, 2.4f, 3.1f, 0.24f, 0.3f, 0.22f, White, StLamp);
                    D(x + 1.5f, 0.9f, 3.35f, 2.6f, 4.6f, 0.9f, c.Lightened(0.12f), StHouse, m);   // bay window
                    Fence(x, 6.2f, 6.5f, 0.1f, trim);
                    if (Chance(64 + i, 0.6f)) Shrub(x + 1.6f, 5f, 0.8f, 66 + i);
                    Hedge(x + 3.45f, -8.6f, 0.5f, 5f, 1.4f);
                    if (Chance(70 + i, 0.6f)) Tree(x, -9f, 0.7f, 72 + i * 5);
                }
                D(-10.35f, 6f, -1.5f, 0.35f, 2.2f, 10f, Stone);
                return Lawn;
            }
            default:  // modern cube house with a carport
            {
                float z0 = -2.5f;
                var accent = Palette.House(H(41));
                B(-g * 1f, 0, z0, 12, 3.2f, 8.5f, White, StRibbon, MPlaster);
                B(g * 1.4f, 3.2f, z0 - 0.6f, 7.4f, 3.1f, 6.4f, accent, StHouse, MSiding);
                D(-g * 4.2f, 3.2f, z0 + 3.9f, 5.2f, 1f, 0.08f, GlassDark, StPlain, MPaint);
                D(-g * 4.2f, 3.2f, z0 + 1.5f, 1.6f, 0.5f, 1.6f, HedgeCol, StPlain, MFlat);
                driveX = g * 8.4f;
                D(driveX, 2.5f, z0 + 2.5f, 4.2f, 0.22f, 6f, Dark, StPlain, MPaint);
                D(driveX + g * 1.8f, 0, z0 + 5.2f, 0.2f, 2.5f, 0.2f, Dark, StPlain, MPaint);
                D(driveX + g * 1.8f, 0, z0 - 0.2f, 0.2f, 2.5f, 0.2f, Dark, StPlain, MPaint);
                Slab(driveX, (z0 + 12) / 2, 3.6f, 12 - z0, Concrete);
                if (Chance(32, 0.75f)) Car(driveX, z0 + 2.5f, Half, 34);
                FrontDoor(-g * 0.5f, z0 + 4.25f, door, 31, 0.15f);
                Slab(-g * 0.5f, (z0 + 5.5f + 12) / 2, 1.6f, 12 - z0 - 5.5f, Paving);
                break;
            }
        }

        // the garden
        if (Chance(80, 0.6f))
        {
            var fc = Chance(81, 0.5f) ? White : Wood;
            Fence(-11.3f, -3f, 0.12f, 17, fc);
            Fence(11.3f, -3f, 0.12f, 17, fc);
            Fence(0, -11.3f, 22.6f, 0.12f, fc);
        }
        else Hedge(0, -11.1f, 21.4f, 0.8f);
        (float x, float z)[] spots = { (-8.8f, -8.8f), (8.8f, -8.8f), (-9.2f, 9f), (9.2f, 9f), (0.5f, -9.6f), (-9.6f, 1.5f), (9.6f, 1.5f) };
        var want = 1 + N(82, 2);
        for (int i = 0, placed = 0; i < spots.Length && placed < want; i++)
        {
            var (x, z) = spots[(i + N(83, 7)) % spots.Length];
            if (z > 0 && Mathf.Abs(x - driveX) < 3.4f) continue;
            Tree(x, z, 0.85f, 90 + i * 6);
            placed++;
        }
        if (Chance(84, 0.5f))
        {
            Shrub(-g * 5.5f, 10.2f, 0.9f, 130);
            Shrub(-g * 3.6f, 10.4f, 0.7f, 131);
        }
        if (Mathf.Abs(driveX) < 20) Bins(driveX + (driveX > 0 ? -2.6f : 2.2f), 2.5f, 135);
        return Lawn;
    }

    // ---------- level 2: mid-rise flats ----------

    private Color Flats()
    {
        var floors = 4 + N(3, 4);
        var h = floors * 3.1f;
        var wall = Palette.Tower(H(11));
        var wall2 = Palette.House(H(12));
        var mat = R(13) < 0.5f ? MBrick : MPlaster;
        var trim = Chance(14, 0.7f) ? Stone : White;
        var accent = Palette.Accent(H(15));
        var roof = Palette.Roof(H(16));

        switch (N(17, 5))
        {
            case 0:   // slab with balcony stacks and a stair tower behind
            {
                const float w = 19, d = 11, z0 = -2.5f, gf = 3.4f;
                B(0, 0, z0, w + 0.4f, gf, d + 0.4f, trim, StPunched, MConcrete);
                B(0, gf, z0, w, h, d, wall, StFlats, mat);
                Cornice(0, gf + h, z0, w, d, trim);
                B(-3.5f, 0, z0 - d / 2 - 1f, 3.6f, gf + h + 2.6f, 2.6f, wall.Darkened(0.2f), StStair, mat);
                for (var f = 0; f < floors; f++)
                foreach (var sx in new[] { -1f, 1f })
                    D(sx * w * 0.27f, gf + f * 3.1f, z0 + d / 2 + 0.7f, 4.4f, 1.05f, 1.4f, f % 2 == 0 ? trim : accent.Lerp(trim, 0.5f), StPlain, MPaint);
                Canopy(0, 2.8f, z0 + d / 2 + 1.3f, 4.4f, 2.6f, accent);
                D(0, 0, z0 + d / 2 + 0.06f, 2f, 2.4f, 0.1f, GlassDark, StPlain, MPaint);
                RoofKit(0, gf + h, z0, w, d, 3, 200);
                Parking(0, 8.6f, 6, 5.4f, 220);
                Tree(-10f, 8.5f, 0.9f, 240);
                Tree(10f, 8.5f, 0.9f, 246);
                Hedge(0, -11f, 12, 0.8f);
                Bins(7, -10.3f, 250);
                return Lawn;
            }
            case 1:   // U around a garden court
            {
                var hw = h - (Chance(1, 0.5f) ? 3.1f : 0);
                var pitched = Chance(2, 0.5f);
                B(0, 0, -7f, 21, h, 7, wall, StFlats, mat);
                B(-7.5f, 0, 1.8f, 6, hw, 11, wall2, StFlats, mat);
                B(7.5f, 0, 1.8f, 6, hw, 11, wall2, StFlats, mat);
                B(0, 0, -3.3f, 3.2f, h + 1.6f, 0.9f, trim, StStair, MConcrete);
                if (pitched)
                {
                    Roof(Part.Hip, true, 0, h, -7f, 21.8f, 3f, 7.8f, roof);
                    Roof(Part.Hip, true, -7.5f, hw, 1.8f, 11.8f, 2.6f, 6.8f, roof, Half);
                    Roof(Part.Hip, true, 7.5f, hw, 1.8f, 11.8f, 2.6f, 6.8f, roof, Half);
                }
                else
                {
                    Cornice(0, h, -7f, 21, 7, trim);
                    Cornice(-7.5f, hw, 1.8f, 6, 11, trim);
                    Cornice(7.5f, hw, 1.8f, 6, 11, trim);
                    RoofKit(0, h, -7f, 21, 7, 2, 200);
                }
                Slab(0, 3f, 8.6f, 12.6f, Lawn, 0.05f);
                Slab(0, 4f, 1.6f, 15, Paving, 0.07f);
                Tree(-2.6f, 1.5f, 0.9f, 240);
                Tree(2.4f, 5f, 0.8f, 246);
                D(-2.2f, 0, 6.5f, 1.8f, 0.5f, 0.6f, Wood, StPlain, MSiding);
                Hedge(-3.2f, 9.8f, 4.4f, 0.8f);
                Hedge(3.2f, 9.8f, 4.4f, 0.8f);
                for (var f = 1; f < floors - 1; f++)
                foreach (var sx in new[] { -1f, 1f })
                    D(sx * 7.5f, f * 3.1f, 7.9f, 3.6f, 1.05f, 1.2f, trim, StPlain, MPaint);
                return Chance(4, 0.5f) ? Lawn : Plaza;
            }
            case 2:   // street block over an entrance hall
            {
                const float gf = 4.3f;
                B(0, 0, 1.2f, 21, gf, 19, trim, StPunched, MConcrete);
                B(0, gf, 1f, 20.4f, h, 18.2f, wall, StFlats, mat);
                Cornice(0, gf + h, 1f, 20.4f, 18.2f, trim);
                B(0, gf + h, 0, 14, 3.1f, 12, White, StRibbon, MPlaster);      // penthouse
                D(0, gf + h + 3.1f, 0, 15, 0.3f, 13, Dark, StPlain, MPaint);
                Lobby(10.7f, accent);
                Hedge(-8.5f, 0, 2.4f, 0.6f, 0.7f, gf + h);
                Hedge(8.5f, 0, 2.4f, 0.6f, 0.7f, gf + h);
                RoofKit(0, gf + h + 3.1f, 0, 14, 12, 2, 200, false);
                Dumpster(7, -10.2f);
                Bins(-8, -10.4f, 250);
                return Plaza;
            }
            case 3:   // two walk-ups under hip roofs, joined by a glazed stair
            {
                var hh = floors > 6 ? h - 3.1f : h;
                B(-5.7f, 0, -1.5f, 9.4f, hh, 15, wall, StFlats, mat);
                B(5.7f, 0, -1.5f, 9.4f, hh, 15, wall2, StFlats, mat);
                B(0, 0, -1.5f, 2.6f, hh - 0.8f, 6, trim.Darkened(0.3f), StStair, MConcrete);
                Roof(Part.Hip, true, -5.7f, hh, -1.5f, 15.9f, 3.2f, 10.3f, roof, Half);
                Roof(Part.Hip, true, 5.7f, hh, -1.5f, 15.9f, 3.2f, 10.3f, roof, Half);
                B(-5.7f, 0, 6.3f, 3.8f, hh - 0.9f, 1.3f, trim, StFlats, MPlaster);   // bays
                B(5.7f, 0, 6.3f, 3.8f, hh - 0.9f, 1.3f, trim, StFlats, MPlaster);
                Canopy(0, 2.7f, 2.6f, 3f, 2.2f, accent, false);
                Slab(0, 7.5f, 1.6f, 9, Paving);
                Hedge(-6.5f, 10.6f, 9, 0.8f);
                Hedge(6.5f, 10.6f, 9, 0.8f);
                Tree(-9.5f, 9f, 0.8f, 240);
                Tree(9.5f, 9f, 0.8f, 246);
                Shrub(-2.2f, 8.4f, 0.8f, 252);
                Shrub(2.4f, 8.8f, 0.7f, 253);
                Bins(-1, -10.3f, 250);
                return Lawn;
            }
            default:  // terraces stepping down to the street
            {
                var body = Chance(1, 0.5f) ? White : wall;
                float h2 = Mathf.Max(h - 6.2f, 6.2f), h3 = Mathf.Max(h - 12.4f, 3.1f);
                B(0, 0, -6.5f, 20, h, 8, body, StFlats, MPlaster);
                B(0, 0, 0.2f, 20, h2, 5.6f, body, StFlats, MPlaster);
                B(0, 0, 5f, 20, h3, 4.2f, accent.Lerp(body, 0.35f), StRibbon, MPlaster);
                B(6f, 0, -10.9f, 4, h + 2.5f, 1.4f, body.Darkened(0.3f), StStair, MConcrete);
                Hedge(0, 6.5f, 18.6f, 0.8f, 0.8f, h3);
                Hedge(0, 2.4f, 18.6f, 0.8f, 0.8f, h2);
                D(0, h3, 4.2f, 19.6f, 1f, 0.08f, GlassDark, StPlain, MPaint);
                Tree(-6f, 1f, 0.45f, 240, h2);
                Tree(5f, 5f, 0.45f, 246, h3);
                RoofKit(0, h, -6.5f, 20, 8, 2, 200);
                Slab(0, 9.6f, 1.8f, 4.8f, Paving);
                Tree(-8f, 9.6f, 0.8f, 252);
                Tree(8f, 9.6f, 0.8f, 258);
                Hedge(-4.8f, 11f, 5, 0.7f);
                Hedge(4.8f, 11f, 5, 0.7f);
                return Lawn;
            }
        }
    }

    // ---------- level 3: residential towers ----------

    /// <summary>The way in, in a wall whose face is at z: flats have a hall at street level, shops belong to the commercial zone.</summary>
    private void Lobby(float z, Color c)
    {
        D(0, 0, z + 0.05f, 3.6f, 2.7f, 0.14f, GlassDark, StPlain, MPaint);
        Canopy(0, 3f, z + 1.1f, 5, 2.2f, c, false);
    }
}
