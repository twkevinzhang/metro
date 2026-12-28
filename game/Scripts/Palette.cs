using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public static class Palette
{
    public static readonly Color ZoneR = new(0.35f, 0.78f, 0.42f);
    public static readonly Color ZoneC = new(0.35f, 0.6f, 0.95f);
    public static readonly Color ZoneI = new(0.96f, 0.76f, 0.25f);
    /// <summary>One colour per industry kind: land, maps, cards and the band on its buildings.</summary>
    public static Color Industry(IndustryKind k) => k switch
    {
        IndustryKind.Logistics => new(0.95f, 0.47f, 0.16f),
        IndustryKind.Electronics => new(0.1f, 0.74f, 0.78f),
        IndustryKind.Headquarters => new(0.62f, 0.4f, 0.88f),
        _ => ZoneI,
    };
    /// <summary>Land by use on the zoning map: homes, malls, corner shops, then the kinds of industry in order.</summary>
    public static Color Use(int row) => row switch
    {
        0 => new(0.09f, 0.45f, 0.2f),
        1 => new(0.1f, 0.27f, 0.68f),
        2 => new(0.5f, 0.78f, 1f),
        _ => Industry((IndustryKind)(row - 2)),
    };

    /// <summary>The row of <see cref="Use"/> a cell belongs to.</summary>
    public static int UseRow(ZoneType z, bool low, IndustryKind k) => z switch
    {
        ZoneType.Residential => 0,
        ZoneType.Commercial => low ? 2 : 1,
        _ => 2 + Mathf.Max(1, (int)k),
    };

    /// <summary>Building levels, like every other scale in the game: the greener, the better.</summary>
    public static Color Level(int level) => level switch { 1 => new(0.96f, 0.45f, 0.08f), 2 => new(1f, 0.83f, 0.15f), _ => new(0.16f, 0.68f, 0.3f) };

    public static readonly Color Power = new(1f, 0.85f, 0.2f);
    public static readonly Color Water = new(0.35f, 0.7f, 1f);
    public static readonly Color Sewage = new(0.72f, 0.52f, 0.32f);
    public static readonly Color Garbage = new(0.55f, 0.8f, 0.35f);
    /// <summary>Stops, and where people change between bus and metro: dark, so that it stands out from the pale maps.</summary>
    public static readonly Color Stop = new(0.1f, 0.2f, 0.45f);
    public static readonly Color Bad = new(0.95f, 0.3f, 0.25f);
    public static readonly Color Good = new(0.4f, 0.85f, 0.5f);

    // building paints, authored as sRGB swatches; meshes read instance colours as linear, so they are converted once
    private static Color[] Lin(params (float r, float g, float b)[] set)
    {
        var o = new Color[set.Length];
        for (var i = 0; i < set.Length; i++) o[i] = new Color(set[i].r, set[i].g, set[i].b).SrgbToLinear();
        return o;
    }

    private static readonly Color[] Houses = Lin(
        (0.93f, 0.86f, 0.70f), (0.70f, 0.29f, 0.21f), (0.84f, 0.66f, 0.34f), (0.56f, 0.68f, 0.52f), (0.48f, 0.63f, 0.76f),
        (0.80f, 0.47f, 0.32f), (0.93f, 0.79f, 0.48f), (0.83f, 0.50f, 0.50f), (0.92f, 0.91f, 0.86f), (0.25f, 0.55f, 0.56f),
        (0.62f, 0.34f, 0.24f), (0.34f, 0.44f, 0.58f), (0.62f, 0.60f, 0.34f), (0.78f, 0.70f, 0.58f), (0.56f, 0.42f, 0.60f));

    private static readonly Color[] Roofs = Lin(
        (0.52f, 0.28f, 0.21f), (0.24f, 0.26f, 0.31f), (0.36f, 0.24f, 0.18f), (0.20f, 0.31f, 0.28f), (0.19f, 0.19f, 0.21f),
        (0.44f, 0.21f, 0.18f), (0.25f, 0.33f, 0.43f), (0.45f, 0.33f, 0.22f));

    // masonry and panel colours of flats and offices
    private static readonly Color[] Towers = Lin(
        (0.68f, 0.31f, 0.23f), (0.82f, 0.66f, 0.40f), (0.92f, 0.88f, 0.78f), (0.58f, 0.36f, 0.26f), (0.78f, 0.74f, 0.68f),
        (0.40f, 0.50f, 0.62f), (0.85f, 0.52f, 0.34f), (0.50f, 0.62f, 0.56f), (0.90f, 0.78f, 0.55f), (0.36f, 0.38f, 0.44f),
        (0.70f, 0.42f, 0.40f), (0.62f, 0.66f, 0.72f));

    // glass skins
    private static readonly Color[] Glasses = Lin(
        (0.20f, 0.46f, 0.72f), (0.12f, 0.52f, 0.56f), (0.22f, 0.50f, 0.40f), (0.55f, 0.40f, 0.24f), (0.22f, 0.28f, 0.36f),
        (0.38f, 0.64f, 0.84f), (0.30f, 0.36f, 0.62f), (0.50f, 0.62f, 0.66f));

    private static readonly Color[] Factories = Lin(
        (0.36f, 0.50f, 0.64f), (0.66f, 0.30f, 0.22f), (0.86f, 0.80f, 0.64f), (0.32f, 0.52f, 0.42f), (0.58f, 0.60f, 0.62f),
        (0.86f, 0.66f, 0.22f), (0.84f, 0.85f, 0.83f), (0.50f, 0.38f, 0.30f), (0.26f, 0.40f, 0.50f));

    // awnings, signs, doors, cars, containers
    private static readonly Color[] Accents = Lin(
        (0.74f, 0.22f, 0.18f), (0.18f, 0.42f, 0.70f), (0.88f, 0.66f, 0.16f), (0.22f, 0.54f, 0.36f), (0.50f, 0.30f, 0.58f),
        (0.84f, 0.44f, 0.16f), (0.14f, 0.52f, 0.56f), (0.76f, 0.34f, 0.46f), (0.86f, 0.84f, 0.78f), (0.17f, 0.21f, 0.30f));

    public static readonly Color Bus = new(0.98f, 0.62f, 0.2f);

    // no red among the lines of either kind: red is for what is wrong, such as a stop where one vehicle cannot take everybody
    private static readonly Color[] BusLines =
    {
        new(0.16f, 0.5f, 0.92f), new(0.66f, 0.64f, 0.18f), new(0.2f, 0.68f, 0.38f), new(0.96f, 0.68f, 0.12f),
        new(0.62f, 0.36f, 0.82f), new(0.1f, 0.7f, 0.74f), new(0.93f, 0.42f, 0.66f), new(0.55f, 0.4f, 0.26f),
        new(0.45f, 0.74f, 0.16f), new(0.3f, 0.36f, 0.78f), new(0.95f, 0.5f, 0.1f), new(0.5f, 0.56f, 0.62f),
    };

    private static readonly Color[] MetroLines =
    [
        new(0.16f, 0.56f, 0.95f), new(0.5f, 0.78f, 0.18f), new(0.2f, 0.72f, 0.42f), new(0.98f, 0.7f, 0.12f),
        new(0.62f, 0.36f, 0.86f), new(0.1f, 0.74f, 0.78f), new(0.93f, 0.45f, 0.7f), new(0.6f, 0.42f, 0.25f),
    ];

    /// <summary>Car parks: the blue of their signs.</summary>
    public static readonly Color Parking = new(0.5f, 0.62f, 1f);

    public static Color MetroLine(int slot) => MetroLines[(slot % MetroLines.Length + MetroLines.Length) % MetroLines.Length];

    /// <summary>The coaches of every terminal: a petrol blue no line in the city has.</summary>
    public static readonly Color Coach = new(0.06f, 0.36f, 0.46f);

    public static Color BusLine(int slot) => slot == BusNetwork.CoachColor ? Coach : BusLines[(slot % BusLines.Length + BusLines.Length) % BusLines.Length];

    /// <summary>The same colour for 3D meshes, whose vertex and instance colours are read as linear.</summary>
    public static Color BusLine3D(int slot) => BusLine(slot).SrgbToLinear();

    public static Color Pick(Color[] set, int seed) => set[(seed & 0x7fffffff) % set.Length];
    public static Color House(int seed) => Pick(Houses, seed);
    public static Color Roof(int seed) => Pick(Roofs, seed);
    public static Color Tower(int seed) => Pick(Towers, seed);
    public static Color Factory(int seed) => Pick(Factories, seed);
    public static Color Glass(int seed) => Pick(Glasses, seed);
    public static Color Accent(int seed) => Pick(Accents, seed);
}
