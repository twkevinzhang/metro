namespace OpenCity.Sim;

/// <summary>The figures malls and corner shops go by.</summary>
public static class ShopSpecs
{
    /// <summary>Nobody goes shopping further away than this (game minutes, one way).</summary>
    public const float MaxTripMinutes = 45f;
    /// <summary>A trip no longer than this is as good as next door: finding a parking space alone takes as long.</summary>
    public const float NextDoorMinutes = 18f;
    /// <summary>The share of the people next door to the only mall who go there on a day.</summary>
    public const float ShopperShare = 0.30f;
    /// <summary>Customers a day that each job in a mall lives off.</summary>
    public const float CustomersPerJob = 1.25f;
    /// <summary>A mall with this many times the customers it needs is full.</summary>
    public const float FullRate = 5f;
    /// <summary>A mall pays no more tax for customers beyond this many times those it needs.</summary>
    public const float TopTrade = 1.5f;

    /// <summary>Shoppers that malls have no staff to live off yet: so many make a city of nobody as keen on malls as can be, and it takes so many more for each resident.</summary>
    public const float KeenShoppers = 30f, KeenShoppersPerResident = 0.1f;

    /// <summary>Below this share of the customers it needs a mall has a weak day; after so many in a row it may shrink, each day with this chance.</summary>
    public const float WeakRate = 0.5f;
    public const int WeakDaysToShrink = 4;
    /// <summary>By chance, so that neighbours do not all shrink on the same day.</summary>
    public const double ShrinkChance = 0.25;

    /// <summary>A mall orders more once its stock and what is on the way fall below this share of its cap.</summary>
    public const float ReorderShare = 0.5f;
    /// <summary>The shelves hold this many times the customers a mall needs a day: enough for a busy one to last until the next lorry.</summary>
    public const int StockDays = 3;
    /// <summary>Lorries it takes to fill an empty mall.</summary>
    public const int LoadsPerCap = 4;

    /// <summary>A corner shop serves homes this many cells around it, as a park does.</summary>
    public const int CornerShopRadius = 5;
    /// <summary>People who must live in its reach before a corner shop grows.</summary>
    public const int ResidentsForLevel2 = 300, ResidentsForLevel3 = 600;

    /// <summary>Jobs in a corner shop (low) or a mall.</summary>
    public static int Capacity(int level, bool low = false) => low
        ? level switch { 1 => 4, 2 => 8, _ => 14 }
        : level switch { 1 => 4, 2 => 20, _ => 80 };

    /// <summary>Customers a day a mall of this level needs to do well.</summary>
    public static int CustomersNeeded(int level) => (int)(Capacity(level) * CustomersPerJob);

    /// <summary>Shares a mall of this level holds when full.</summary>
    public static int StockCap(int level) => CustomersNeeded(level) * StockDays;

    /// <summary>Shares a lorry brings to a mall of this level.</summary>
    public static int LoadSize(int level) => Math.Max(1, StockCap(level) / LoadsPerCap);

    /// <summary>How often people this many game minutes away go to a mall, against those next door: 1 down to 0 for the longest trip.</summary>
    public static float Nearness(float minutes) => Math.Clamp((MaxTripMinutes - minutes) / (MaxTripMinutes - NextDoorMinutes), 0f, 1f);
}
