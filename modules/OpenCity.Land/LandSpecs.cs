namespace OpenCity.Sim;

/// <summary>The figures land goes by, whatever stands on it.</summary>
public static class LandSpecs
{
    public const int MaxLevel = 3;

    /// <summary>Chance per city step that somebody builds on a free cell the city wants in full: whoever zones land sees the first houses within minutes.</summary>
    public const double BuildChance = 0.36;
    /// <summary>
    /// Good days in a row before a building of this level may grow: as many as its level. Growth goes by the same daily books as decline,
    /// and asks for fewer days than <see cref="MoveOut.Days"/>: a good day or two is worth building on, a bad one or two is no reason to leave.
    /// </summary>
    public static int GoodDaysToGrow(int level) => level;
    /// <summary>A building grows once it is this full, and while the city wants at least this much more of its kind.</summary>
    public const float FullEnough = 0.9f, DemandNeeded = 0.25f;

    /// <summary>The third level is for where the city comes together: at least this many people a day have to come to work or to shop within this many cells, as far as people walk to a station.</summary>
    public const int BustleNeeded = 500, BustleRadius = 8;

    /// <summary>How likely a building whose people travel as long as anybody puts up with is to grow on a night it may; with the best of commutes it is sure to.</summary>
    public const float SlowestUpgrade = 0.2f;
}
