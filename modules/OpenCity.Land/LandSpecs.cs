namespace OpenCity.Sim;

/// <summary>The figures land goes by, whatever stands on it.</summary>
public static class LandSpecs
{
    public const int MaxLevel = 3;

    /// <summary>However bad a place is, the land under a building is worth this much; empty land may be worth nothing.</summary>
    public const float LowestBuiltValue = 0.1f;
    /// <summary>What a building earned itself goes over to what the last day made of it by this share each night.</summary>
    public const float DailyBlend = 0.5f;
    /// <summary>Empty land is worth what the buildings within this many cells are worth on average, or <see cref="BareValue"/> where there are none.</summary>
    public const int ValueRadius = 6;
    public const float BareValue = 0.5f;
    /// <summary>The most that land for homes is worth without a corner shop nearby: just short of $$$ and of what the third level asks for.</summary>
    public const float NoShopValue = 0.70f;
    /// <summary>Land with the river in view is worth this much more.</summary>
    public const float WaterViewBonus = 0.08f;
    /// <summary>Where $$ and $$$ begin.</summary>
    public const float MiddleTier = 0.45f, UpperTier = 0.72f;
    /// <summary>Taken off what a building earns itself by a missing sewer, and by bags on the curb.</summary>
    public const float NoSewerPenalty = 0.15f, TrashPenalty = 0.2f;

    /// <summary>Chance per city step that somebody builds on a free cell the city wants in full: whoever zones land sees the first houses within minutes.</summary>
    public const double BuildChance = 0.36;
    /// <summary>
    /// Good days in a row before a building of this level may grow: as many as its level. Growth goes by the same daily books as decline,
    /// and asks for fewer days than <see cref="ExitDays"/>: a good day or two is worth building on, a bad one or two is no reason to leave.
    /// </summary>
    public static int GoodDaysToGrow(int level) => level;
    /// <summary>A building grows once it is this full, and while the city wants at least this much more of its kind.</summary>
    public const float FullEnough = 0.9f, DemandNeeded = 0.25f;
    /// <summary>Land value the next level asks for: a base, and as much again for each level there is.</summary>
    public const float UpgradeValueBase = 0.45f, UpgradeValuePerLevel = 0.15f;

    /// <summary>Land worth this much more than the next level asks for is as good as it gets, and a building where land or commute are only just good enough is this likely to grow on a night it may, for each of the two.</summary>
    public const float UpgradeValueSpare = 0.2f, SlowestUpgrade = 0.2f;

    /// <summary>A workplace has had a bad day when fewer of its staff than this got there.</summary>
    public const float BadAttendance = 0.3f;
    /// <summary>So many bad days in a row and a building is given up.</summary>
    public const int ExitDays = 4;
    /// <summary>Chance per day that a building fed up with the traffic really moves out.</summary>
    public const double JamExitChance = 0.1;
    /// <summary>A derelict building is torn down on this day.</summary>
    public const int DerelictDays = 3;
}
