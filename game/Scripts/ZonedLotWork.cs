using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Workplaces: shops, malls, workshops, factories, heavy industry.</summary>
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

    // ---------- commercial 2 and 3: malls ----------

    /// <summary>Designs of a mall at each level.</summary>
    internal const int MallDesigns = 3;

    private static readonly Color[] MallWalls = { Lin(0.93f, 0.86f, 0.72f), Lin(0.90f, 0.76f, 0.58f), Lin(0.86f, 0.80f, 0.74f), Lin(0.95f, 0.90f, 0.80f) };
    // neither the purple of headquarters nor the cyan of electronics
    private static readonly Color[] MallSigns = { Lin(0.80f, 0.24f, 0.22f), Lin(0.91f, 0.50f, 0.18f), Lin(0.82f, 0.38f, 0.46f), Lin(0.20f, 0.40f, 0.68f), Lin(0.93f, 0.71f, 0.24f) };

    /// <summary>Malls are broad where flats are tall: blank walls with big signs on them, glass only at the entrance and along the street.</summary>
    private Color Mall(bool large)
    {
        var wall = Palette.Pick(MallWalls, H(11));
        var sign = N(15, MallSigns.Length);
        Color accent = MallSigns[sign], accent2 = MallSigns[(sign + 1 + N(16, MallSigns.Length - 1)) % MallSigns.Length];
        return N(17, MallDesigns) switch
        {
            0 => ShoppingCentre(large, wall, accent, accent2),
            1 => DepartmentStore(large, wall, accent, accent2),
            _ => StackedMall(large, wall, accent, accent2),
        };
    }

    /// <summary>A broad box round a glass hall, cars on its roof.</summary>
    private Color ShoppingCentre(bool large, Color wall, Color accent, Color accent2)
    {
        var h = large ? 25f : 13f;
        B(0, 0, -1f, 22.4f, h, 19, wall, StPlain, MPaint);
        B(0, h - 2.2f, -1f, 22.8f, 1.5f, 19.4f, accent, StPlain, MPaint);
        // the hall runs through the whole house, its barrel roof standing above the car park
        B(0, 0, 1.6f, 7.4f, h + 1.5f, 17.4f, Lin(0.45f, 0.72f, 0.82f), StCurtain, MConcrete);
        Roof(Part.Vault, true, 0, h + 1.5f, 1.6f, 17.4f, large ? 4.5f : 3f, 7.4f, Lin(0.55f, 0.78f, 0.86f), Half);
        foreach (var x in new[] { -7.4f, 7.4f })
        {
            B(x, 0, 8.7f, 7.4f, 4.6f, 1.2f, Dark, StShop, MPaint);
            Glow(true, x, h - 7.4f, 8.75f, 5.4f, 3.6f, 0.5f, x < 0 ? accent : accent2, 0.4f);
            if (!large) continue;
            D(x - 1.8f, 7f, 8.6f, 2.6f, 9f, 0.2f, accent2.Lerp(White, 0.25f), StPlain, MPaint);
            D(x + 1.8f, 7f, 8.6f, 2.6f, 9f, 0.2f, accent.Lerp(White, 0.25f), StPlain, MPaint);
        }
        Canopy(0, 4.4f, 10.6f, 9f, 1.6f, accent, false);
        foreach (var x in new[] { -7.6f, 7.6f }) Parking(x, -1.5f, 2, 14f, x < 0 ? 220 : 240, 0.8f, h);
        foreach (var x in new[] { -9f, -5f, 5f, 9f }) Tree(x, 10.6f, 0.5f, 250 + (int)x);
        return Plaza;
    }

    /// <summary>A stone palace filling its lot, a tall sign down its corner.</summary>
    private Color DepartmentStore(bool large, Color wall, Color accent, Color accent2)
    {
        var h = large ? 27f : 16f;
        B(0, 0, 0, 21.6f, 5.4f, 20.6f, Stone, StShop, MConcrete);
        B(0, 5.4f, 0, 21, h - 5.4f, 20, wall, StPlain, MConcrete);
        Cornice(0, h + 0.6f, 0, 21, 20, Stone);
        // one great window over the doors
        B(0, 6.4f, 9.8f, 8.4f, h - 9.4f, 0.8f, Lin(0.40f, 0.62f, 0.74f), StCurtain, MConcrete);
        for (var i = 0; i < 6; i++)
            D((i < 3 ? -9.6f + i * 2.3f : 5f + (i - 3) * 2.3f), 5.4f, 10.15f, 0.7f, h - 6.6f, 0.6f, White, StPlain, MConcrete);
        Awning(0, 3.4f, 10.3f, 20.8f, accent, White, 1.4f);
        var top = h;
        if (large)
        {
            top = h + 9;
            B(0, h, -1.5f, 15.5f, 9, 14.5f, wall.Lerp(White, 0.3f), StPlain, MConcrete);
            Cornice(0, top + 0.6f, -1.5f, 15.5f, 14.5f, Stone);
            Glow(true, 0, h + 2.6f, 5.95f, 11, 4, 0.5f, accent2, 0.4f);
            foreach (var x in new[] { -8.8f, 8.8f }) { Hedge(x, 0, 1.6f, 16, 0.9f, h); Tree(x, 7f, 0.55f, 240 + (int)x, h); }
        }
        // the blade stands out from the corner, so it shows along both streets
        B(10.4f, 6.5f, 10.2f, 2.6f, top - 4.5f, 2.6f, Dark, StPlain, MPaint);
        Glow(true, 10.4f, 7.2f, 10.2f, 2.9f, top - 5.9f, 1.8f, accent, 0.5f);
        Glow(true, 10.4f, 7.2f, 10.2f, 1.8f, top - 5.9f, 2.9f, accent, 0.5f);
        if (!large) RoofKit(-2, h, -2, 16, 13, 3, 200, false);
        else RoofKit(0, top, -1.5f, 14, 12, 3, 200, false);
        return Plaza;
    }

    /// <summary>Coloured boxes pushed out of line, a screen on the front and, on the large one, a big wheel on the roof.</summary>
    private Color StackedMall(bool large, Color wall, Color accent, Color accent2)
    {
        var g = Chance(2, 0.5f) ? 1f : -1f;
        var each = large ? 7f : 5.2f;
        B(0, 0, 0, 20.6f, 5, 19.4f, Dark, StShop, MPaint);
        B(-g * 0.9f, 5, 0.6f, 20.4f, each, 20.2f, accent, StPlain, MPaint);
        B(g * 1.1f, 5 + each, -0.8f, 20, each, 18.6f, wall, StPlain, MPaint);
        var top = 5 + 2 * each;
        if (large)
        {
            B(-g * 1.4f, top, -1.6f, 18.4f, 5, 16.4f, accent2, StPlain, MPaint);
            top += 5;
        }
        // a line of light under the edge of the boxes: they have hardly a window to be seen by at night
        Glow(true, -g * 0.9f, 4.95f, 0.6f, 20.7f, 0.3f, 20.5f, accent2, 0.5f);
        Glow(true, g * 1.1f, 4.95f + each, -0.8f, 20.3f, 0.3f, 18.9f, accent, 0.5f);
        // the screen spans two of the boxes
        B(-g * 4.4f, 6.4f, 10.9f, 10.4f, each * 1.35f + 0.8f, 0.5f, Dark, StPlain, MPaint);
        Glow(true, -g * 4.4f, 6.8f, 11.2f, 9.6f, each * 1.35f, 0.3f, accent2.Lerp(Lin(0.3f, 0.6f, 0.95f), 0.5f), 0.3f);
        B(g * 6.6f, 5 + each + 0.9f, 8.7f, 5.2f, each - 1.8f, 0.5f, Lin(0.40f, 0.62f, 0.74f), StCurtain, MConcrete);
        Canopy(g * 5.4f, 3.9f, 10.4f, 6, 1.8f, accent2, false);
        if (large) Wheel(-g * 1.4f, top, -1.6f, 9.5f, accent);
        else
        {
            Hedge(g * 1.1f, 7.6f, 18, 0.9f, 0.9f, top);
            for (var i = 0; i < 3; i++) Tree(g * 1.1f + (i - 1) * 6, 4.5f, 0.55f, 240 + i * 6, top);
            RoofKit(g * 1.1f, top, -4, 18, 8, 2, 200, false);
        }
        return Plaza;
    }

    /// <summary>A big wheel facing the street, on two legs.</summary>
    private void Wheel(float x, float y, float z, float r, Color c)
    {
        const int cars = 12;
        var hub = y + r + 2;
        var side = 2 * r * Mathf.Tan(Mathf.Pi / cars);
        c.A = 0.45f;
        for (var i = 0; i < cars; i++)
        {
            var a = Mathf.Tau * i / cars;
            float dx = Mathf.Cos(a), dy = Mathf.Sin(a);
            Emit(_far, Part.Box, x + dx * r, hub + dy * r, z, side, 0.6f, 0.9f, c, Data(StSign, MPaint, 0), 0, a + Half);
            D(x + dx * r, hub + dy * r - 2.1f, z, 1.5f, 1.7f, 1.5f, Palette.Accent(i * 7), StPlain, MPaint);
            if (i < cars / 2) D(x, hub, z, 2 * r, 0.22f, 0.22f, White, StPlain, MPaint, 0, a);
        }
        // the legs lean on the hub from either side
        foreach (var lean in new[] { -1f, 1f })
            Emit(_far, Part.Box, x + lean * 4f, y, z - 0.9f, 0.6f, Mathf.Sqrt(16 + (r + 2) * (r + 2)), 0.6f, White, Data(StPlain, MPaint, 0), 0, lean * Mathf.Atan2(4, r + 2));
        D(x, y, z, 6, 1, 4, Steel, StPlain, MPaint);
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
