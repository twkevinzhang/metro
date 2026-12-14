using Godot;

namespace OpenCity.Game;

public static class Palette
{
    public static readonly Color ZoneR = new(0.35f, 0.78f, 0.42f);
    public static readonly Color ZoneC = new(0.35f, 0.6f, 0.95f);
    public static readonly Color ZoneI = new(0.96f, 0.76f, 0.25f);
    public static readonly Color Power = new(1f, 0.85f, 0.2f);
    public static readonly Color Water = new(0.35f, 0.7f, 1f);
    public static readonly Color Sewage = new(0.72f, 0.52f, 0.32f);
    public static readonly Color Garbage = new(0.55f, 0.8f, 0.35f);
    public static readonly Color Bad = new(0.95f, 0.3f, 0.25f);
    public static readonly Color Good = new(0.4f, 0.85f, 0.5f);

    private static readonly Color[] Houses =
    {
        new(0.93f, 0.85f, 0.7f), new(0.84f, 0.66f, 0.5f), new(0.95f, 0.92f, 0.85f), new(0.7f, 0.8f, 0.86f),
        new(0.88f, 0.72f, 0.64f), new(0.97f, 0.83f, 0.56f), new(0.66f, 0.76f, 0.62f), new(0.92f, 0.7f, 0.58f),
    };

    private static readonly Color[] Roofs =
    {
        new(0.62f, 0.25f, 0.18f), new(0.32f, 0.33f, 0.38f), new(0.45f, 0.3f, 0.22f), new(0.25f, 0.35f, 0.42f),
    };

    private static readonly Color[] Towers =
    {
        new(0.8f, 0.82f, 0.85f), new(0.52f, 0.6f, 0.7f), new(0.88f, 0.82f, 0.72f), new(0.45f, 0.52f, 0.6f),
        new(0.74f, 0.66f, 0.58f), new(0.36f, 0.46f, 0.56f), new(0.7f, 0.56f, 0.48f), new(0.58f, 0.66f, 0.62f),
    };

    private static readonly Color[] Industry =
    {
        new(0.7f, 0.68f, 0.62f), new(0.58f, 0.6f, 0.62f), new(0.66f, 0.55f, 0.45f), new(0.75f, 0.74f, 0.7f),
    };

    public static readonly Color Bus = new(0.98f, 0.62f, 0.2f);

    private static readonly Color[] BusLines =
    {
        new(0.16f, 0.5f, 0.92f), new(0.93f, 0.33f, 0.24f), new(0.2f, 0.68f, 0.38f), new(0.96f, 0.68f, 0.12f),
        new(0.62f, 0.36f, 0.82f), new(0.1f, 0.7f, 0.74f), new(0.93f, 0.42f, 0.66f), new(0.55f, 0.4f, 0.26f),
        new(0.45f, 0.74f, 0.16f), new(0.3f, 0.36f, 0.78f), new(0.95f, 0.5f, 0.1f), new(0.5f, 0.56f, 0.62f),
    };

    public static Color BusLine(int slot) => BusLines[(slot % BusLines.Length + BusLines.Length) % BusLines.Length];

    /// <summary>The same colour for 3D meshes, whose vertex and instance colours are read as linear.</summary>
    public static Color BusLine3D(int slot) => BusLine(slot).SrgbToLinear();

    public static Color Pick(Color[] set, int seed) => set[(seed & 0x7fffffff) % set.Length];
    public static Color House(int seed) => Pick(Houses, seed);
    public static Color Roof(int seed) => Pick(Roofs, seed >> 3);
    public static Color Tower(int seed) => Pick(Towers, seed);
    public static Color Factory(int seed) => Pick(Industry, seed);
}
