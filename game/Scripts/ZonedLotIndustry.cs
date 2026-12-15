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
        (IndustryKind.Electronics, _) => HeavyIndustry(1),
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

    /// <summary>Company headquarters: glass on a stone base, the firm's lit sign round the top.</summary>
    private Color Headquarters(int level)
    {
        var band = Brand(IndustryKind.Headquarters);
        var glass = Palette.Glass(H(12));
        var h = level switch { 1 => Mix(3, 11, 15), 2 => Mix(3, 30, 44), _ => Mix(3, 78, 120) };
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
        if (level == 3) Beacon(4, top + 3.6f, -2, 7);
        Canopy(0, 3.6f, 10.4f, 7, 2f, band, false);
        Tree(-8.4f, 10.3f, 0.75f, 240);
        Tree(8.4f, 10.3f, 0.75f, 246);
        return Plaza;
    }
}
