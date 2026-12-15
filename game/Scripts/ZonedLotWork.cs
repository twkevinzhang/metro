using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Workplaces: shops, offices, office towers, workshops, factories, heavy industry.</summary>
internal sealed partial class ZonedLot
{
    // ---------- commercial 1: shops ----------

    /// <summary>Low density by level: 1 a small shop, 2 a shop with a floor above, 3 a small mall. Level 0: any of them, on high-density land.</summary>
    private Color Shops(int level)
    {
        var wall = Palette.House(H(11));
        var mat = WallMat(13);
        var trim = Chance(14, 0.7f) ? White : Stone;
        var accent = Palette.Accent(H(15));
        var accent2 = Palette.Accent(H(16));
        var roof = Palette.Roof(H(18));

        switch (level switch { 1 => 3 + N(17, 2), 2 => 1, 3 => 2 * N(17, 2), _ => N(17, 5) })
        {
            case 0:   // strip mall behind its car park
            {
                var h = Mix(1, 4.4f, 5.2f);
                B(0, 0, -7f, 22, h, 8, wall, StShop, mat);
                if (level == 3)
                {
                    B(0, h, -7.4f, 22, 3.6f, 7.2f, wall, StRibbon, mat);
                    h += 3.6f;
                }
                B(0, h - 0.2f, -3.3f, 22.4f, 1.3f, 0.6f, accent, StPlain, MPaint);
                Glow(true, Mix(2, -5, 5), h + 1.1f, -3.3f, 6.5f, 2.3f, 0.9f, accent2, 0.55f);
                D(0, 3.1f, -1.9f, 22, 0.25f, 2.2f, trim, StPlain, MPaint);
                foreach (var x in new[] { -10.6f, -3.6f, 3.6f, 10.6f }) D(x, 0, -1f, 0.2f, 3.1f, 0.2f, Steel, StPlain, MPaint);
                Slab(0, 4.5f, 23, 15, Asphalt, 0.02f);
                Parking(0, 2.6f, 8, 5.2f, 220, 0.6f);
                Parking(0, 9f, 8, 5.2f, 260, 0.35f);
                Cyl(false, 10.4f, 0, 11f, 0.16f, 6.5f, Steel);
                Glow(false, 10.4f, 5f, 11f, 2.6f, 2f, 0.35f, accent, 0.8f);
                RoofKit(0, h, -7f, 22, 8, 3, 200, false);
                Dumpster(-9, -11f);
                return Yard;
            }
            case 1:   // corner store with flats above and a striped awning
            {
                var up = level == 2 ? 3.4f : Mix(1, 3.4f, 6.6f);
                var x0 = Chance(2, 0.5f) ? -3.5f : 3.5f;
                B(x0, 0, 2.4f, 13.4f, 3.9f, 15, trim, StShop, MConcrete);
                B(x0, 3.9f, 2.2f, 13, up, 14.6f, wall, StHouse, MBrick);
                Cornice(x0, 3.9f + up, 2.2f, 13, 14.6f, trim);
                Awning(x0, 2.9f, 9.9f, 13, accent, White);
                B(x0, 3.9f + up + 0.6f, -1f, 8, 3.2f, 0.4f, Dark, StPlain, MPaint);        // rooftop hoarding
                Glow(false, x0 - 1.6f, 3.9f + up + 1f, -0.72f, 3.4f, 2.4f, 0.12f, accent2, 0.5f);
                Glow(false, x0 + 2.2f, 3.9f + up + 1.5f, -0.72f, 2.6f, 1.2f, 0.12f, accent, 0.5f);
                D(x0 - 3.5f, 3.9f + up, -1f, 0.2f, 0.6f, 0.2f, Steel);
                D(x0 + 3.5f, 3.9f + up, -1f, 0.2f, 0.6f, 0.2f, Steel);
                RoofKit(x0, 3.9f + up, 3f, 13, 12, 2, 200);
                var sx = -x0 * 2.3f;
                Slab(sx, 2f, 6.5f, 19, Asphalt);
                Van(sx, 3f, Half, accent2);
                Dumpster(sx, -5.5f);
                Fence(sx, -8f, 6.5f, 0.12f, Wood);
                Tree(sx, 9.5f, 0.75f, 240);
                return Plaza;
            }
            case 2:   // market hall under a barrel roof, stalls in front
            {
                B(0, 0, -2.5f, 18, 4.6f, 15, wall, StBand, MBrick);
                Roof(Part.Vault, true, 0, 4.6f, -2.5f, 15.6f, 4.2f, 18.6f, roof, Half, wall);
                B(0, 0, 5.2f, 8, 6.6f, 0.6f, Palette.Glass(H(2)), StCurtain, MConcrete);
                Canopy(0, 3.3f, 6.8f, 9, 2.6f, accent);
                for (var i = -1; i <= 1; i += 2)
                {
                    D(i * 7.6f, 0, 8.4f, 3.4f, 1f, 2f, Wood, StPlain, MSiding);
                    Roof(Part.Shed, false, i * 7.6f, 2.3f, 8.4f, 3.8f, 0.7f, 2.6f, i < 0 ? accent2 : accent);
                    D(i * 7.6f - 1.5f, 0, 9.5f, 0.12f, 2.3f, 0.12f, Steel);
                    D(i * 7.6f + 1.5f, 0, 9.5f, 0.12f, 2.3f, 0.12f, Steel);
                    D(i * 7.6f - 0.6f, 1f, 8.4f, 0.9f, 0.35f, 0.9f, Lin(0.85f, 0.4f, 0.1f), StPlain, MPaint);
                    D(i * 7.6f + 0.6f, 1f, 8.6f, 0.9f, 0.3f, 0.9f, Lin(0.4f, 0.65f, 0.2f), StPlain, MPaint);
                }
                Glow(false, 0, 6.8f, 5.55f, 3, 1.1f, 0.15f, accent, 0.6f);
                Tree(-10f, -10f, 0.8f, 240);
                Dumpster(8, -10.8f);
                return Plaza;
            }
            case 3:   // diner under a big roof sign
            {
                var body = Chance(1, 0.5f) ? White : Lin(0.8f, 0.84f, 0.86f);
                B(0, 0, -4f, 15, 3.5f, 9, body, StRibbon, MPaint);
                B(0, 3.5f, -4f, 15.8f, 0.8f, 9.8f, accent, StPlain, MPaint);
                B(0, 0, 1.2f, 3.6f, 3.2f, 1.6f, Dark, StShop, MPaint);
                Glow(false, 0, 4.1f, 0.95f, 15.8f, 0.16f, 0.12f, accent2, 1f);
                Glow(false, 7.95f, 4.1f, -4f, 0.12f, 0.16f, 9.8f, accent2, 1f);
                Glow(false, -7.95f, 4.1f, -4f, 0.12f, 0.16f, 9.8f, accent2, 1f);
                var sx = Chance(2, 0.5f) ? -4f : 4f;
                B(sx, 4.3f, -4f, 0.5f, 5.2f, 0.5f, Steel, StPlain, MPaint);
                Glow(true, sx, 6.6f, -4f, 6f, 2.3f, 0.5f, accent, 0.9f);
                Glow(true, sx + 1.2f, 8.9f, -4f, 2.2f, 2.2f, 0.5f, Yellow, 0.9f);
                RoofKit(-sx, 4.3f, -4f, 7, 8, 2, 200, false);
                Slab(0, 6.5f, 23, 11, Asphalt, 0.02f);
                Parking(0, 6.6f, 8, 5.2f, 220, 0.5f);
                Dumpster(-9, -10.6f);
                Tree(10f, -9.5f, 0.8f, 240);
                return Yard;
            }
            default:  // a pair of gabled shops
            {
                for (var i = -1; i <= 1; i += 2)
                {
                    var c = i < 0 ? wall : Palette.House(H(41));
                    var a = i < 0 ? accent : accent2;
                    var h = Mix(42 + i, 3.8f, 4.6f);
                    B(i * 5.4f, 0, 0, 9.6f, h, 13, c, StShop, WallMat(44 + i));
                    Roof(Part.Gable, true, i * 5.4f, h, 0, 13.8f, 3.2f, 10.2f, Palette.Roof(H(46 + i)), Half, c);
                    Awning(i * 5.4f, 2.8f, 6.5f, 8.6f, a, White, 1.5f);
                    Glow(false, i * 5.4f, h + 0.5f, 6.95f, 3.4f, 1.3f, 0.2f, a, 0.6f);
                    D(i * 5.4f + 3.6f, 0, 8.6f, 1.6f, 0.6f, 1f, Wood, StPlain, MSiding);
                    Shrub(i * 5.4f + 3.6f, 8.6f, 0.6f, 60 + i, 0.6f);
                }
                Tree(0, 9.4f, 0.75f, 240);
                Slab(0, -9.3f, 22, 4.6f, Asphalt);
                Car(-6, -9.4f, 0, 250);
                Dumpster(7, -9.6f);
                return Plaza;
            }
        }
    }

    // ---------- commercial 2: offices ----------

    private Color Offices()
    {
        var h = 18 + R(3) * 22;
        var wall = Palette.Tower(H(11));
        var glass = Palette.Glass(H(12));
        var trim = Chance(14, 0.6f) ? Stone : White;
        var accent = Palette.Accent(H(15));
        var glow = Chance(16, 0.3f) ? 1 + N(18, 3) + Hue(19) : 0;

        switch (N(17, 4))
        {
            case 0:   // glass block over a recessed lobby
            {
                B(0, 0, 0, 15.6f, 4.6f, 13.6f, Dark, StShop, MConcrete);
                B(0, 4.6f, 0, 18, h, 16, glass, StCurtain, MConcrete, glow);
                foreach (var x in new[] { -8.5f, 8.5f })
                foreach (var z in new[] { -7.5f, 7.5f })
                    D(x, 0, z, 0.7f, 4.6f, 0.7f, trim);
                Canopy(0, 3.5f, 9.4f, 7, 3f, accent);
                B(2.5f, 4.6f + h, -2, 9, 3, 7, Steel, StPlain, MCorr);
                RoofKit(-4, 4.6f + h, 3, 8, 8, 2, 200, false);
                Slab(0, 10.2f, 6, 3.4f, Paving);
                D(-7.5f, 0, 10.4f, 4, 0.6f, 1.6f, Stone);
                Tree(-7.5f, 10.4f, 0.7f, 240, 0.4f);
                D(7.5f, 0, 10.4f, 4, 0.6f, 1.6f, Stone);
                Tree(7.5f, 10.4f, 0.7f, 246, 0.4f);
                Parking(0, -10f, 6, 3.6f, 220, 0.5f);
                return Plaza;
            }
            case 1:   // ribbon-window office with a stair tower at the corner
            {
                var tx = Chance(1, 0.5f) ? 8.6f : -8.6f;
                B(-tx * 0.17f, 0, 0, 17.4f, 3.9f, 16.4f, trim, StShop, MConcrete);
                B(-tx * 0.17f, 3.9f, 0, 17, h, 16, wall, StRibbon, R(13) < 0.5f ? MBrick : MPlaster, glow);
                B(tx, 0, 5.4f, 4.2f, 3.9f + h + 3.2f, 5.2f, wall.Darkened(0.3f), StStair, MConcrete);
                RoofKit(-tx * 0.17f, 3.9f + h, 0, 17, 16, 4, 200);
                Canopy(-tx * 0.3f, 3f, 9.5f, 5, 2.4f, accent);
                Tree(-tx * 1.15f, 10.2f, 0.8f, 240);
                Hedge(-tx * 0.3f, 10.9f, 8, 0.8f);
                Parking(0, -10f, 6, 3.6f, 220, 0.5f);
                return Plaza;
            }
            case 2:   // broad base, finned upper block set back behind a terrace
            {
                float h1 = Mathf.Max(h * 0.42f, 7.6f), h2 = h - h1 + 4;
                B(0, 0, 0.3f, 20, 4.2f, 18.4f, trim, StShop, MConcrete);
                B(0, 4.2f, 0.3f, 19.6f, h1 - 4.2f, 18, wall, StGrid, MConcrete);
                B(0, h1, -2, 14, h2, 12, wall.Lerp(White, 0.4f), StStrips, MConcrete, glow);
                B(0, h1 + h2, -2, 6, 2.6f, 5, Dark, StPlain, MCorr);
                Hedge(0, 8f, 17, 1f, 0.8f, h1);
                Tree(-7.5f, 6.5f, 0.45f, 240, h1);
                Tree(7.5f, 6.5f, 0.45f, 246, h1);
                D(0, h1, 9.1f, 19.4f, 1f, 0.08f, GlassDark, StPlain, MPaint);
                RoofKit(0, h1 + h2, -2, 14, 12, 2, 200, false);
                Canopy(0, 3.2f, 10.4f, 6, 1.8f, accent, false);
                return Plaza;
            }
            default:  // brick commercial block with shops and a rooftop hoarding
            {
                var top = 4.4f + h;
                B(0, 0, 1f, 20, 4.4f, 18, trim, StShop, MConcrete);
                B(0, 4.4f, 0.8f, 19.4f, h, 17.4f, wall, StGrid, MBrick);
                Cornice(0, top, 0.8f, 19.4f, 17.4f, trim);
                Awning(0, 3.1f, 10f, 19, accent, Palette.Accent(H(2)), 1.5f);
                D(-5, top, 5.5f, 0.25f, 1.6f, 0.25f, Steel);
                D(5, top, 5.5f, 0.25f, 1.6f, 0.25f, Steel);
                B(0, top + 1.4f, 5.5f, 13, 4.2f, 0.4f, Dark, StPlain, MPaint);
                Glow(true, -2.5f, top + 1.9f, 5.78f, 6, 3.2f, 0.16f, accent, 0.6f);
                Glow(false, 3.6f, top + 2.3f, 5.8f, 3.6f, 1.2f, 0.14f, Palette.Accent(H(4)), 0.7f);
                Glow(false, 3.6f, top + 3.9f, 5.8f, 2.2f, 0.8f, 0.14f, Yellow, 0.7f);
                RoofKit(0, top, -2, 19, 12, 3, 200);
                Dumpster(-8, -9.6f);
                return Plaza;
            }
        }
    }

    // ---------- commercial 3: office towers ----------

    private Color OfficeTower()
    {
        var h = 60 + R(3) * 70;
        var wall = Palette.Tower(H(11));
        var glass = Palette.Glass(H(12));
        var glass2 = Palette.Glass(H(13));
        var trim = Chance(14, 0.6f) ? Stone : White;
        var accent = Palette.Accent(H(15));
        var hue = Hue(19);
        var lit = Chance(16, 0.45f);

        switch (N(17, 4))
        {
            case 0:   // glass shaft on a stone podium, under a pointed crown
            {
                B(0, 0, 0, 21, 4.6f, 20, trim, StShop, MConcrete);
                B(0, 4.6f, 0, 20.4f, 4.2f, 19.4f, trim, StGrid, MConcrete);
                var py = 8.8f;
                B(0, py, 0, 16, h, 16, glass, StCurtain, MConcrete, lit ? 1 + hue : 0);
                if (Chance(1, 0.6f))
                {
                    Roof(Part.Frustum, true, 0, py + h, 0, 16, 6.5f, 16, glass.Darkened(0.45f));
                    Roof(Part.Pyramid, true, 0, py + h + 6.5f, 0, 9.6f, 11, 9.6f, glass.Darkened(0.3f));
                    Beacon(0, py + h + 17, 0, 5);
                }
                else
                {
                    B(0, py + h, 0, 11, 5, 11, glass.Darkened(0.2f), StCurtain, MConcrete, lit ? 1 + hue : 0);
                    B(0, py + h + 5, 0, 12, 0.5f, 12, trim);
                    Beacon(3, py + h + 5.5f, 3, 6);
                }
                Hedge(0, 9f, 18, 0.9f, 0.8f, py);
                Canopy(0, 3.6f, 10.9f, 8, 2f, accent, false);
                return Plaza;
            }
            case 1:   // stone tower climbing in setbacks, fins all the way
            {
                float h1 = h * 0.42f, h2 = h * 0.34f, h3 = h * 0.24f;
                var acc = lit ? 2 + N(1, 2) + hue : 0;
                B(0, 0, 0, 20.4f, 4.8f, 20.4f, trim, StShop, MConcrete);
                B(0, 4.8f, 0, 20, h1 - 4.8f, 20, wall, StStrips, MConcrete);
                B(0, h1, 0, 15.5f, h2, 15.5f, wall, StStrips, MConcrete, acc);
                B(0, h1 + h2, 0, 11, h3, 11, wall, StStrips, MConcrete, acc);
                B(0, h1 + h2 + h3, 0, 6, 4, 6, trim, StPlain, MConcrete);
                Roof(Part.Pyramid, true, 0, h1 + h2 + h3 + 4, 0, 6.6f, 5, 6.6f, Palette.Roof(H(2)));
                Beacon(0, h1 + h2 + h3 + 9, 0, 4);
                Hedge(0, 9f, 14, 0.9f, 0.8f, h1);
                Canopy(0, 3.8f, 11f, 7, 1.6f, accent, false);
                return Plaza;
            }
            case 2:   // two glass slabs sliding past each other
            {
                var hb = h * Mix(1, 0.68f, 0.86f);
                B(0, 0, 0.5f, 20.5f, 5, 19, Dark, StShop, MConcrete);
                B(-3.6f, 5, -2, 11.6f, h - 5, 15, glass, StCurtain, MConcrete, lit ? 2 + hue : 0);
                B(4.4f, 5, 2.4f, 10.4f, hb - 5, 14, glass2, Chance(2, 0.5f) ? StCurtain : StRibbon, MConcrete, lit ? 1 + hue : 0);
                Roof(Part.Shed, true, -3.6f, h, -2, 11.6f, 7, 15, glass.Darkened(0.45f), Half, glass.Darkened(0.2f));
                B(4.4f, hb, 2.4f, 6, 3, 8, Steel, StPlain, MCorr);
                Beacon(-9f, h + 6.8f, -2, 2);
                Canopy(0, 3.9f, 10.9f, 8, 1.8f, accent, false);
                return Plaza;
            }
            default:  // masonry shaft with a stacked, lit crown and mast
            {
                var st = Chance(1, 0.5f) ? StGrid : StRibbon;
                var acc = lit ? 1 + hue : 0;
                B(0, 0, 0, 20, 5, 20, trim, StShop, MConcrete);
                B(0, 5, 0, 18.4f, h - 5, 18.4f, wall, st, R(2) < 0.4f ? MBrick : MConcrete);
                foreach (var x in new[] { -8.9f, 8.9f })
                foreach (var z in new[] { -8.9f, 8.9f })
                    B(x, 5, z, 2.2f, h - 3.5f, 2.2f, trim, StPlain, MConcrete);
                B(0, h, 0, 13.5f, 5.5f, 13.5f, glass, StCurtain, MConcrete, acc);
                B(0, h + 5.5f, 0, 9, 4.5f, 9, glass, StCurtain, MConcrete, acc);
                B(0, h + 10, 0, 4.6f, 4, 4.6f, trim, StPlain, MConcrete, 0);
                Cyl(true, 0, h + 14, 0, 0.3f, 12, Steel);
                B(0, h + 26, 0, 0.8f, 0.8f, 0.8f, Dark, StAvi);
                Canopy(0, 3.9f, 10.9f, 8, 1.8f, accent, false);
                return Plaza;
            }
        }
    }

    // ---------- industry 1: workshops ----------

    private void Sawtooth(float x, float y, float z, float w, float d, int teeth, Color roof, Color wall, bool working)
    {
        var each = d / teeth;
        for (var i = 0; i < teeth; i++)
        {
            var tz = z - d / 2 + each * (i + 0.5f);
            Roof(Part.Shed, true, x, y, tz, w, each * 0.62f, each, roof, 0, wall);
            if (working && !_dead) Glow(false, x, y + 0.25f, tz - each / 2 - 0.02f, w - 0.8f, each * 0.62f - 0.6f, 0.06f, Lin(0.5f, 0.72f, 0.8f), 0.1f);
            else D(x, y + 0.25f, tz - each / 2 - 0.02f, w - 0.8f, each * 0.62f - 0.6f, 0.06f, GlassDark, StPlain, MPaint);
        }
    }

    private void Stack(float x, float y, float z, float r, float h, bool brick)
    {
        Cyl(true, x, y, z, r, h, brick ? BrickRed : Steel);
        Cyl(false, x, y + h * 0.82f, z, r + 0.08f, h * 0.06f, brick ? White : Lin(0.75f, 0.2f, 0.15f));
        if (y + h > 30) B(x, y + h, z, 0.6f, 0.6f, 0.6f, Dark, StAvi);
    }

    private void Pallets(float x, float z, int k)
    {
        D(x, 0, z, 1.3f, 0.9f + R(k) * 0.9f, 1.3f, Wood, StPlain, MSiding);
        D(x + 1.6f, 0, z + 0.2f, 1.3f, 0.5f + R(k + 1) * 0.9f, 1.3f, Wood.Lightened(0.15f), StPlain, MSiding);
        if (R(k + 2) > 0.5f) D(x + 0.6f, 0, z + 1.7f, 1.2f, 1.1f, 1.2f, Palette.Accent(H(k + 3)), StPlain, MPaint);
    }

    private Color Workshops(int variant)
    {
        var clad = Palette.Factory(H(11));
        var roof = Palette.Roof(H(12)).Lerp(Dark, 0.45f);
        var accent = Palette.Accent(H(15));
        var working = Chance(16, 0.5f);
        if (variant == 1) (clad, roof, accent) = (White, Lin(0.7f, 0.73f, 0.76f), Brand(IndustryKind.Logistics));
        switch (variant)
        {
            case 0:   // brick workshop under a sawtooth roof
            {
                var h = Mix(1, 5, 6.5f);
                B(-1, 0, -2.5f, 18, h, 14, BrickRed.Lerp(clad, 0.25f), StBand, MBrick);
                Sawtooth(-1, h, -2.5f, 18, 14, 4, roof, BrickRed.Lerp(clad, 0.25f), working);
                D(-5, 0, 4.54f, 3.6f, 3.4f, 0.1f, accent, StDoor, MPaint);
                D(3, 0.2f, 4.54f, 1.1f, 2.1f, 0.1f, Dark, StPlain, MPaint);
                Stack(9.6f, 0, -8f, 0.8f, 15, true);
                Slab(0, 8.3f, 23, 7, Asphalt, 0.02f);
                Pallets(3.5f, 7f, 240);
                Van(-5, 8.5f, Half, White);
                Dumpster(9.5f, 6f, Half);
                Fence(0, 11.3f, 10, 0.1f, Steel);
                return Yard;
            }
            case 1:   // warehouse with loading docks and trailers
            {
                var h = Mix(1, 6.5f, 8);
                B(0, 0, -4f, 21.4f, h, 14, clad, StBand, MCorr);
                Roof(Part.Gable, true, 0, h, -4f, 21.8f, 1.7f, 14.6f, roof, 0, clad);
                B(0, h * 0.45f, -4f, 21.6f, 0.9f, 14.2f, accent, StPlain, MPaint);
                D(0, 0, 3.9f, 15, 1.15f, 1.8f, Concrete);
                foreach (var x in new[] { -5f, 0f, 5f })
                    D(x, 1.15f, 3.04f, 3f, 3.1f, 0.1f, White, StDoor, MPaint);
                if (!_dead)
                {
                    Trailer(-5, 9.2f, 8.8f, White);
                    if (Chance(2, 0.6f)) Trailer(5, 9.2f, 8.8f, accent);
                }
                D(9.2f, 0, 4f, 1.4f, 2.4f, 1.6f, Concrete);
                D(9.2f, 0.2f, 4.84f, 0.9f, 2f, 0.08f, Dark, StPlain, MPaint);
                Pallets(-10f, 5f, 240);
                return Yard;
            }
            default:  // depot: arched shed, silos, a few containers
            {
                var sx = Chance(1, 0.5f) ? -4.4f : 4.4f;
                B(sx, 0, -3, 12.4f, 5.2f, 15, clad, StPlain, MCorr);
                Roof(Part.Vault, true, sx, 5.2f, -3, 15.2f, 3.2f, 12.6f, roof, Half, clad);
                D(sx - 2.9f, 0, 4.54f, 4.4f, 4.2f, 0.1f, White, StDoor, MPaint);
                D(sx + 2.9f, 0, 4.54f, 4.4f, 4.2f, 0.1f, accent, StDoor, MPaint);
                var ox = -sx * 1.75f;
                Cyl(true, ox - 1.9f, 1.6f, -8f, 1.6f, 7.5f, White);
                Cyl(true, ox + 1.9f, 1.6f, -8f, 1.6f, 6.4f, White);
                D(ox, 0, -8f, 7.4f, 1.6f, 3f, Steel, StPlain, MSteel);
                Container(ox, 0, -1.5f, 240, Half);
                Container(ox + 0.3f, 2.5f, -1.5f, 244, Half);
                Container(ox - 0.2f, 0, 7.6f, 248);
                Slab(0, 8.3f, 23, 7, Asphalt, 0.02f);
                Van(sx, 8.6f, 0, accent);
                Pallets(sx - 4, 6.4f, 252);
                return Yard;
            }
        }
    }

    // ---------- industry 2: factories ----------

    private void PipeRun(float x0, float x1, float y, float z, Color c)
    {
        var len = Mathf.Abs(x1 - x0);
        D((x0 + x1) / 2, y, z, len, 0.34f, 0.34f, c, StPlain, MPaint);
        D((x0 + x1) / 2, y, z + 0.6f, len, 0.26f, 0.26f, Steel, StPlain, MPaint);
        for (var x = Mathf.Min(x0, x1) + 1; x < Mathf.Max(x0, x1); x += 5)
            D(x, 0, z + 0.3f, 0.2f, y, 1.2f, Dark, StPlain, MPaint);
    }

    private void Tank(float x, float z, float r, float h, Color c)
    {
        Cyl(true, x, 0, z, r, h, c);
        Cyl(false, x, h, z, r * 0.55f, 0.5f, c.Darkened(0.2f));
        D(x + r + 0.3f, 0, z, 0.6f, h + 1, 0.8f, Steel, StPlain, MSteel);
    }

    private Color Factories(int variant)
    {
        var clad = Palette.Factory(H(11));
        var roof = Palette.Roof(H(12)).Lerp(Dark, 0.45f);
        var accent = Palette.Accent(H(15));
        var working = Chance(16, 0.55f);
        if (variant == 2) accent = Brand(IndustryKind.Logistics);
        switch (variant)
        {
            case 0:   // tank farm with a pipe rack
            {
                var t1 = Chance(1, 0.5f) ? White : Stone;
                Tank(-5.6f, -5.6f, 4.6f, Mix(2, 8, 11), t1);
                Tank(5.4f, -6f, 3.6f, Mix(3, 10, 13), accent.Lerp(White, 0.5f));
                Tank(-6.4f, 5.6f, 3.2f, Mix(4, 5, 7), t1);
                Tank(0.4f, 5.2f, 2.2f, Mix(5, 6, 9), clad);
                D(0, 0, -11.2f, 22.6f, 1f, 0.4f, Concrete);
                D(-11.2f, 0, 0, 0.4f, 1f, 22, Concrete);
                D(11.2f, 0, -4, 0.4f, 1f, 14, Concrete);
                PipeRun(-10, 8, 2.6f, 0.2f, Yellow);
                D(-5.6f, 2.6f, -0.5f, 0.3f, 0.3f, 1.4f, Yellow, StPlain, MPaint);
                D(5.4f, 2.6f, -1.6f, 0.3f, 0.3f, 3.6f, Yellow, StPlain, MPaint);
                B(8f, 0, 8f, 5, 3.3f, 5, BrickRed, StHouse, MBrick);
                D(8f, 3.3f, 8f, 5.6f, 0.3f, 5.6f, Dark, StPlain, MPaint);
                D(8, 3.4f, 8, 0.26f, 0.5f, 0.26f, White, StLamp);
                return Yard;
            }
            case 1:   // big sawtooth factory with an office wing
            {
                var h = Mix(1, 7, 9);
                var ox = Chance(2, 0.5f) ? -8.8f : 8.8f;
                B(-ox * 0.2f, 0, -1, 18.4f, h, 20, clad, StBand, R(13) < 0.5f ? MBrick : MCorr);
                Sawtooth(-ox * 0.2f, h, -1, 18.4f, 20, 5, roof, clad, working);
                B(ox, 0, 5.6f, 5, 7.2f, 10, White, StRibbon, MPlaster);
                B(ox, 7.2f, 5.6f, 5.4f, 0.35f, 10.4f, accent, StPlain, MPaint);
                Stack(-ox * 1.15f, 0, -9.5f, 0.9f, 22, Chance(3, 0.5f));
                D(-ox * 0.4f, 0, 9.04f, 4, 4, 0.1f, accent, StDoor, MPaint);
                Pallets(-ox * 0.9f, 10f, 240);
                return Yard;
            }
            default:  // logistics shed and a container yard
            {
                var sx = Chance(1, 0.5f) ? -3.6f : 3.6f;
                var h = Mix(2, 8, 10);
                B(sx, 0, -4.5f, 15.6f, h, 13.6f, White, StBand, MCorr);
                B(sx, h - 2.2f, -4.5f, 15.8f, 1f, 13.8f, accent, StPlain, MPaint);
                for (var i = -1; i <= 1; i++) D(sx + i * 4.6f, h, -4.5f, 2.4f, 0.5f, 9, Lin(0.7f, 0.82f, 0.86f), StPlain, MPaint);
                foreach (var x in new[] { -4.4f, 0f, 4.4f })
                    D(sx + x, 1.1f, 2.34f, 3f, 3.1f, 0.1f, Steel, StDoor, MPaint);
                D(sx, 0, 3.1f, 14, 1.1f, 1.5f, Concrete);
                var cx = -sx * 2.5f;
                for (var i = 0; i < 3; i++)
                {
                    var n = 1 + N(30 + i, 3);
                    for (var k = 0; k < n; k++) Container(cx, k * 2.5f, -9.4f + i * 2.7f, 240 + i * 7 + k, 0);
                }
                Container(-sx * 0.6f, 0, 9.4f, 270);
                Container(-sx * 0.6f + 6.4f * Mathf.Sign(sx), 0, 9.4f, 272);
                if (Chance(34, 0.6f)) Container(-sx * 0.6f, 2.5f, 9.4f, 274);
                D(cx, 0, 3.4f, 2.2f, 3.2f, 4.6f, Yellow, StPlain, MPaint);      // reach stacker
                D(cx, 3.2f, 5f, 0.5f, 0.5f, 5.5f, Dark, StPlain, MPaint, 0, 0);
                return Yard;
            }
        }
    }

    // ---------- industry 3: heavy plants ----------

    private Color HeavyIndustry(int variant)
    {
        var clad = Palette.Factory(H(11));
        var accent = Palette.Accent(H(15));
        var working = Chance(16, 0.6f);
        if (variant == 1) accent = Brand(IndustryKind.Electronics);
        switch (variant)
        {
            case 0:   // silos, a process tower and a conveyor between them
            {
                var sx = Chance(1, 0.5f) ? -1f : 1f;
                var sh = Mix(2, 16, 21);
                foreach (var dx in new[] { -2.7f, 2.7f })
                foreach (var dz in new[] { -2.7f, 2.7f })
                    Cyl(true, sx * -6 + dx, 0, -5 + dz, 2.6f, sh, Stone);
                B(sx * -6, sh, -5, 10.4f, 3.2f, 3.4f, clad, StBand, MCorr);
                var th = Mix(3, 24, 30);
                B(sx * 6, 0, -5.5f, 8, th - 4, 9, clad, StPlain, MCorr);
                B(sx * 6, th - 4, -5.5f, 8.4f, 4, 9.4f, clad.Lerp(White, 0.3f), StBand, MCorr);
                B(sx * 6, th, -5.5f, 5, 3, 5, clad.Darkened(0.25f), StPlain, MCorr);
                B(sx * 6, th * 0.33f, -5.5f, 8.3f, 0.5f, 9.3f, Dark, StPlain, MPaint);
                B(sx * 6, th * 0.6f, -5.5f, 8.3f, 0.9f, 9.3f, accent, StPlain, MPaint);
                D(sx * 6 + sx * 4.4f, 0, -3, 0.8f, th - 4, 1.6f, Steel, StPlain, MSteel);
                D(sx * 6, 2, -0.9f, 2.4f, 3, 0.2f, Dark, StDoor, MPaint);
                // conveyor from the yard up into the tower, and a level one from the tower to the silo head
                var rise = th * 0.4f;
                Emit(_far, Part.Box, sx * 6, 1.2f + rise / 2, 4.5f, Mathf.Sqrt(rise * rise + 121), 1.3f, 1.4f, clad.Darkened(0.2f), Data(StPlain, MCorr, 0), Half, Mathf.Atan2(rise, 11));
                D(sx * 6, 0, 3.5f, 0.5f, 1.2f + rise * 0.55f, 0.5f, Dark, StPlain, MSteel);
                B(0, sh + 0.6f, -5, 5, 1.6f, 1.6f, clad.Darkened(0.2f), StPlain, MCorr);
                B(sx * 6, 0, 9.5f, 4, 3, 4, Concrete, StPlain, MConcrete);
                Stack(sx * -9.6f, 0, 7.5f, 1.25f, 34, false);
                PipeRun(-10, 10, 3.2f, 1.5f, Yellow);
                if (working) Glow(false, sx * 6, th - 2.5f, -0.95f, 5, 1, 0.1f, Lin(1f, 0.8f, 0.5f), 0.6f);
                return Yard;
            }
            case 1:   // clean white fab with a glass lobby and gas tanks
            {
                var h = Mix(1, 11, 14);
                B(0, 0, -2.5f, 21, h, 16.4f, White, StRibbon, MPaint);
                B(0, h * 0.62f, -2.5f, 21.3f, 1.2f, 16.7f, accent, StPlain, MPaint);
                for (var i = 0; i < 4; i++)
                {
                    D(-7.5f + i * 5, h, -4, 2.8f, 1.7f, 9, Steel, StPlain, MSteel);
                    Cyl(true, -7.5f + i * 5, h, 3.4f, 0.8f, 4.2f, Steel);
                }
                var lx = Chance(2, 0.5f) ? -6f : 6f;
                B(lx, 0, 7.5f, 7.6f, 5.4f, 4.4f, Palette.Glass(H(3)), StCurtain, MConcrete);
                Canopy(lx, 3.4f, 10.4f, 4, 1.6f, accent, false);
                foreach (var dx in new[] { 0f, 2.6f, 5.2f })
                    Cyl(true, -lx * 0.5f + dx * Mathf.Sign(-lx), 0, 8.4f, 1.1f, 6.5f, White);
                D(-lx * 0.9f, 0, 8.4f, 9.5f, 0.5f, 3.6f, Concrete);
                return Yard;
            }
            default:  // chemical works: columns, pipe racks, a flare
            {
                var sx = Chance(1, 0.5f) ? -1f : 1f;
                Cyl(true, sx * -8, 0, -7, 1.4f, Mix(2, 24, 30), Steel);
                Cyl(true, sx * -4.2f, 0, -7.6f, 1.1f, Mix(3, 17, 22), White);
                Cyl(true, sx * -0.6f, 0, -7, 1.7f, Mix(4, 12, 16), accent.Lerp(White, 0.5f));
                for (var y = 6f; y < 22; y += 6)
                    D(sx * -8, y, -7, 4.2f, 0.25f, 4.2f, Dark, StPlain, MSteel);
                D(sx * -4.2f, 9, -7.6f, 3.4f, 0.25f, 3.4f, Dark, StPlain, MSteel);
                B(sx * 6.4f, 0, -5.5f, 8.6f, 10, 10, clad, StPunched, MCorr);
                B(sx * 6.4f, 10, -5.5f, 9, 0.5f, 10.4f, clad.Darkened(0.3f), StPlain, MPaint);
                for (var i = 0; i < 3; i++) D(sx * 6.4f, 10.5f, -8.5f + i * 3, 6.5f, 1.6f, 2.2f, Steel, StPlain, MSteel);
                PipeRun(-10.5f, 10.5f, 4.2f, 1f, Yellow);
                PipeRun(-10.5f, 10.5f, 5.4f, 1.2f, Lin(0.75f, 0.2f, 0.15f));
                Tank(sx * -6.5f, 7f, 2.6f, 5.5f, White);
                Tank(sx * -0.5f, 7.4f, 2.2f, 4.5f, White);
                Cyl(true, sx * 9.4f, 0, 8.5f, 0.35f, 36, Steel);
                if (!_dead && working) Glow(true, sx * 9.4f, 36, 8.5f, 1f, 2.4f, 1f, Lin(1f, 0.55f, 0.12f), 1.6f);
                else B(sx * 9.4f, 36, 8.5f, 0.7f, 0.7f, 0.7f, Dark, StAvi);
                return Yard;
            }
        }
    }
}
