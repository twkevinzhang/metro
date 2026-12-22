namespace OpenCity.Sim;

/// <summary>Figures of commerce under one name. Those of the shops are <see cref="ShopSpecs"/>; the rest belong to the shoppers, their trips and the land.</summary>
public static class CommerceSpecs
{
    /// <summary>Side of the square blocks that travel times to the shops are kept for.</summary>
    public const int BlockCells = ShopTimes.BlockCells;
    /// <inheritdoc cref="TripChooser.ShopParkingSeconds"/>
    public const float ShopParkingSeconds = TripChooser.ShopParkingSeconds;
    /// <summary>Nobody goes shopping further away than this (game minutes, one way).</summary>
    public const float MaxTripMinutes = ShopSpecs.MaxTripMinutes;
    /// <summary>People go out to shop between these minutes of the day.</summary>
    public const int ShopFromMinute = Shared.ShopFromMinute, ShopToMinute = Shared.ShopToMinute;
    /// <summary>Those without a job go before the afternoon rush, which is when the trains have room.</summary>
    public const int HomebodyToMinute = ResidentSpecs.HomebodyToMinute;
    /// <summary>Those with a job go once they have been home this long, and try again this often when they are late.</summary>
    public const int RestMinutes = ResidentSpecs.RestMinutes, RetryMinutes = ResidentSpecs.RetryMinutes;
    /// <summary>Chance that somebody without and with a job goes shopping on a day: about three in ten of the whole city.</summary>
    public const double HomebodyShopChance = ResidentSpecs.HomebodyShopChance, WorkerShopChance = ResidentSpecs.WorkerShopChance;
    /// <summary>The share of the city that goes shopping on a day, for estimates.</summary>
    public const float ShopperShare = ShopSpecs.ShopperShare;
    public const int ShopStayMinutes = ResidentSpecs.ShopStayMinutes;
    /// <summary>Customers a day that each job in a mall lives off.</summary>
    public const float CustomersPerJob = ShopSpecs.CustomersPerJob;
    /// <summary>A mall with this many times the customers it needs is full.</summary>
    public const float FullRate = ShopSpecs.FullRate;

    /// <summary>Days a mall that just opened, grew or shrank is left in peace.</summary>
    public const int GraceDays = MallState.GraceDays;
    /// <summary>Below this share of the customers it needs a mall has a weak day; after so many in a row it may shrink, each day with this chance.</summary>
    public const float WeakRate = ShopSpecs.WeakRate;
    public const int WeakDaysToShrink = ShopSpecs.WeakDaysToShrink;
    public const double ShrinkChance = ShopSpecs.ShrinkChance;

    /// <summary>A corner shop serves homes this many cells around it, as a park does.</summary>
    public const int CornerShopRadius = ShopSpecs.CornerShopRadius;
    /// <summary>People who must live in its reach before a corner shop grows.</summary>
    public const int ResidentsForLevel2 = ShopSpecs.ResidentsForLevel2, ResidentsForLevel3 = ShopSpecs.ResidentsForLevel3;
    /// <summary>The most that land for homes is worth without a corner shop nearby: just short of $$$ and of what the third level asks for.</summary>
    public const float NoShopLandValue = LandSpecs.NoShopValue;

    /// <summary>Customers a day a mall of this level needs to do well.</summary>
    public static int CustomersNeeded(int level) => ShopSpecs.CustomersNeeded(level);

    /// <summary>Shares a mall of this level holds when full: a day's customers it needs.</summary>
    public static int StockCap(int level) => ShopSpecs.StockCap(level);

    /// <summary>Shares a lorry brings to a mall of this level.</summary>
    public static int LoadSize(int level) => ShopSpecs.LoadSize(level);

    /// <summary>A mall orders more once its stock and what is on the way fall below this share of its cap.</summary>
    public const float ReorderShare = ShopSpecs.ReorderShare;

    /// <summary>How strongly a mall with so many jobs draws people this many game minutes away.</summary>
    public static float Pull(int capacity, float minutes) => ShopSpecs.Pull(capacity, minutes);
}
