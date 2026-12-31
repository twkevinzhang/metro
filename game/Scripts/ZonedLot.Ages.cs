using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>What the buildings of a block have in common: walls, stone and roofs of its age, with one main colour (see <see cref="Looks"/>).</summary>
internal sealed partial class ZonedLot
{
    /// <param name="Mains">The main colours, one of which a block has.</param>
    /// <param name="Light">What the buildings are in that do not wear it.</param>
    /// <param name="Trim">Feet, cornices and frames.</param>
    /// <param name="Brick">How many are of brick; the rest is <paramref name="Else"/>.</param>
    /// <param name="Classic">Cornices and pointed tops rather than flat roofs.</param>
    /// <param name="Glass">How many towers have a corner of glass.</param>
    private sealed record Age(Color[] Mains, Color Light, Color Trim, Color[] Roofs, float Brick, int Else, bool Classic, float Glass);

    /// <summary>In a class of its own, so that the colours of the lot are there before it is put together.</summary>
    private static class Styles
    {
        internal static readonly Age[] All =
        [
            // brick
            new([Lin(0.62f, 0.29f, 0.21f), Lin(0.72f, 0.42f, 0.28f), Lin(0.50f, 0.29f, 0.24f), Lin(0.70f, 0.52f, 0.36f)], Lin(0.84f, 0.72f, 0.56f), Stone,
                [Lin(0.44f, 0.22f, 0.17f), Lin(0.36f, 0.24f, 0.18f), Lin(0.27f, 0.23f, 0.22f)], 0.9f, MPlaster, true, 0),
            // stone
            new([Lin(0.86f, 0.77f, 0.60f), Lin(0.80f, 0.66f, 0.44f), Lin(0.74f, 0.70f, 0.62f), Lin(0.82f, 0.66f, 0.56f)], Lin(0.91f, 0.87f, 0.78f), White,
                [Lin(0.24f, 0.42f, 0.36f), Lin(0.27f, 0.31f, 0.37f), Lin(0.20f, 0.31f, 0.28f)], 0, MConcrete, true, 0),
            // white render
            new([Lin(0.93f, 0.92f, 0.88f), Lin(0.70f, 0.80f, 0.82f), Lin(0.93f, 0.85f, 0.64f), Lin(0.74f, 0.81f, 0.70f)], Lin(0.95f, 0.95f, 0.93f), White,
                [Lin(0.40f, 0.44f, 0.48f), Lin(0.32f, 0.42f, 0.54f)], 0, MPlaster, false, 0.15f),
            // glass
            new([Lin(0.36f, 0.45f, 0.55f), Lin(0.58f, 0.64f, 0.70f), Lin(0.27f, 0.32f, 0.39f), Lin(0.42f, 0.55f, 0.56f)], Lin(0.80f, 0.84f, 0.87f), Lin(0.84f, 0.86f, 0.88f),
                [Lin(0.22f, 0.24f, 0.28f), Lin(0.30f, 0.33f, 0.37f)], 0, MConcrete, false, 0.75f),
        ];
    }

    private int _look;
    private Age Style => Styles.All[Looks.Age(_look)];

    /// <summary>A wall of this block: two in three in its main colour, none quite like the next.</summary>
    private Color Paint(int k)
    {
        var c = R(k) < 0.67f ? Style.Mains[Looks.Tone(_look)] : Style.Light;
        var shade = R(k + 500) - 0.5f;
        return shade > 0 ? c.Lerp(White, shade * 0.2f) : c.Lerp(Dark, -shade * 0.2f);
    }

    private Color RoofPaint(int k) => Palette.Pick(Style.Roofs, H(k));
    private int Wall(int k) => R(k) < Style.Brick ? MBrick : Style.Else;
    private Color ShopWall(int k) => Palette.Pick(MallWalls, H(k)).Lerp(Paint(k), 0.6f);
}
