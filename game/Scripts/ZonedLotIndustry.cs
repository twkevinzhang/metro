using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// The four industry kinds. Each has its own outline from afar: chimneys and sawtooth roofs for manufacturing, long low sheds
/// with dock doors for logistics, white windowless fabs for electronics, glass towers with a lit sign for headquarters.
/// </summary>
internal sealed partial class ZonedLot
{
    private Color IndustryLot(IndustryKind kind, int level) => (kind, level) switch
    {
        (IndustryKind.Logistics, 1) => Workshops(1),
        (IndustryKind.Logistics, 2) => Factories(2),
        (IndustryKind.Logistics, _) => HighBay(),
        (IndustryKind.Electronics, 1) => Lab(),
        (IndustryKind.Electronics, 2) => CleanRoom(),
        (IndustryKind.Electronics, _) => Fab(),
        (IndustryKind.Headquarters, _) => Headquarters(level),
        (_, 1) => Workshops(N(17, 2) * 2),
        (_, 2) => Factories(N(17, 2)),
        _ => HeavyIndustry(N(17, 2) * 2),
    };

    private static Color Brand(IndustryKind k) => Palette.Industry(k).SrgbToLinear();

    /// <summary>Automated warehouse: a tall blind box with a row of dock doors and lorries backed up to it.</summary>
    private Color HighBay()
    {
        var band = Brand(IndustryKind.Logistics);
        var h = Mix(1, 17, 22);
        B(0, 0, -5.5f, 22.4f, h, 11.6f, White, StPlain, MCorr);
        B(0, h - 3.4f, -5.5f, 22.7f, 2f, 11.9f, band, StPlain, MPaint);
        B(0, 0, 2.2f, 22.4f, 6.2f, 4.4f, Lin(0.66f, 0.69f, 0.72f), StPlain, MCorr);
        for (var i = 0; i < 5; i++)
        {
            var x = -8.8f + i * 4.4f;
            D(x, 1.1f, 4.44f, 3f, 3.2f, 0.1f, band, StDoor, MPaint);
            if (!_dead && Chance(30 + i, 0.6f)) Trailer(x, 8.7f, 8f, i % 2 == 0 ? White : band);
        }
        for (var i = 0; i < 3; i++) D(-7 + i * 7, h, -5.5f, 2.6f, 1.2f, 2.6f, Steel, StPlain, MSteel);
        return Asphalt;
    }

    /// <summary>Small electronics firm: a white block with one strip of glass.</summary>
    private Color Lab()
    {
        var band = Brand(IndustryKind.Electronics);
        var h = Mix(1, 6.5f, 8.5f);
        var side = Chance(2, 0.5f) ? 1f : -1f;
        B(0, 0, -3, 19, h, 13, White, StPlain, MPaint);
        B(0, h - 1.6f, -3, 19.3f, 0.8f, 13.3f, band, StPlain, MPaint);
        B(side * 5.5f, 0, 4.4f, 7.4f, 4.6f, 3.6f, Palette.Glass(H(3)), StCurtain, MConcrete);
        for (var i = 0; i < 3; i++) B(-5.5f + i * 5.5f, h, -4, 3.2f, 1.8f, 5, Steel, StPlain, MSteel);
        Parking(side * -5.4f, 8.2f, 4, 5, 220);
        Tree(side * 9.6f, 9.4f, 0.7f, 240);
        Hedge(side * 5.5f, 10.9f, 7, 0.8f);
        return Plaza;
    }

    /// <summary>Clean-room plant: a broad windowless hall under rows of air handlers.</summary>
    private Color CleanRoom()
    {
        var band = Brand(IndustryKind.Electronics);
        var h = Mix(1, 10, 13);
        B(0, 0, -2.4f, 21.6f, h, 17, White, StPlain, MPaint);
        B(0, h * 0.3f, -2.4f, 21.9f, 0.9f, 17.3f, band, StPlain, MPaint);
        B(0, h - 1.4f, -2.4f, 21.9f, 0.9f, 17.3f, band, StPlain, MPaint);
        for (var i = 0; i < 4; i++)
        for (var k = 0; k < 2; k++)
            B(-7.6f + i * 5.1f, h, -7 + k * 7.6f, 3.6f, 2.4f, 5.4f, Steel, StPlain, MSteel);
        var lx = Chance(2, 0.5f) ? -5.5f : 5.5f;
        B(lx, 0, 7.6f, 8, 5, 3.4f, Palette.Glass(H(3)), StCurtain, MConcrete);
        Cyl(true, -lx * 1.4f, 0, 8.6f, 1.2f, 7, White);
        Cyl(true, -lx * 0.85f, 0, 8.6f, 1.2f, 7, White);
        Hedge(lx, 10.9f, 8, 0.8f);
        return Plaza;
    }

    /// <summary>Chip fab: two tall halls joined by glazed bridges, a big cooling tower in front and the firm's lit sign on every side.</summary>
    private Color Fab()
    {
        var band = Brand(IndustryKind.Electronics);
        var glow = Palette.Industry(IndustryKind.Electronics).Lightened(0.1f).SrgbToLinear();
        var glass = Palette.Glass(H(3));
        var side = Chance(2, 0.5f) ? 1f : -1f;
        float tall = Mix(1, 32, 38), low = tall * 0.7f;

        void Hall(float x, float z, float w, float d, float h)
        {
            B(x, 0, z, w, h, d, White, StPlain, MPaint);
            // offices look out below; the cleanroom floors above them are blind
            B(x, h * 0.12f, z, w + 0.2f, h * 0.44f, d + 0.2f, White, StRibbon, MPaint);
            B(x, h * 0.58f, z, w + 0.5f, 1.1f, d + 0.5f, band, StPlain, MPaint);
            B(x, h, z, w + 0.5f, 1, d + 0.5f, Dark, StPlain, MPaint);
            for (var i = 0; i < 3; i++) B(x, h + 1, z + d * (i - 1) * 0.3f, w * 0.7f, 2.6f, d * 0.2f, Steel, StPlain, MSteel);
            if (_dark) return;
            foreach (var s in new[] { -1f, 1f }) Glow(true, x, h * 0.74f, z + s * (d / 2 + 0.2f), w * 0.78f, h * 0.13f, 0.3f, glow, 0.5f);
            Glow(true, x + Mathf.Sign(x) * (w / 2 + 0.2f), h * 0.74f, z, 0.3f, h * 0.13f, d * 0.6f, glow, 0.5f);
        }
        Hall(side * -6.4f, -3f, 10.6f, 16, tall);
        Hall(side * 7f, -6.4f, 9.2f, 9.2f, low);
        foreach (var y in new[] { low * 0.3f, low * 0.68f })
        {
            B(side * 0.7f, y, -2.8f, 4, 3.6f, 3.4f, glass, StCurtain, MConcrete);
            B(side * 0.7f, y - 0.6f, -2.8f, 4, 0.6f, 3.8f, band, StPlain, MPaint);
            B(side * 0.7f, y + 3.6f, -2.8f, 4, 0.5f, 3.8f, White, StPlain, MPaint);
        }
        for (var i = 0; i < 2; i++) Cyl(true, side * (-8.8f + i * 4.8f), tall + 1, 3.4f, 0.9f, 6, Steel);

        // the cooling tower: wide at the foot, drawn in at the waist and open at the top
        const int rings = 14;
        for (var i = 0; i < rings; i++)
        {
            var up = i / (rings - 1f);
            Cyl(true, side * 7.2f, i * 1.35f, 4.4f, 3f + 1.5f * (up - 0.72f) * (up - 0.72f) / 0.52f, 1.37f, i is 10 or 11 ? band : Concrete);
        }
        Cyl(true, side * 7.2f, rings * 1.35f, 4.4f, 2.7f, 0.06f, Dark);
        B(side * -6, 0, 7.8f, 7.4f, 5.2f, 3.6f, glass, StCurtain, MConcrete);
        Canopy(side * -6, 3.6f, 10.4f, 4.6f, 1.6f, band, false);
        Hedge(side * 6, 10.9f, 9, 0.8f);
        return Plaza;
    }

    /// <summary>Company headquarters: glass on a stone base, the firm's lit sign round the top.</summary>
    private Color Headquarters(int level)
    {
        if (level == 3) return HeadquartersTower();
        var band = Brand(IndustryKind.Headquarters);
        var glass = Palette.Glass(H(12));
        var h = level == 1 ? Mix(3, 11, 15) : Mix(3, 30, 44);
        var w = level == 1 ? 17f : 16f;
        B(0, 0, 0, 20, 4.6f, 19, Stone, StShop, MConcrete);
        B(0, 4.6f, -0.5f, w, h, 15, glass, level == 2 ? StStrips : StCurtain, MConcrete);
        if (level > 1) B(w / 2 - 1.5f, 0, -0.5f, 3.4f, h + 7, 15.4f, White, StPlain, MConcrete);   // lift core
        var top = 4.6f + h;
        B(0, top, -0.5f, w + 0.5f, 3.6f, 15.5f, Dark, StPlain, MConcrete);
        B(0, top + 0.3f, -0.5f, w + 0.7f, 0.5f, 15.7f, band, StPlain, MPaint);
        B(-2, top + 3.6f, -1.5f, 7, 1.8f, 6, Steel, StPlain, MSteel);
        if (!_dark)
            foreach (var (x, z, sw, sd) in new[] { (0f, 7.4f, 9f, 0.2f), (0f, -8.4f, 9f, 0.2f), (w / 2 + 0.4f, -0.5f, 0.2f, 8f), (-w / 2 - 0.4f, -0.5f, 0.2f, 8f) })
                Glow(true, x, top + 1.2f, z, sw, 1.8f, sd, Palette.Industry(IndustryKind.Headquarters).Lightened(0.35f).SrgbToLinear(), 0.8f);
        Canopy(0, 3.6f, 10.4f, 7, 2f, band, false);
        Tree(-8.4f, 10.3f, 0.75f, 240);
        Tree(8.4f, 10.3f, 0.75f, 246);
        return Plaza;
    }

    /// <summary>
    /// The crown of the skyline: a tall glass hall on a plaza, a tower climbing from it in setbacks with planted terraces,
    /// a landing pad on the last one and a blade of glass cut off at a slant beside it.
    /// </summary>
    private Color HeadquartersTower()
    {
        var band = Brand(IndustryKind.Headquarters);
        var glow = Palette.Industry(IndustryKind.Headquarters).Lightened(0.35f).SrgbToLinear();
        var glass = Palette.Glass(H(12));
        var pale = glass.Lerp(White, 0.25f);
        var side = Chance(2, 0.5f) ? 1f : -1f;
        float h = Mix(3, 88, 126), hall = 10.5f, y1 = h * 0.4f, y2 = h * 0.74f;

        // the hall: glass behind a row of columns, under a slab that carries the tower
        B(0, 0, -2.6f, 18.6f, hall, 16, pale, StCurtain, MConcrete, 1.12f);
        foreach (var x in new[] { -9.6f, -4.8f, 4.8f, 9.6f }) B(x, 0, 6.2f, 0.9f, hall, 0.9f, White, StPlain, MConcrete);
        B(0, hall, -2f, 21, 1.2f, 18.4f, White, StPlain, MConcrete);
        B(0, hall + 0.35f, -2f, 21.2f, 0.45f, 18.6f, band, StPlain, MPaint);

        // three tiers, each a step further back, with white piers up the corners
        void Tier(float x, float z, float w, float d, float from, float to, Color c)
        {
            B(x, from, z, w, to - from, d, c, StCurtain, MConcrete);
            foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
                B(x + sx * (w / 2 - 0.35f), from, z + sz * (d / 2 - 0.35f), 1.1f, to - from + 1.2f, 1.1f, White, StPlain, MConcrete);
            B(x, to - 0.9f, z, w + 0.5f, 0.9f, d + 0.5f, band, StPlain, MPaint);
        }
        Tier(0, -2.2f, 18.4f, 16, hall + 1.2f, y1, glass);
        Tier(0, -3f, 15.6f, 13.2f, y1, y2, pale);
        Hedge(0, 5f, 15, 0.9f, 0.9f, y1);
        Tree(-6.8f, 4.4f, 0.42f, 250, y1);
        Tree(6.8f, 4.4f, 0.42f, 254, y1);

        // the blade, its roof falling away to one side, and the firm's sign on it
        float bx = side * 3.7f, bw = 7.6f;
        Tier(bx, -3f, bw, 12.4f, y2, h, glass);
        // turned a quarter, so its width lies along Z
        Roof(Part.Shed, true, bx, h, -3f, 12.4f, 9, bw, glass.Darkened(0.35f), Half, pale);
        Beacon(bx - bw / 2 + 0.6f, h + 8.2f, -3, 7);
        if (!_dark)
        {
            foreach (var z in new[] { 3.35f, -9.35f }) Glow(true, bx, h - 5.6f, z, bw - 2, 3, 0.2f, glow, 0.9f);
            foreach (var sx in new[] { -1f, 1f }) Glow(true, bx + sx * (bw / 2 + 0.1f), h - 5.6f, -3f, 0.2f, 3, 7, glow, 0.9f);
            foreach (var x in new[] { -9.3f, 9.3f }) Glow(false, x, hall - 0.5f, 7.25f, 2.4f, 0.12f, 0.12f, glow, 0.8f);
        }

        // the landing pad
        float px = -side * 3.9f, pz = -3f, py = y2 + 1.6f;
        Cyl(true, px, y2, pz, 1.2f, 1.6f, Steel);
        Cyl(true, px, py, pz, 4.2f, 0.5f, Dark);
        Cyl(true, px, py + 0.5f, pz, 3.5f, 0.05f, Yellow);
        Cyl(true, px, py + 0.55f, pz, 3.1f, 0.05f, Dark);
        foreach (var x in new[] { -1f, 1f }) B(px + x, py + 0.6f, pz, 0.45f, 0.05f, 3f, White, StPlain, MPaint);
        B(px, py + 0.6f, pz, 2, 0.05f, 0.45f, White, StPlain, MPaint);
        if (!_dark)
            for (var i = 0; i < 8; i++)
            {
                var a = Mathf.Tau * i / 8;
                Glow(false, px + 3.9f * Mathf.Cos(a), py + 0.5f, pz + 3.9f * Mathf.Sin(a), 0.25f, 0.2f, 0.25f, Yellow, 1);
            }

        // the plaza: paving, a round pool with a steel needle, trees in planters and the company's flags
        Slab(0, 9.4f, 23, 5, Paving);
        Cyl(false, -side * 6, 0, 9.4f, 1.9f, 0.5f, Stone);
        Cyl(false, -side * 6, 0.5f, 9.4f, 1.6f, 0.04f, Lin(0.25f, 0.55f, 0.7f));
        Roof(Part.Pyramid, false, -side * 6, 0.5f, 9.4f, 0.9f, 5.5f, 0.9f, Steel);
        for (var i = 0; i < 3; i++)
        {
            var x = side * (4.6f + i * 1.9f);
            Cyl(false, x, 0, 10.6f, 0.07f, 7.5f, Steel);
            D(x + 0.75f, 6.1f, 10.6f, 1.4f, 1.1f, 0.06f, i == 1 ? White : band, StPlain, MPaint);
        }
        Tree(-side * 10.2f, 10.2f, 0.75f, 240);
        Tree(side * 10.6f, 9f, 0.7f, 246);
        Canopy(0, 4f, 7.6f, 6, 3f, band, false);
        return Plaza;
    }
}
